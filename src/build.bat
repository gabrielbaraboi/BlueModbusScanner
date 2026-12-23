@echo off
rem Compiles BlueModbus Scanner with the C# compiler included in Windows (.NET Framework 4.x)
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo csc.exe not found - is .NET Framework 4 missing?
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:app.ico /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:BlueModbusScanner.exe Program.cs Modbus.cs ModbusDecoder.cs Terminal.cs RegScan.cs Tags.cs ChartPanel.cs Dialogs.cs MainForm.cs MainForm.Chart.cs MainForm.Discovery.cs MainForm.Traffic.cs MainForm.Terminal.cs MainForm.Parser.cs MainForm.HexConv.cs MainForm.RegScan.cs MainForm.GridMenu.cs MainForm.GridEdit.cs MainForm.Templates.cs Slave.cs MainForm.Slave.cs Plc.cs Xlsx.cs MainForm.Undo.cs MainForm.ReadExtras.cs MainForm.Write.cs MainForm.Decode.cs MainForm.Ports.cs MainForm.Import.cs MainForm.Export.cs SafeFile.cs SingleInstance.cs MainForm.Persist.cs WriteLog.cs MainForm.Status.cs MainForm.Flow.cs Glyphs.cs Scaling.cs MainForm.Links.cs MainForm.BigDisplay.cs MainForm.Nav.cs MainForm.Look.cs Theme.cs MainForm.Assist.cs MainForm.LineTest.cs ManualPages.cs Limits.cs MainForm.Watch.cs MainForm.Diagnose.cs MainForm.Groups.cs MainForm.ChartTools.cs MainForm.Recipe.cs MainForm.Identify.cs MainForm.Wizard.cs MainForm.Anim.cs IdMap.cs Bits.cs MainForm.Detail.cs MainForm.Dials.cs MainForm.Palette.cs Curve.cs LogBox.cs RegMap.cs MainForm.LinkMap.cs BusWatch.cs MainForm.BusWatch.cs ChartHistory.cs MainForm.ChartHistory.cs DeviceLib.cs MainForm.Devices.cs Updater.cs MainForm.Update.cs Lang.cs Lang.Ro.cs
if errorlevel 1 (
  echo.
  echo BUILD FAILED - see the messages above.
  pause
  exit /b 1
)
echo.
echo Done: BlueModbusScanner.exe was created in the "src" folder.
start "" "%~dp0BlueModbusScanner.exe"
timeout /t 3 >nul
