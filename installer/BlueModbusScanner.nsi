; Installer BlueModbus Scanner (NSIS 3, Unicode)
; Instalare per-utilizator: nu cere drepturi de administrator.
; Compilare:  makensis -DVERSION=1.19.2 BlueModbusScanner.nsi

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

!ifndef VERSION
  !define VERSION "1.19.2"
!endif
!ifndef SRCDIR
  !define SRCDIR "..\src"
!endif
!ifndef EXEDIR
  !define EXEDIR "..\src"
!endif
!ifndef DOCDIR
  !define DOCDIR "..\docs"
!endif
!define APPNAME   "BlueModbus Scanner"
!define AUTHOR    "Gabriel Baraboi"
!define EXE       "BlueModbusScanner.exe"
!define MANUAL    "Manual_BlueModbus_Scanner.pdf"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\BlueModbusScanner"
!define OLDKEY    "Software\Microsoft\Windows\CurrentVersion\Uninstall\ModbusScanner"

Name "${APPNAME} ${VERSION}"
OutFile "BlueModbusScanner_Setup_${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\${APPNAME}"
InstallDirRegKey HKCU "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${APPNAME} ${VERSION} · ${AUTHOR}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName"     "${APPNAME}"
VIAddVersionKey "ProductVersion"  "${VERSION}"
VIAddVersionKey "FileVersion"     "${VERSION}"
VIAddVersionKey "CompanyName"     "${AUTHOR}"
VIAddVersionKey "LegalCopyright"  "© 2026 ${AUTHOR}"
VIAddVersionKey "FileDescription" "Instalare ${APPNAME}"

!define MUI_ICON   "${SRCDIR}\app.ico"
!define MUI_UNICON "${SRCDIR}\app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Instalare ${APPNAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Unealtă de test pentru Modbus RTU (COM), Modbus TCP și RTU over TCP, cu simulator de slave.$\r$\nAutor: ${AUTHOR}$\r$\n$\r$\nAtenție: este o unealtă de test și diagnoză pentru uz intern, nu un produs profesional, și nu are garanții. Nu o folosi pentru comanda sau monitorizarea permanentă a unei instalații.$\r$\n$\r$\nSe instalează doar pentru utilizatorul curent, fără drepturi de administrator. O versiune mai veche (inclusiv „Modbus Scanner”) este înlocuită; setările rămân."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Pornește ${APPNAME}"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\${MANUAL}"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Deschide manualul (PDF)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Romanian"

; /UPDATE = pornit din program (1.19): așteaptă să se închidă, instalează în liniște și îl pornește din nou
Var Update

Section "${APPNAME} (obligatoriu)" SecMain
  SectionIn RO
  ${If} $Update == 1
  ${AndIf} ${FileExists} "$INSTDIR\${EXE}"
    StrCpy $R1 0
    ${Do}
      ClearErrors
      FileOpen $R0 "$INSTDIR\${EXE}" a
      ${IfNot} ${Errors}
        FileClose $R0
        ${ExitDo}
      ${EndIf}
      IntOp $R1 $R1 + 1
      ${If} $R1 > 120
        MessageBox MB_OK|MB_ICONEXCLAMATION "${APPNAME} e încă deschis, deci actualizarea la ${VERSION} nu s-a făcut. Închide toate ferestrele lui și încearcă din nou."
        Abort
      ${EndIf}
      Sleep 250
    ${Loop}
  ${EndIf}
  ; vechiul "Modbus Scanner" (1.3) se dezinstalează în liniște; setările lui sunt preluate de program
  ReadRegStr $0 HKCU "${OLDKEY}" "InstallLocation"
  StrCmp $0 "" noold
    IfFileExists "$0\Dezinstalare.exe" 0 noold
      ExecWait '"$0\Dezinstalare.exe" /S _?=$0'
      Delete "$0\Dezinstalare.exe"
      RMDir "$0"
  noold:
  SetOutPath "$INSTDIR"
  File "${EXEDIR}\${EXE}"
  File "${DOCDIR}\${MANUAL}"
  File "${DOCDIR}\CITESTE.txt"
  WriteUninstaller "$INSTDIR\Dezinstalare.exe"

  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "Citire, scriere, decodare și simulare Modbus"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Manual ${APPNAME}.lnk" "$INSTDIR\${MANUAL}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Dezinstalează ${APPNAME}.lnk" "$INSTDIR\Dezinstalare.exe"

  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayName"     "${APPNAME}"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayVersion"  "${VERSION}"
  WriteRegStr   HKCU "${UNINSTKEY}" "Publisher"       "${AUTHOR}"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayIcon"     "$INSTDIR\${EXE},0"
  WriteRegStr   HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Dezinstalare.exe"'
  WriteRegStr   HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Dezinstalare.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$0"
SectionEnd

Section "Scurtătură pe desktop" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

; listele de registre (.mbl) se deschid cu dublu-click în program (doar pentru utilizatorul curent)
Section "Deschide fișierele .mbl cu ${APPNAME}" SecAssoc
  WriteRegStr HKCU "Software\Classes\.mbl" "" "BlueModbusScanner.List"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List" "" "Listă de registre ${APPNAME}"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List\DefaultIcon" "" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain}    "Programul, manualul PDF și scurtăturile din meniul Start."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Pune o pictogramă ${APPNAME} pe desktop."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssoc}   "Dublu-click pe o listă .mbl (de la un coleg, de pe stick) o deschide direct în ${APPNAME}."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ultima secțiune: repornirea după actualizare
Section "-Repornire"
  ${If} $Update == 1
    Exec '"$INSTDIR\${EXE}" --dupa-actualizare 0'
  ${EndIf}
SectionEnd

Function .onInit
  StrCpy $Update 0
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/UPDATE" $1
  ${IfNot} ${Errors}
    StrCpy $Update 1
    ; rămâne cum ai ales la instalare: fără scurtătură sau asociere dacă nu le ai
    ${IfNot} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
      !insertmacro UnselectSection ${SecDesktop}
    ${EndIf}
    ReadRegStr $0 HKCU "Software\Classes\.mbl" ""
    ${If} $0 != "BlueModbusScanner.List"
      !insertmacro UnselectSection ${SecAssoc}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\${MANUAL}"
  Delete "$INSTDIR\CITESTE.txt"
  Delete "$INSTDIR\BlueModbusScanner_eroare.txt"
  Delete "$INSTDIR\Dezinstalare.exe"
  RMDir  "$INSTDIR"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Manual ${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Dezinstalează ${APPNAME}.lnk"
  RMDir  "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  ; asocierea .mbl, doar dacă e încă a noastră
  ReadRegStr $0 HKCU "Software\Classes\.mbl" ""
  StrCmp $0 "BlueModbusScanner.List" 0 +2
    DeleteRegKey HKCU "Software\Classes\.mbl"
  DeleteRegKey HKCU "Software\Classes\BlueModbusScanner.List"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  ; setările din %APPDATA%\BlueModbusScanner rămân (liste, conexiuni, registrele simulatorului)
SectionEnd
