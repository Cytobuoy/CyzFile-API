Imports System.Data
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports CytoSense.Concentration
Imports CytoSense.Data

''' <summary>
''' Tests for the correction of the lost first pulse per window of the old PIC concentration counter.
''' </summary>
<TestClass()> Public Class TestPicConcentrationCorrection

    Private Const T As Double = PicConcentrationCorrection.ActualWindowTime

    ''' <summary>Rates as the PC software stored them, count / 0.546.</summary>
    Private Shared Function StoredRates(ParamArray counts() As Integer) As Double()
        Return counts.Select(Function(c) c / PicConcentrationCorrection.PcWindowTime).ToArray()
    End Function

    Private Shared Function WindowTimes(n As Integer, Optional gapAfter As Integer = -1) As DateTime()
        Dim start = New DateTime(2017, 4, 20, 12, 0, 0)
        Dim result(n - 1) As DateTime
        Dim time = start
        For i = 0 To n - 1
            result(i) = time
            time = time.AddSeconds(If(i = gapAfter, 10.0, 0.546))
        Next
        Return result
    End Function

    <TestMethod()>
    <DataRow(Nothing, True)>
    <DataRow("", True)>
    <DataRow("CytoSense v20160127", True)>
    <DataRow("CytoSense v20190328 ", True)>
    <DataRow("CytoSense v20261201", True)>
    <DataRow("CytoSense v20261202", False)>
    <DataRow("CytoSense v20270115", False)>
    <DataRow("CytoSense v20261340", True)>
    <DataRow("CytoSense", True)>
    Public Sub FirmwareVersionCheck(firmwareVersion As String, expAffected As Boolean)
        Assert.AreEqual(expAffected, PicConcentrationCorrection.IsAffectedFirmware(firmwareVersion))
    End Sub

    <TestMethod()> Public Sub VerifyPicCounterRatesAcceptsWholeCounts()
        Assert.AreEqual(0.546, PicConcentrationCorrection.VerifyPicCounterRates(StoredRates(0, 1, 2, 3000)))
    End Sub

    <TestMethod()>
    <DataRow(0.546)>
    <DataRow(0.546133)>
    <DataRow(100.0 * 65536.0 / 12000000.0)>
    Public Sub VerifyPicCounterRatesDetectsWindowTime(windowTime As Double)
        Dim rates = {0, 1, 2, 3000, 65535}.Select(Function(c) c / windowTime).ToArray()
        Dim detected = PicConcentrationCorrection.VerifyPicCounterRates(rates)
        ' 0.546133 and the exact window time give the same counts, either one may be detected for both.
        Assert.AreEqual(windowTime, detected, 0.000001)
    End Sub

    <TestMethod()> Public Sub VerifyPicCounterRatesThrowsOnOtherValues()
        ExceptionAssert.Throws(Of IO.InvalidDataException)(Sub() PicConcentrationCorrection.VerifyPicCounterRates({0.0, 1 / 0.546, 1.5}), Nothing)
        ExceptionAssert.Throws(Of IO.InvalidDataException)(Sub() PicConcentrationCorrection.VerifyPicCounterRates({-1 / 0.546}), Nothing)
    End Sub

    <TestMethod()> Public Sub VerifyPicCounterRatesThrowsOnMixedWindowTimes()
        ExceptionAssert.Throws(Of IO.InvalidDataException)(Sub() PicConcentrationCorrection.VerifyPicCounterRates({1 / 0.546, 1 / 0.546133}), Nothing)
    End Sub

    <TestMethod()>
    <DataRow(0.546)>
    <DataRow(0.546133)>
    <DataRow(100.0 * 65536.0 / 12000000.0)>
    Public Sub CorrectRatesUsesStoredWindowTime(windowTime As Double)
        Dim rates = {1, 5, 3000, 6000}.Select(Function(c) c / windowTime).ToArray()
        Dim result = PicConcentrationCorrection.CorrectRates(rates, WindowTimes(4), PicConcentrationCorrection.VerifyPicCounterRates(rates))
        Assert.AreEqual(2 / T, result(0), 0.000001)
        Assert.AreEqual(6 / T, result(1), 0.000001)
        Assert.AreEqual(3001 / T, result(2), 0.000001)
        Assert.AreEqual(6001 / T, result(3), 0.000001)
    End Sub

    <TestMethod()> Public Sub NonZeroWindowsGetOneExtraCount()
        Dim result = PicConcentrationCorrection.CorrectRates(StoredRates(1, 5, 100), WindowTimes(3))
        Assert.AreEqual(2 / T, result(0), 0.000001)
        Assert.AreEqual(6 / T, result(1), 0.000001)
        Assert.AreEqual(101 / T, result(2), 0.000001)
    End Sub

    <TestMethod()> Public Sub ZeroWindowsBetweenZerosStayZero()
        ' Zeros further than MaxHalfWidth windows from any count stay zero.
        Dim counts = Enumerable.Repeat(0, 50).Concat({7}).ToArray()
        Dim result = PicConcentrationCorrection.CorrectRates(StoredRates(counts), WindowTimes(counts.Length))
        Assert.AreEqual(0.0, result(0))
        Assert.AreEqual(0.0, result(50 - PicConcentrationCorrection.MaxHalfWidth - 1))
        Assert.IsTrue(result(50 - PicConcentrationCorrection.MaxHalfWidth) > 0)
    End Sub

    <TestMethod()> Public Sub ZeroWindowGrowsUntilEnoughCounts()
        ' Counts 3 windows away from the zero: the minimum window (2) holds 0 counts, at half width 3 it holds 12.
        Dim result = PicConcentrationCorrection.CorrectRates(StoredRates(6, 0, 0, 0, 0, 0, 6), WindowTimes(7))
        Dim mu = PicConcentrationCorrection.EstimateMeanCount(12 / 7)
        Assert.AreEqual(mu / (1 + mu) / T, result(3), 0.000001)
    End Sub

    <TestMethod()> Public Sub ZeroWindowUsesLocalRate()
        ' Neighbours 1,1,0,1,1: m = 0.8, mu solves 0.8 = mu - 1 + exp(-mu).
        Dim result = PicConcentrationCorrection.CorrectRates(StoredRates(1, 1, 0, 1, 1), WindowTimes(5))
        Dim mu = PicConcentrationCorrection.EstimateMeanCount(0.8)
        Assert.AreEqual(0.8, mu - 1 + Math.Exp(-mu), 0.000000001)
        Assert.AreEqual(mu / (1 + mu) / T, result(2), 0.000001)
    End Sub

    <TestMethod()> Public Sub ZeroWindowDoesNotUseWindowsAcrossGap()
        ' The gap is after index 2, so the zero at index 2 only sees 0,0,0 (indexes 0..2) and stays 0.
        Dim result = PicConcentrationCorrection.CorrectRates(StoredRates(0, 0, 0, 50, 50), WindowTimes(5, gapAfter:=2))
        Assert.AreEqual(0.0, result(2))
    End Sub

    <TestMethod()>
    <DataRow(0.05)>
    <DataRow(0.5)>
    <DataRow(1.0)>
    <DataRow(3.0)>
    <DataRow(20.0)>
    Public Sub EstimateMeanCountInvertsExpectedObservedCount(mu As Double)
        Dim observedMean = mu - 1 + Math.Exp(-mu)
        Assert.AreEqual(mu, PicConcentrationCorrection.EstimateMeanCount(observedMean), 0.000001)
    End Sub

    ''' <summary>
    ''' Simulate Poisson arrivals with the lost first pulse per window, the corrected mean must match the true rate.
    ''' </summary>
    ''' <remarks>At 1 particle/s the adaptive window is often at its maximum and still holds few counts, the
    ''' simulations show about -3% there, so it has a larger tolerance.</remarks>
    <TestMethod()>
    <DataRow(1.0, 0.05)>
    <DataRow(2.0, 0.02)>
    <DataRow(3.0, 0.02)>
    <DataRow(5.0, 0.01)>
    <DataRow(20.0, 0.01)>
    <DataRow(200.0, 0.01)>
    Public Sub CorrectedMeanMatchesTrueRateForPoissonArrivals(ratePerSecond As Double, relativeTolerance As Double)
        Dim rnd As New Random(1234)
        Dim n = 100000
        Dim mu = ratePerSecond * T
        Dim counts(n - 1) As Integer
        For i = 0 To n - 1
            counts(i) = Math.Max(Poisson(rnd, mu) - 1, 0)
        Next
        Dim corrected = PicConcentrationCorrection.CorrectRates(StoredRates(counts), WindowTimes(n))
        Assert.AreEqual(ratePerSecond, corrected.Average(), ratePerSecond * relativeTolerance)
    End Sub

    Private Shared Function Poisson(rnd As Random, mu As Double) As Integer
        Dim limit = Math.Exp(-mu)
        Dim k = 0
        Dim p = rnd.NextDouble()
        While p > limit
            k += 1
            p *= rnd.NextDouble()
        End While
        Return k
    End Function

    Private Shared Function CorrectedList() As DataPointList
        Dim dpl As New DataPointList(DataPointList.SensorLogTypes.PIC_Concentration)
        Dim times = WindowTimes(3)
        Dim rates = StoredRates(1, 2, 3)
        For i = 0 To 2
            dpl.add(rates(i), times(i))
        Next
        dpl.SetCorrectedData({10.0, 20.0, 30.0})
        Return dpl
    End Function

    <TestMethod()> Public Sub CorrectedListReturnsCorrectedValues()
        Dim dpl = CorrectedList()
        Assert.IsTrue(dpl.IsCorrected)
        Assert.AreEqual(20.0, dpl.DataList(1).data)
        Assert.AreEqual(20.0, dpl.getMean(), 0.000001)
        Assert.AreEqual(30.0, dpl.getLast())
        Assert.AreEqual(2 / PicConcentrationCorrection.PcWindowTime, dpl.RawDataList(1).data, 0.000001)
        Assert.AreEqual(2 / PicConcentrationCorrection.PcWindowTime, dpl.getRawMean(), 0.000001)
    End Sub

    <TestMethod()> Public Sub AddingToCorrectedListThrows()
        Dim dpl = CorrectedList()
        ExceptionAssert.Throws(Of InvalidOperationException)(Sub() dpl.add(1.0), Nothing)
        ExceptionAssert.Throws(Of InvalidOperationException)(Sub() dpl.add(1.0, DateTime.Now), Nothing)
        ExceptionAssert.Throws(Of InvalidOperationException)(Sub() dpl.add(1.0, 10.0, 3), Nothing)
    End Sub

    <TestMethod()> Public Sub CloneKeepsCorrection()
        Dim copy = DataPointList.Clone(CorrectedList())
        Assert.IsTrue(copy.IsCorrected)
        Assert.AreEqual(20.0, copy.getMean(), 0.000001)
        Assert.AreEqual(2 / PicConcentrationCorrection.PcWindowTime, copy.getRawMean(), 0.000001)
    End Sub

    <TestMethod()> Public Sub SerializationStoresRawValues()
        Dim bytes = CytoSense.Serializing.serializeToStream(CorrectedList())
        Dim loaded = CType(CytoSense.Serializing.deserializeStream(bytes), DataPointList)
        Assert.IsFalse(loaded.IsCorrected)
        Assert.AreEqual(2 / PicConcentrationCorrection.PcWindowTime, loaded.getMean(), 0.000001)
    End Sub

    <TestMethod()> Public Sub TableContainsUncorrectedColumn()
        Dim table = CorrectedList().getTable()
        Assert.AreEqual(3, table.Columns.Count)
        Assert.IsTrue(table.Columns(2).ColumnName.Contains("(uncorrected)"))
        Assert.AreEqual(CSng(20.0), CSng(table.Rows(1)(1)))
        Assert.AreEqual(CSng(2 / PicConcentrationCorrection.PcWindowTime), CSng(table.Rows(1)(2)))
    End Sub

    ''' <summary>
    ''' The raw values must give the concentrations as they were before the correction was added.
    ''' </summary>
    <TestMethod()>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz", 22.3965, 92820)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz", 144.0875, 868104)>
    Public Sub RawValuesMatchUncorrectedValues(filename As String, expRawConcentration As Double, expRawCounted As Long)
        Dim dfw = New DataFileWrapper(filename)
        Assert.IsTrue(dfw.MeasurementInfo.sensorLogs.PICConcentration.IsCorrected)
        Assert.AreEqual(expRawConcentration, dfw.RawConcentration, 0.001)
        Assert.AreEqual(expRawCounted, CLng(dfw.MeasurementInfo.RawNumberofCountedParticles))
        Assert.IsTrue(dfw.Concentration > dfw.RawConcentration)
        Assert.IsTrue(dfw.analyzedVolume < dfw.RawAnalyzedVolume)
    End Sub

    ''' <summary>
    ''' The raw properties must give the Concentration and analyzedVolume values from before the correction was
    ''' added (the old expected values of Test_Concentration and Test_AnalyzedVolume in TestMeasurement).
    ''' </summary>
    <TestMethod()>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                                  675.119,         0)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                    15275.359,      1.98)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                      1359.751,    88.789)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                               1542.680,    23.888)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                           22.397,    23.888)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                         22.271,   314.396)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                                    22.271,   314.396)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                     144.088,   210.976)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                     20.026,   305.354)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                              173.758,   469.416)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                         3.104,  1139.273)>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                           17.833,   174.171)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",            34.911,   469.416)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                      5232.862,     6.354)>
    Public Sub RawPropertiesMatchUncorrectedValues(filename As String, expRawConcentration As Double, expRawAnalyzedVolume As Double)
        Dim dfw = New DataFileWrapper(filename)
        Assert.AreEqual(expRawConcentration, dfw.RawConcentration, 0.001)
        Assert.AreEqual(expRawAnalyzedVolume, dfw.RawAnalyzedVolume, 0.001)
    End Sub

    ''' <summary>
    ''' FJ electronics count with the FPGA counter, those files are not corrected and the raw values are NaN.
    ''' </summary>
    <TestMethod()>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz")>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz")>
    Public Sub FJElectronicsFilesAreNotCorrected(filename As String)
        Dim dfw = New DataFileWrapper(filename)
        Assert.IsFalse(dfw.MeasurementInfo.sensorLogs.PICConcentration.IsCorrected)
        Assert.IsTrue(Double.IsNaN(dfw.RawConcentration))
        Assert.IsTrue(Double.IsNaN(dfw.RawAnalyzedVolume))
        Assert.IsTrue(Double.IsNaN(dfw.MeasurementInfo.RawNumberofCountedParticles))
    End Sub

End Class
