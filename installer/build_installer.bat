1.20.0echo off
rem Creates BlueModbusScanner_Setup_1.20.0.exe. Needs NSIS 3 (https://nsis.sourceforge.io).
rem First run ..\src\build.bat, so that ..\src\BlueModbusScanner.exe exists.
cd /d "%~dp0"
set "MAKENSIS=%ProgramFiles(x86)%\NSIS\makensis.exe"
if not exist "%MAKENSIS%" set "MAKENSIS=%ProgramFiles%\NSIS\makensis.exe"
if not exist "%MAKENSIS%" ( echo makensis.exe not found - install NSIS 3. & pause & exit /b 1 )
if not exist "..\src\BlueModbusScanner.exe" ( echo ..\src\BlueModbusScanner.exe is missing - run ..\src\build.bat first & pause & exit /b 1 )
"%MAKENSIS%" /V2 BlueModbusScanner.nsi
if errorlevel 1 ( echo BUILDING THE INSTALLER FAILED. & pause & exit /b 1 )
echo Done: BlueModbusScanner_Setup_1.20.0.exe
pause
