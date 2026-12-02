Imports System.Globalization
Imports CytoSense.Data
Imports CytoSense.Data.Data
Imports CytoSense.Data.MeasurementLog
Imports OpenCvSharp

Imports System.Reflection
''' <summary>
''' Test functions of the measurment log, added when changing the way it is used because of a new SubDeep protocol.
''' </summary>
''' <remarks></remarks>
<TestClass()> Public Class TestMeasurement


    ''' <summary>
    ''' Use reflection to set all fields of a measurement and then assign it to a new one and verify that all values are
    ''' the same.  This can check if we do not accidentally forget to copy one. E.g. when adding a new one.  It has happened
    ''' before, and I recently found a staining module option that was not copied, which has probably been in there for
    ''' quite some time.
    ''' </summary>
    ''' <remarks>We use reflection, so it should pick up any fields. Code is based Gemini.
    ''' 
    ''' We need a Cytosense settings object, and all the code for initializing specific instrument is not in this DLL, so we simply load one
    ''' from a recent test file and use that.
    ''' </remarks>
    <TestMethod()>
    Public Sub TestAssign()

        Dim dfw = New DataFileWrapper("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz")

        
        Dim cytoSettings = dfw.CytoSettings

        Dim original = New CytoSense.MeasurementSettings.Measurement("TestAssign", "C:\Prutser", cytoSettings)
        Dim target   = New CytoSense.MeasurementSettings.Measurement("Oopsie", "C:\Temp", cytoSettings)

        Dim flags As BindingFlags = BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic

        ' 2. Vul alle velden van 'original' automatisch met unieke testdata
        Dim fields = GetType(CytoSense.MeasurementSettings.Measurement).GetFields(flags).
                     Where(Function(f) Not f.Name.Contains("<") AndAlso
                                       Not f.IsDefined(GetType(ObsoleteAttribute), inherit:=True))
        
        For Each field In fields
            
            Dim dummyValue = CreateDummyValue(field.FieldType)
            field.SetValue(original, dummyValue)
        Next


        ' 3 Copy data to the target.
        target.Assign(original)

        '4 Now compare and see if any were missed:

        Dim unassignedFields As New List(Of String)()

        For Each field In fields
            Dim originalValue = field.GetValue(original)
            Dim targetValue = field.GetValue(target)

            ' Controleer op null of ongelijke waardes
            If Not AreValuesEqual(originalValue, targetValue) Then
                unassignedFields.Add(field.Name)
            End If
        Next

        ' 5. Rapporteer exact welke velden niet gekopieerd zijn
        If unassignedFields.Count > 0 Then
            Assert.Fail($"De volgende {unassignedFields.Count} velden zijn NIET meegegaan in de Assign: {String.Join(", ", unassignedFields)}")
        End If

    End Sub


    Private Function AreValuesEqual(val1 As Object, val2 As Object) As Boolean
        If val1 Is Nothing AndAlso val2 Is Nothing Then Return True
        If val1 Is Nothing OrElse val2 Is Nothing Then Return False

        ' 1. Afhandeling van Arrays
        If TypeOf val1 Is Array AndAlso TypeOf val2 Is Array Then
            Dim arr1 As Array = DirectCast(val1, Array)
            Dim arr2 As Array = DirectCast(val2, Array)

            ' Als de lengte niet overeenkomt, zijn ze sowieso niet gelijk
            If arr1.Length <> arr2.Length Then Return False

            ' Vergelijk elk element recursief!
            For i As Integer = 0 To arr1.Length - 1
                If Not AreValuesEqual(arr1.GetValue(i), arr2.GetValue(i)) Then
                    Return False
                End If
            Next

            Return True
        End If

        Dim type1 As Type = val1.GetType()

        ' 2. Basis datatypes, Strings, Datums & Enums vergelijken op waarde
        If type1.IsPrimitive OrElse type1 Is GetType(String) OrElse type1 Is GetType(DateTime) OrElse type1 Is GetType(Decimal) OrElse type1.IsEnum Then
            Return val1.Equals(val2)
        End If

        ' 3. Complexe Custom Objecten: vergelijk al hun velden via Reflection
        Dim flags As BindingFlags = BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic
        Dim fields = type1.GetFields(flags).
            Where(Function(f) Not f.Name.Contains("<") AndAlso 
                              Not f.IsDefined(GetType(ObsoleteAttribute), True)).
            ToArray()

        For Each field In fields
            Dim subVal1 = field.GetValue(val1)
            Dim subVal2 = field.GetValue(val2)

            If Not AreValuesEqual(subVal1, subVal2) Then
                Return False
            End If
        Next

        Return True
    End Function

    '' Helper to compare values (handles Arrays properly via SequenceEqual)
    'Private Function AreValuesEqual(val1 As Object, val2 As Object) As Boolean
    '    If val1 Is Nothing AndAlso val2 Is Nothing Then Return True
    '    If val1 Is Nothing OrElse val2 Is Nothing Then Return False

    '    ' Handle Arrays (e.g. Integer(), Enum(), String())
    '    If TypeOf val1 Is Array AndAlso TypeOf val2 Is Array Then
    '        Dim arr1 = DirectCast(val1, IEnumerable).Cast(Of Object)()
    '        Dim arr2 = DirectCast(val2, IEnumerable).Cast(Of Object)()
    '        Return arr1.SequenceEqual(arr2)
    '    End If

    '    ' Fallback to standard equality for scalar types
    '    Return val1.Equals(val2)
    'End Function


    ''' <summary>
    ''' Small helper to generate random data for most fields.
    ''' </summary>
    ''' <param name="t"></param>
    ''' <returns></returns>
    Private Function CreateDummyValue(t As Type) As Object
        If t.IsArray Then
            Dim elementType As Type = t.GetElementType()
            Dim sampleArray As Array = Array.CreateInstance(elementType, 3)
            For i As Integer = 0 To 2
                sampleArray.SetValue(CreateDummyValue(elementType), i)
            Next
            Return sampleArray
        End If

        If t Is GetType(String) Then Return Guid.NewGuid().ToString()
        If t Is GetType(Integer) Then Return New Random().Next(1, 10000)
        If t Is GetType(Boolean) Then Return True
        If t Is GetType(DateTime) Then Return DateTime.Now.AddDays(New Random().Next(1, 100))
        If t Is GetType(Decimal) Then Return CDec(New Random().Next(1, 1000))
        If t Is GetType(Double) Then Return CDbl(New Random().Next(1, 1000))
        If t.IsEnum Then
            Dim values As Array = [Enum].GetValues(t)
            If values.Length > 0 Then
                Return values.GetValue(0)
            End If
        End If        
        ' Voor overige complexe objecten/referentie types
        Try
            Return Activator.CreateInstance(t)
        Catch
            Return Nothing
        End Try
    End Function


    ' We create a series of tests that access the different measurement start/end/duration functions.
    ' Before we start changing the measurement log functions.  These test functions do not only call the actual measurement log
    ' functions, as you would expect, but we also call some higher level functions that are built on top of that.  These should
    ' be handled in there own test code, but unfortunately we do not have that yet.  And because of the close integration with the
    ' functions that we are changing, I add then here.


    ' First test the different methods to access the measurement start time.


    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              2020, 10,  6,  5,  0, 30, 475,  19,  5)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              2020, 10,  7,  4,  0, 29, 975, 814,  1)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              2013,  4,  8, 14, 56, 32, 366, 758,  4)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      2019,  8, 20, 15, 53,  5, 171, 359,  4)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                 2021, 10,  4, 15,  1, 21, 182,  15,  2)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                            2017,  2,  8, 13, 50, 59, 956, 653,  8)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                      2017,  2,  8, 13, 50, 59, 956, 653,  8)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  2019, 12, 20, 11, 38,  9, 685, 181,  7)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                2019,  1, 22,  8, 52, 32, 787, 773,  1)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          2017,  4, 20, 12,  0, 14,  25, 430,  3)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   2012, 10, 10, 12,  3, 22, 133, 599,  1)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       2017,  4, 20, 12,  0, 14,  25, 430,  3)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                2023,  7, 18, 14, 46, 39, 811, 509,  0)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                   2014, 09, 30, 15, 13, 33, 929,  64,  3)>
    Public Sub Test_MeasurementLog_GetAcquireStart_DataFiles( filename As String, year As Integer, month As Integer, day As Integer, hour As Integer, minute As Integer, seconds As Integer, milliseconds As Integer, microsecond As Integer, diffTick As Integer)

        Dim expected = New DateTime(year, month, day, hour, minute, seconds, milliseconds, microsecond).AddTicks(diffTick)
        
        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.log.getAcquireStart()

        Dim diff = actual-expected


        Assert.AreEqual(expected, actual, String.Format("Actual: {0}-{1}-{2} {3}:{4}:{5} {6} {7} {8}", actual.Year, actual.Month, actual.Day, actual.Hour, actual.Minute, actual.Second, actual.Millisecond, actual.Microsecond, diff.Ticks))


    End Sub



    ' These files do not have a measurement log yet.
    <TestMethod()>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz")>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz")>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz")>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz")>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz")>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz")>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz")>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz")>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz")>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz")>
    Public Sub Test_MeasurementLog_GetAcquireStart_DataFiles_NOLOG( filename As String )

        Dim dfw = New DataFileWrapper(filename)


        Try
            Dim actual = dfw.MeasurementInfo.log.getAcquireStart()
            Assert.Fail("Statement above should throw an exception.")
        Catch ex As Exception
            If TypeOf ex IsNot System.NullReferenceException  Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "System.NullReferenceException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try

    End Sub


    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              2020, 10,  6,  5,  0, 30, 475,  19,  5)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              2020, 10,  7,  4,  0, 29, 975, 814,  1)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              2013,  4,  8, 14, 56, 32, 366, 758,  4)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      2019,  8, 20, 15, 53,  5, 171, 359,  4)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                 2021, 10,  4, 15,  1, 21, 182,  15,  2)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                            2017,  2,  8, 13, 50, 59, 956, 653,  8)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                      2017,  2,  8, 13, 50, 59, 956, 653,  8)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  2019, 12, 20, 11, 38,  9, 685, 181,  7)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                2019,  1, 22,  8, 52, 32, 787, 773,  1)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          2017,  4, 20, 12,  0, 14,  25, 430,  3)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   2012, 10, 10, 12,  3, 22, 133, 599,  1)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       2017,  4, 20, 12,  0, 14,  25, 430,  3)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                2023,  7, 18, 14, 46, 39, 811, 509,  0)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                   2014,  9, 30, 15, 13, 33, 929,  64,  3)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                 2011,  6, 11,  9, 28, 55, 421, 875,  0)> ' Remainder is all before measurement log was added.
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                           2011, 12, 14, 13, 50, 27, 840, 103,  9)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                           2011, 12, 14, 13, 51, 58, 621, 353,  9)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                  2011,  5, 19, 13,  6,  7, 265, 652, -270)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                                 2011,  2, 21, 10, 51, 12, 796, 875,  0)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                   2012,  2, 16, 14, 35, 48, 187, 500,  0)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                      2011,  1,  7, 14, 59, 48, 656, 250,  0)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                             2010, 11, 22, 11, 33,  9, 109, 375,  0)>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                       2010, 12,  8, 15,  0, 15, 984, 375,  0)>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                               2010,  6, 16, 13, 10, 58,  31, 250,  0)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                    2011,  9, 26, 17, 10, 54, 548, 980,  2)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                               2011,  9, 26, 17, 10, 54, 548, 980,  2)>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                      2011,  5, 19, 16, 19, 54, 804, 930,  8)>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",    2010, 12,  3, 15, 17,  1, 328, 125,  0)>
    Public Sub Test_Measurement_MeasurementStart_DataFiles( filename As String, year As Integer, month As Integer, day As Integer, hour As Integer, minute As Integer, seconds As Integer, milliseconds As Integer, microsecond As Integer, diffTick As Integer)

        Dim expected = New DateTime(year, month, day, hour, minute, seconds, milliseconds, microsecond).AddTicks(diffTick)
        
        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.MeasurementStart

        Dim diff = actual-expected


        Assert.AreEqual(expected, actual, String.Format("Actual: {0}-{1}-{2} {3}:{4}:{5} {6} {7} {8}", actual.Year, actual.Month, actual.Day, actual.Hour, actual.Minute, actual.Second, actual.Millisecond, actual.Microsecond, diff.Ticks))

    End Sub


    ' Then WithEvents test the different measurements to access measurement durations.

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              600)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              600)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              155)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      180)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                  23)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                             60)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                       60)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  212)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                120)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          360)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   600)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       360)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                 20)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                    60)>
    Public Sub Test_MeasurementLog_getAcquireDuration( filename As String, expected As Integer)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.log.getAqcuireDuration()

        Assert.AreEqual(expected, actual)

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz")>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz")>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz")>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz")>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz")>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz")>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz")>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz")>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz")>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz")>
    Public Sub Test_MeasurementLog_getAcquireDuration_NOLOG( filename As String)

        Dim dfw = New DataFileWrapper(filename)

        Try
            Dim actual = dfw.MeasurementInfo.log.getAqcuireDuration()
            Assert.Fail("Statement above should throw an exception.")
        Catch ex As Exception
            If TypeOf ex IsNot System.NullReferenceException  Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "System.NullReferenceException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              600.0F)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              600.0F)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              155.0F)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      180.0F)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                  23.0F)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                             60.0F)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                       60.0F)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  212.0F)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                120.0F)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          360.0F)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   600.0F)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       360.0F)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                 20.0F)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                    60.0F)>
    Public Sub Test_Measurement_ActualMeasureTime( filename As String, expected As Single)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.ActualMeasureTime

        Assert.AreEqual(expected, actual, 0.001)

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                              159.0F)>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                         59.0F)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                         59.0F)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                               141.0F)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                               45.0F)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                 28.0F)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                    47.0F)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                           70.0F)>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                    179.0F)>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                             27.0F)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                  40.0F)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                             40.0F)>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                    78.0F)>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz", 179.0F)>
    Public Sub Test_Measurement_ActualMeasureTime_NOLOG( filename As String, expected As Single)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.ActualMeasureTime

        Assert.AreEqual(expected, actual, 0.001)
    End Sub

    ' And finally the endtime calculations.

    ' log.getAcuireEnd

    ' Measurement.endAcquireTime.

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              2020, 10,  6,  5, 10, 30, 654, 873, 7)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              2020, 10,  7,  4, 10, 30, 608,  69, 1)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              2013,  4,  8, 14, 59,  7, 494, 631, 2)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      2019,  8, 20, 15, 56,  5, 323, 916, 0)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                 2021, 10,  4, 15,  1, 45, 180, 190, 8)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                            2017,  2,  8, 13, 52,  0, 157,  97, 0)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                      2017,  2,  8, 13, 52,  0, 157,  97, 0)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  2019, 12, 20, 11, 41, 42,   1, 554, 6)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                2019,  1, 22,  8, 54, 32, 970, 384, 1)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          2017,  4, 20, 12,  6, 14, 885, 264, 1)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   2012, 10, 10, 12, 13, 22, 283, 971, 0)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       2017,  4, 20, 12,  6, 14, 885, 264, 1)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                2023,  7, 18, 14, 46, 59, 976, 800, 3)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                   2014,  9, 30, 15, 14, 34, 165, 509, 7)>
    Public Sub Test_MeasurementLog_getAcquireEnd( filename As String, year As Integer, month As Integer, day As Integer, hour As Integer, minute As Integer, seconds As Integer, milliseconds As Integer, microsecond As Integer, diffTick As Integer)


        Dim expected = New DateTime(year, month, day, hour, minute, seconds, milliseconds, microsecond).AddTicks(diffTick)
        
        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.log.getAcquireEnd()

        Dim diff = actual-expected


        Assert.AreEqual(expected, actual, String.Format("Actual: {0}-{1}-{2} {3}:{4}:{5} {6} {7} {8}", actual.Year, actual.Month, actual.Day, actual.Hour, actual.Minute, actual.Second, actual.Millisecond, actual.Microsecond, diff.Ticks))


    End Sub

    <TestMethod()>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz")>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz")>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz")>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz")>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz")>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz")>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz")>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz")>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz")>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz")>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz")>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz")>
    Public Sub Test_MeasurementLog_getAcquireEnd_NOLOG( filename As String)

        Dim dfw = New DataFileWrapper(filename)

        Try
            Dim actual = dfw.MeasurementInfo.log.getAcquireEnd()
            Assert.Fail("Statement above should throw an exception.")
        Catch ex As Exception
            If TypeOf ex IsNot System.NullReferenceException  Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "System.NullReferenceException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                              600)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                              600)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              155)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      180)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                  23)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                             60)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                       60)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  212)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                120)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          360)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   600)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       360)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                 20)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                    60)>
    Public Sub Test_Measurement_endAcquireTime( filename As String, expected As Integer)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.endAcquireTime

        Assert.AreEqual(expected, actual)

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                              159)>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                         59)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                         59)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                               141)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                               45)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                 28)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                    47)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                           70)>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                    179)>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                             27)>  ' !!!! Other problem ?!?!
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                  40)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                             40)>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                    78)>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz", 179)>
    Public Sub Test_Measurement_endAcquireTime_NOLOG( filename As String, expected As Integer)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.MeasurementInfo.endAcquireTime

        Assert.AreEqual(expected, actual)
    End Sub


    ' Add some more checks for derived values, just to make sure that I have not missed something. In theory there would be
    ' no need to add this as we have these tests alread. In real life.



    <TestMethod()>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                            30.68)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                            30.68)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                               10.85)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                    9.87)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                                  97.65)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                   110.04)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                       43.71)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                              39.20)>
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                       100.24)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",      898.20)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                  70.61)>
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                                15.12)>  
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                             63.00)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                       63.00)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                    399.60)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                               399.60)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                6049.95)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  474.88)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                369.60)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                          734.40)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                  2688.00)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                             5118.00)>
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                             5118.00)>
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                      212.94)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       734.40)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                 20.20)>
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",    751.80)>
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                    63.00)>
    Public Sub Test_PumpedVolume( filename As String, expected As Double)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.pumpedVolume

        Assert.AreEqual(expected, actual, 0.001)

    End Sub


    <TestMethod()>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                              9.318)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                              9.624)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                                 0)> ' Analyzed is 0, no downloaded particles.
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                     1.978)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                             Double.NaN)>  ' Huh ?!!?!?
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                    88.780)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                       12.449)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                         Double.NaN)> ' Huh ?!!?!?
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                        3.377)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",     897.653)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",             Double.NaN)> ' Huh ?!!?!? 
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                                0.467)> 
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                            23.867)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                      23.867)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                   311.906)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                              311.906)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                210.957)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  11.223)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",               296.762)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                         469.279)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                 1139.007)> 
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                     167.908)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",      469.279)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                0)> ' Huh, 0 is actually correct, no downloaded particles.
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",    Double.PositiveInfinity)> ' Huh, was actually infinite, Recorded concentration is 0, which leads to infinite analyzed volume.  Bad datafile, correct code.
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                    6.354)>
    Public Sub Test_AnalyzedVolume( filename As String, expected As Double)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.analyzedVolume

        If Double.IsNaN(expected) Then ' Cannot compare NaN so we have to do it like this.
            Assert.IsTrue(Double.IsNaN(actual))
        Else
            Assert.AreEqual(expected, actual, 0.001)
        End If
    End Sub

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz")> ' Mismatch error exception.
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz")> ' Mismatch error exception.
    Public Sub Test_AnalyzedVolume_ConcentrationMismatch( filename As String)

        Dim dfw = New DataFileWrapper(filename)

        Try
            Dim actual = dfw.analyzedVolume
            Assert.Fail("Statement above should throw an exception.")
        Catch ex As Exception
            If TypeOf ex IsNot CytoSense.ConcentrationMisMatchException  Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "CytoSense.ConcentrationMisMatchException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try




    End Sub




    <TestMethod()>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                          3143.412)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                          2726.299)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              682.731)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                 15297.788)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                                Double.NaN)>
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                  1359.884)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                      485.003)>
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                            Double.NaN)> 
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                      9882.527)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",       51.170)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                   0.0)> 
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                              7682.153)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                           1544.032)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                     22.416)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                   22.449)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                              22.449)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                144.100)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz", 461.387)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                20.606)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                         173.809)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                    3.104)> 
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                      18.498)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",       34.922)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                 0.050)> 
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",       0.0)>  
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                  5233.329)>
    Public Sub Test_Concentration( filename As String, expected As Double)

        Dim dfw = New DataFileWrapper(filename)

        Dim actual = dfw.Concentration

        If Double.IsNaN(expected) Then ' Cannot compare NaN so we have to do it like this.
            Assert.IsTrue(Double.IsNaN(actual))
        Else
            Assert.AreEqual(expected, actual, 0.001)
        End If
    End Sub

    <TestMethod()>
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz")> ' Mismatch error exception.
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz")> ' Mismatch error exception.
    Public Sub Test_Concentration_ConcentrationMismatch( filename As String)

        Dim dfw = New DataFileWrapper(filename)

        Try
            Dim actual = dfw.Concentration
            Assert.Fail("Statement above should throw an exception.")
        Catch ex As Exception
            If TypeOf ex IsNot CytoSense.ConcentrationMisMatchException  Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "CytoSense.ConcentrationMisMatchException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try
    End Sub

    ''' <summary>
    ''' We select the preconcentration mode (either for PIC or FTDI) and then do a call to get
    ''' the actual concentration (this is before compensation for smart triggering).
    ''' NOTE: For All instruments after 2017-85, the preconcentration is never used internally,
    ''' and the mode is ignore.  We always return the concentration based on particle counts, NEVER
    ''' the preconcentration, regardless of the mode.
    ''' NOTE: A concentration of -1, means that no preconcentration measurements were done.
    ''' </summary>
    ''' <param name="filename"></param>
    ''' <param name="expected"></param>
    ''' <remarks>
    ''' Maybe we should add some special code for these, to also check the actual preconcentration
    ''' calculations are not messed up.</remarks>

    <TestMethod()>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                          2306.754)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                          3430.081)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                               -1.0)> ' No preconcentration measurent
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                17485.512)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                                   0.0)>  ' Preconcentration measurement exists, but is empty. So counts as 0
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                     0.0)>  ' Is actually 0, lots of 0 measurements
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                       -1.0)>  ' No preconcentration
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                               6.664)> 
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                      9892.401)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",       51.170)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                   0.0)> '  Is actually 0
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                                -1.0)> ' No Preconcentration measurement
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                            431.459)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                      431.459)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                     21.729)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                                21.729)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                  -1.0)>  ' No Preconcnetration measurement
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  550.493)>  
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                 18.473)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                         1558.498)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   134.374)> 
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                                0.680)> 
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                                0.513)> 
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                       17.242)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",      1558.498)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                  0.049)> 
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",      0.0)>   ' Huh, was actually 0, is not actually the preconcentration, but the measurement concentration because of FJ electroncis.
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                  4971.749)>
    Public Sub Test_Preconcentration( filename As String, expected As Double)

        Dim dfw = New DataFileWrapper(filename)

        Dim mode = If(dfw.CytoSettings.hasaPIC, ConcentrationModeEnum.Pre_measurement_PIC, ConcentrationModeEnum.Pre_measurement_FTDI)

        Dim actual = dfw.ActualConcentration(mode)

        Assert.AreEqual(expected, actual, 0.001)

    End Sub

    <TestMethod()>
    <DataRow("DataFiles/1 2011-12-14 13u50.cyz",                                          3143.412)>
    <DataRow("DataFiles/1 2011-12-14 13u51.cyz",                                          2726.299)>
    <DataRow("DataFiles/1p6um NF beads 2013-04-08 14u56.cyz",                              682.731)>
    <DataRow("DataFiles/1p6umbeads 2011-05-19 13u06.cyz",                                15297.788)>
    <DataRow("DataFiles/1umFLYbeads 2011-02-21 10u51.cyz",                               Double.NaN)> ' Huh ??
    <DataRow("DataFiles/Algae and beads very fast 2012-02-16 14u35.cyz",                  1359.884)>
    <DataRow("DataFiles/algjes 2011-01-07 14u59.cyz",                                     -1.0)>  ' No centration measurement ?!?!!?
    <DataRow("DataFiles/algjes machteld 2010-11-22 11u33.cyz",                            Double.NaN)> ' Huh ??
    <DataRow("DataFiles/beads 2010-12-08 15u00.cyz",                                      9882.527)>
    <DataRow("DataFiles/beads Measurement - Medium sensitivity 2019-08-20 15h50.cyz",       51.170)>
    <DataRow("DataFiles/beads reservoir measurement 2021-10-04 15h00.cyz",                   0.0)> ' Is actually 0
    <DataRow("DataFiles/beads1.6u.cyz-2010-06-16 13-10.CYZ",                                -1.0)> ' No concentration available ???
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50.cyz",                           1544.032)>
    <DataRow("DataFiles/BeadsCalibration 2017-02-08 13h50_Beads.cyz",                     1544.032)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10.cyz",                                     22.449)>
    <DataRow("DataFiles/BerreIIF 2011-09-26 17u10_orig.cyz",                                22.449)>
    <DataRow("DataFiles/d0_a1_run_3 2011-06-11 09u28.cyz",                                 144.100)>
    <DataRow("DataFiles/dsc sea water  sch haven oud 2019-12-20 11h38_All No Images.cyz",  550.493)>
    <DataRow("DataFiles/FunctionalTest_measurement#1 2019-01-22 08h52.cyz",                 20.606)>
    <DataRow("DataFiles/LW_2017_protocol_1 2017-04-20 12h00.cyz",                         1672.082)>
    <DataRow("DataFiles/Maaswater gevoeliger 256K 2012-10-10 12u03.cyz",                   855.026)> 
    <DataRow("DataFiles/nano_cend16_20 2020-10-06 05u00.cyz",                               19.686)> 
    <DataRow("DataFiles/nano_cend16_20 2020-10-07 04u00.cyz",                               12.400)> 
    <DataRow("DataFiles/pollen 2011-05-19 16u19.cyz",                                       18.498)>
    <DataRow("DataFiles/profiles_LW_2017_protocol_1 2017-04-20 12h00_New Set 2.cyz",      1672.082)>
    <DataRow("DataFiles/ruistest_1 2023-07-18 14h46_2.cyz",                                  0.050)> 
    <DataRow("DataFiles/scenedesmus 230410 gemengd in kraanwater 2010-12-03 15u17.cyz",      0.0)> ' Huh i sactually 0
    <DataRow("DataFiles/Segmented 2014-09-30 15u13.cyz",                                  5233.329)>
    Public Sub Test_MeasurementConcentration( filename As String, expected As Double)

        Dim dfw = New DataFileWrapper(filename)

        Dim mode = If(dfw.CytoSettings.hasaPIC, ConcentrationModeEnum.During_measurement_PIC, ConcentrationModeEnum.During_measurement_FTDI)

        Dim actual = dfw.ActualConcentration(mode)

        If Double.IsNaN(expected) Then ' Cannot compare NaN so we have to do it like this.
            Assert.IsTrue(Double.IsNaN(actual))
        Else
            Assert.AreEqual(expected, actual, 0.001)
        End If
    End Sub

    ' Some data that has no acquire start in it. Used for testing error cases, or no valid start, e.g. an end before a start.
    Public Shared ReadOnly Property MeasurementLogTestData_NoAcquireStart As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog(), New DateTime(2025,1,1,12,23,56)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.PreConcentration, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,1,2,3,3,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)}
            }
        End Get
    End Property


    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_NoAcquireStart))>
    Public Sub Test_MeasurementStartFromLog_NoStart( log As MeasurementLog,  expected As DateTime)

        Try
            Dim actual = log.getAcquireStart()
            Assert.Fail("Statement above should throw an InvalidOperationException because there is no start.")
        Catch ex As System.Exception
            If TypeOf ex IsNot MeasurementLog.ItemCannotBeFoundException Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "MeasurementLog.ItemCannotBeFoundException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try
    End Sub



    ' Some data that has no acquire start in it. Used for testing error cases
    Public Shared ReadOnly Property MeasurementLogTestData_NoAcquireEnd As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog(), New DateTime(2025,1,1,12,23,56)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.PreConcentration, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)}, ' Invalid last entry, a start after an end.
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,5,5)) 
                                    })), 
                             New DateTime(2025,1,1,12,23,56)}
            }
        End Get
    End Property


    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_NoAcquireEnd))>
    Public Sub Test_MeasurementEndFromLog_NoEnd( log As MeasurementLog,  expected As DateTime)

        Try
            Dim actual = log.getAcquireEnd()
            Assert.Fail("Statement above should throw an InvalidOperationException because there is no end.")
        Catch ex As System.Exception
            If TypeOf ex IsNot MeasurementLog.ItemCannotBeFoundException Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "MeasurementLog.ItemCannotBeFoundException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try
    End Sub


    Public Shared ReadOnly Property MeasurementLogTestData_Start As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,1,2,3,7,5))
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,2,2,3,4,5)},   '  Now add entries with multiple start, with or with out endings, Only the first one should be reported.
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,5,5))
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,8,5))
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush, MeasurementLog.BeginOrEndEnum.Ending, New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,5,5)) 
                                    })), 
                             New DateTime(2025,2,2,3,4,5)}
            }
        End Get
    End Property


    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_Start))>
    Public Sub Test_MeasurementStartFromLog( log As MeasurementLog,  expected As DateTime)

            Dim actual = log.getAcquireStart()

            Assert.AreEqual(expected,actual)

    End Sub


    Public Shared ReadOnly Property MeasurementLogTestData_Ending As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5))
                                    })), 
                             New DateTime(2025,1,2,3,7,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,7,5))
                                    })), 
                             New DateTime(2025,2,2,3,7,5)}, ' Provide Multiple endings, last one should be used 
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,3,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,4,5)) 
                                    })), 
                             New DateTime(2025,1,2,3,4,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5))
                                    })), 
                             New DateTime(2025,1,2,3,7,5)},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,3,15)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,7,5))
                                    })), 
                             New DateTime(2025,2,2,3,7,5)}
            }
        End Get
    End Property


    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_Ending))>
    Public Sub Test_MeasurementEndFromLog( log As MeasurementLog,  expected As DateTime)

            Dim actual = log.getAcquireEnd()

            Assert.AreEqual(expected,actual)

    End Sub


    Public Shared ReadOnly Property MeasurementLogTestData_AcquireDuration As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5))
                                    })), 
                             180},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,7,5))
                                    })), 
                             180}, ' Now multiple intervals, should take combined length.
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,8,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,9,5))
                                    })), 
                             240},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,4,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,7,6)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,8,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,8,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,9,5))
                                    })), 
                             240},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,8,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,9,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,10,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,12,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,13,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,14,5))
                                    })), 
                             420}
            }
        End Get
    End Property

    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_AcquireDuration))>
    Public Sub Test_AcquireDurationFromLog( log As MeasurementLog,  expected As Integer)

            Dim actual = log.getAqcuireDuration()

            Assert.AreEqual(expected,actual)

    End Sub

    ' Either there is no beginning, or no ending, or both.  So we have no valid interval. 

    Public Shared ReadOnly Property MeasurementLogTestData_AcquireDuration_NoDuration As IEnumerable(Of Object()) 
        Get
            Return { 
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4))
                                    })), 
                             180},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5))
                                    })), 
                             180},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,2,2,3,3,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,4,4)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,2,2,3,7,5))
                                    })), 
                             180}, ' Now multiple entries, but at least one invalid interval.
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,8,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,9,5))
                                    })), 
                             180},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,8,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,9,5))
                                    })), 
                             180},
                New Object() {New MeasurementLog( New List(Of MeasurementLog.LogItem)({ 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Begining, New DateTime(2025,1,2,3,4,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,7,5)),
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Acquiring, MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,8,5)), 
                                    New MeasurementLog.LogItem(MeasurementLog.Tasks.Flush,     MeasurementLog.BeginOrEndEnum.Ending,   New DateTime(2025,1,2,3,9,5))
                                    })), 
                             180}
            }
        End Get
    End Property

    <TestMethod()>
    <DynamicData(NameOf(MeasurementLogTestData_AcquireDuration_NoDuration))>
    Public Sub Test_AcquireDurationFromLog_NoDuration( log As MeasurementLog,  expected As Integer)
        Try
            Dim actual = log.getAqcuireDuration()
            Assert.Fail("Statement above should throw an InvalidOperationException because there is no end.")
        Catch ex As System.Exception
            If TypeOf ex IsNot MeasurementLog.ItemCannotBeFoundException Then
                    throw new AssertFailedException(String.Format(
                        CultureInfo.InvariantCulture,
                        "ExceptionAssert.Throws failed. Expected exception type: {0}. Actual exception type: {1}. Exception message: {2}",
                        "MeasurementLog.ItemCannotBeFoundException",
                        ex.GetType().FullName,
                        ex.Message))
            End If
        End Try
    End Sub



End Class
