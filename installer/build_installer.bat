@echo off
rem Creeaza BlueModbusScanner_Setup_1.12.1.exe. Trebuie NSIS 3 instalat (https://nsis.sourceforge.io).
rem Inainte: ruleaza ..\src\build.bat ca sa existe ..\src\BlueModbusScanner.exe
cd /d "%~dp0"
set "MAKENSIS=%ProgramFiles(x86)%\NSIS\makensis.exe"
if not exist "%MAKENSIS%" set "MAKENSIS=%ProgramFiles%\NSIS\makensis.exe"
if not exist "%MAKENSIS%" ( echo Nu am gasit makensis.exe - instaleaza NSIS 3. & pause & exit /b 1 )
if not exist "..\src\BlueModbusScanner.exe" ( echo Lipseste ..\src\BlueModbusScanner.exe - ruleaza intai ..\src\build.bat & pause & exit /b 1 )
"%MAKENSIS%" /V2 /DVERSION=1.12.1 BlueModbusScanner.nsi
if errorlevel 1 ( echo CREAREA INSTALLER-ULUI A ESUAT. & pause & exit /b 1 )
echo Gata: BlueModbusScanner_Setup_1.12.1.exe
pause
