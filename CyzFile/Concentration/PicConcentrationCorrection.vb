Imports CytoSense.Data

Namespace Concentration

    ''' <summary>
    ''' Corrects the PIC concentration counter values of instruments with the old (pre FJ) electronics after loading.
    ''' </summary>
    ''' <remarks>
    ''' The concentration counter in the CytoPIC firmware counts pulses with Timer1 during a window of 100 Timer2
    ''' periods (100 * 65536 / 12 MHz = 0.546133 s). At the end of each window the interrupt handler resets the counter
    ''' with WriteTimer1(0), and after a write Timer1 needs a falling edge before it counts the next rising edge.
    ''' As a result the first pulse of every window that contains at least one pulse is lost. (Confirmed with a pulse
    ''' generator from 1 to 1000 Hz.) The PC divides the count by 0.546 s and stores that as particles/s.
    '''
    ''' Per window we reconstruct the count k = value * 0.546 and correct it:
    ''' - k > 0: the true count is k + 1.
    ''' - k = 0: the true count was 0 or 1, we cannot know which. For Poisson arrivals with mean mu per window the
    '''   expected true count given an observed 0 is mu / (1 + mu). mu is estimated from the mean observed count m of
    '''   the surrounding windows, by solving m = mu - 1 + exp(-mu) (the expected observed count).
    ''' With this the expected corrected count equals the true mean mu. The corrected count is converted back to
    ''' particles/s with the actual window time (0.546133 s).
    '''
    ''' The surrounding windows are adaptive: starting at MinHalfWidth windows on each side, the window grows until it
    ''' holds at least MinWindowCounts counts, or reaches MaxHalfWidth. A fixed small window underestimates at low rates
    ''' (at 1 particle/s most windows are 0, so the estimate is often 0), a fixed large window overestimates in the
    ''' dips of the peristaltic sample pump (zeros there are real). Simulations with Poisson arrivals and dips of 10% of
    ''' the time give an error of -3% to +4% from 1 particle/s up, independent of the pump speed (dip length).
    '''
    ''' The FJ electronics firmware reads the count from the FPGA trigger counter instead of Timer1, so those
    ''' instruments are not affected and are not corrected.
    ''' The corrected values are not serialized, so the datafile is never changed, see <see cref="DataPointList.SetCorrectedData"/>.
    ''' </remarks>
    Public NotInheritable Class PicConcentrationCorrection

        Private Sub New()
        End Sub

        ''' <summary>The window time the PC software used to convert the count to particles/s.</summary>
        Public Const PcWindowTime As Double = 0.546

        ''' <summary>The actual window time of the PIC counter: 100 Timer2 periods of 65536 / 12 MHz.</summary>
        Public Const ActualWindowTime As Double = 100.0 * 65536.0 / 12000000.0

        ''' <summary>
        ''' Minimum number of windows before and after a zero window used to estimate the local particle rate.
        ''' </summary>
        Public Const MinHalfWidth As Integer = 2

        ''' <summary>
        ''' Maximum number of windows before and after a zero window used to estimate the local particle rate.
        ''' </summary>
        Public Const MaxHalfWidth As Integer = 20

        ''' <summary>
        ''' The window around a zero window grows until it holds at least this number of (observed) counts.
        ''' </summary>
        Public Const MinWindowCounts As Integer = 10

        ''' <summary>
        ''' Windows further apart than this (in seconds) are treated as separate series, the rate estimate for a
        ''' zero window does not use windows across such a gap. Single missed windows are not a gap.
        ''' </summary>
        Public Const MaxWindowGap As Double = 3 * ActualWindowTime

        ''' <summary>Maximum distance of value * 0.546 to an integer, to recognize the old PIC counter values.</summary>
        Private Const IntegerTolerance As Double = 0.000001

        ''' <summary>
        ''' Correct the PIC concentration and pre-concentration of a datafile, if it was recorded with the
        ''' affected firmware. Lists that are already corrected are left alone.
        ''' </summary>
        Friend Shared Sub Apply(datafile As DataFile)
            If Not IsAffectedInstrument(datafile) Then
                Return
            End If
            Dim logs = datafile.MeasurementInfo.sensorLogs
            Apply(logs.PICConcentration)
            Apply(logs.PICPreConcentration)
        End Sub

        Private Shared Function IsAffectedInstrument(datafile As DataFile) As Boolean
            Dim settings = datafile.CytoSenseSetting
            If settings Is Nothing OrElse Not settings.hasaPIC OrElse settings.hasFJDataElectronics Then
                Return False
            End If
            If Not settings.PIC.ConcentrationCounter OrElse Not IsAffectedFirmware(settings.PIC.FirmwareVersion) Then
                Return False
            End If
            Return datafile.MeasurementInfo.MeasurementCounters Is Nothing
        End Function

        ''' <summary>
        ''' The firmware of the old electronics has a version string that ends with its date (yyyyMMdd), e.g.
        ''' "CytoSense v20160127". Firmware dated after this date may contain a fix, so it is not corrected.
        ''' </summary>
        Public Shared ReadOnly LastAffectedFirmwareDate As New DateTime(2026, 12, 1)

        ''' <summary>
        ''' True if the PIC firmware has the lost pulse problem. Without a version string, or when it does not end with
        ''' a valid yyyyMMdd date, it is very old firmware and affected. Otherwise it is affected if the date is not
        ''' after <see cref="LastAffectedFirmwareDate"/>.
        ''' </summary>
        Friend Shared Function IsAffectedFirmware(firmwareVersion As String) As Boolean
            If String.IsNullOrWhiteSpace(firmwareVersion) Then
                Return True
            End If
            Dim match = Text.RegularExpressions.Regex.Match(firmwareVersion.Trim(), "(\d{8})$")
            Dim firmwareDate As DateTime
            If Not match.Success OrElse Not DateTime.TryParseExact(match.Groups(1).Value, "yyyyMMdd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None, firmwareDate) Then
                Return True
            End If
            Return firmwareDate <= LastAffectedFirmwareDate
        End Function

        Private Shared Sub Apply(list As DataPointList)
            If list Is Nothing OrElse list.Length() <= 0 OrElse list.IsCorrected Then
                Return
            End If
            Dim points = list.RawDataList
            Dim rates = points.Select(Function(p) p.data).ToArray()
            VerifyPicCounterRates(rates)
            list.SetCorrectedData(CorrectRates(rates, points.Select(Function(p) p.time).ToArray()))
        End Sub

        ''' <summary>
        ''' Checks that all rates are whole counts per <see cref="PcWindowTime"/>, as the affected firmware and PC
        ''' software store them. After the instrument and firmware checks anything else means something is seriously
        ''' wrong, we cannot correct such data and do not want to silently use it uncorrected.
        ''' </summary>
        ''' <exception cref="IO.InvalidDataException">A rate is not a whole count per window.</exception>
        Friend Shared Sub VerifyPicCounterRates(rates() As Double)
            For i = 0 To rates.Length - 1
                If Not IsPicCounterRate(rates(i)) Then
                    Throw New IO.InvalidDataException(String.Format(Globalization.CultureInfo.InvariantCulture,
                        "PIC concentration value {0} at index {1} is not a whole count per {2} s window, the concentration of this datafile cannot be corrected.",
                        rates(i), i, PcWindowTime))
                End If
            Next
        End Sub

        ''' <summary>
        ''' True if the rate is a whole number of counts per <see cref="PcWindowTime"/>, as stored by the PC software.
        ''' </summary>
        Private Shared Function IsPicCounterRate(rate As Double) As Boolean
            Dim counts = rate * PcWindowTime
            Return counts >= 0 AndAlso Math.Abs(counts - Math.Round(counts)) < IntegerTolerance
        End Function

        ''' <summary>
        ''' Corrects a series of stored PIC counter rates (particles/s, count / 0.546), see the class remarks.
        ''' </summary>
        ''' <param name="rates">The stored rates, one per counter window.</param>
        ''' <param name="times">The time of every window, used to detect gaps in the series.</param>
        ''' <returns>The corrected rates in particles/s.</returns>
        Public Shared Function CorrectRates(rates() As Double, times() As DateTime) As Double()
            If rates.Length <> times.Length Then
                Throw New ArgumentException("rates and times must have the same length.")
            End If
            Dim n = rates.Length
            Dim counts(n - 1) As Double
            Dim segmentStart(n - 1) As Integer
            For i = 0 To n - 1
                counts(i) = Math.Round(rates(i) * PcWindowTime)
                If i > 0 AndAlso (times(i) - times(i - 1)).TotalSeconds <= MaxWindowGap Then
                    segmentStart(i) = segmentStart(i - 1)
                Else
                    segmentStart(i) = i
                End If
            Next

            ' cumulative(j) is the sum of counts(0 .. j-1), for fast window sums.
            Dim cumulative(n) As Double
            For i = 0 To n - 1
                cumulative(i + 1) = cumulative(i) + counts(i)
            Next

            Dim result(n - 1) As Double
            Dim segmentEnd = n - 1
            For i = n - 1 To 0 Step -1
                If i < n - 1 AndAlso segmentStart(i + 1) <> segmentStart(i) Then
                    segmentEnd = i
                End If
                If counts(i) > 0 Then
                    result(i) = (counts(i) + 1) / ActualWindowTime
                Else
                    Dim first, last As Integer
                    Dim total As Double
                    For halfWidth = MinHalfWidth To MaxHalfWidth
                        first = Math.Max(i - halfWidth, segmentStart(i))
                        last = Math.Min(i + halfWidth, segmentEnd)
                        total = cumulative(last + 1) - cumulative(first)
                        If total >= MinWindowCounts Then
                            Exit For
                        End If
                    Next
                    Dim mu = EstimateMeanCount(total / (last - first + 1))
                    result(i) = (mu / (1 + mu)) / ActualWindowTime
                End If
            Next
            Return result
        End Function

        ''' <summary>
        ''' Estimate the true mean count per window mu from the mean observed count m, by solving
        ''' m = mu - 1 + exp(-mu) with Newton's method. The solution lies between m and m + 1.
        ''' </summary>
        Public Shared Function EstimateMeanCount(observedMean As Double) As Double
            If observedMean <= 0 Then
                Return 0
            End If
            Dim mu = observedMean + 1 ' f is convex and increasing, starting right of the root converges monotonically.
            For iteration = 1 To 100
                Dim expMinMu = Math.Exp(-mu)
                Dim f = mu - 1 + expMinMu - observedMean
                Dim step_ = f / (1 - expMinMu)
                mu -= step_
                If Math.Abs(step_) < 0.000000001 Then
                    Exit For
                End If
            Next
            Return mu
        End Function

    End Class

End Namespace
