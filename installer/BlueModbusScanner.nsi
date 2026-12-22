; BlueModbus Scanner installer (NSIS 3, Unicode), in English and Romanian (follows the Windows language)
; Per-user installation: no administrator rights.
; Build:  makensis -DVERSION=1.20.0 BlueModbusScanner.nsi

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

!ifndef VERSION
  !define VERSION "1.20.0"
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
VIAddVersionKey "FileDescription" "${APPNAME} Setup"

!define MUI_ICON   "${SRCDIR}\app.ico"
!define MUI_UNICON "${SRCDIR}\app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "$(WELCOME_TITLE)"
!define MUI_WELCOMEPAGE_TEXT "$(WELCOME_TEXT)"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "$(RUN_APP)"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\${MANUAL}"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(OPEN_MANUAL)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Romanian"

!macro TEXT name en ro
  LangString ${name} ${LANG_ENGLISH} `${en}`
  LangString ${name} ${LANG_ROMANIAN} `${ro}`
!macroend
!insertmacro TEXT WELCOME_TITLE "${APPNAME} ${VERSION} Setup" "Instalare ${APPNAME} ${VERSION}"
!insertmacro TEXT WELCOME_TEXT "Test tool for Modbus RTU (COM), Modbus TCP and RTU over TCP, with a slave simulator.$\r$\nAuthor: ${AUTHOR}$\r$\n$\r$\nNote: this is a test and diagnostics tool for internal use, not a professional product, and it has no warranty. Do not use it to control or permanently monitor an installation.$\r$\n$\r$\nIt is installed only for the current user, without administrator rights. An older version (including “Modbus Scanner”) is replaced; the settings are kept." "Unealtă de test pentru Modbus RTU (COM), Modbus TCP și RTU over TCP, cu simulator de slave.$\r$\nAutor: ${AUTHOR}$\r$\n$\r$\nAtenție: este o unealtă de test și diagnoză pentru uz intern, nu un produs profesional, și nu are garanții. Nu o folosi pentru comanda sau monitorizarea permanentă a unei instalații.$\r$\n$\r$\nSe instalează doar pentru utilizatorul curent, fără drepturi de administrator. O versiune mai veche (inclusiv „Modbus Scanner”) este înlocuită; setările rămân."
!insertmacro TEXT RUN_APP "Start ${APPNAME}" "Pornește ${APPNAME}"
!insertmacro TEXT OPEN_MANUAL "Open the manual (PDF, in Romanian)" "Deschide manualul (PDF)"
!insertmacro TEXT SEC_MAIN "${APPNAME} (required)" "${APPNAME} (obligatoriu)"
!insertmacro TEXT SEC_DESKTOP "Desktop shortcut" "Scurtătură pe desktop"
!insertmacro TEXT SEC_ASSOC "Open .mbl files with ${APPNAME}" "Deschide fișierele .mbl cu ${APPNAME}"
!insertmacro TEXT DESC_MAIN "The application, the PDF manual and the Start menu shortcuts." "Programul, manualul PDF și scurtăturile din meniul Start."
!insertmacro TEXT DESC_DESKTOP "Puts a ${APPNAME} icon on the desktop." "Pune o pictogramă ${APPNAME} pe desktop."
!insertmacro TEXT DESC_ASSOC "Double-clicking a .mbl list (from a colleague, from a USB stick) opens it directly in ${APPNAME}." "Dublu-click pe o listă .mbl (de la un coleg, de pe stick) o deschide direct în ${APPNAME}."
!insertmacro TEXT LIST_TYPE "${APPNAME} register list" "Listă de registre ${APPNAME}"
!insertmacro TEXT APP_HINT "Read, write, decode and simulate Modbus" "Citire, scriere, decodare și simulare Modbus"
!insertmacro TEXT STILL_OPEN "${APPNAME} is still open, so the update to ${VERSION} was not done. Close all its windows and try again." "${APPNAME} e încă deschis, deci actualizarea la ${VERSION} nu s-a făcut. Închide toate ferestrele lui și încearcă din nou."

; /UPDATE = started from the application (1.19): waits for it to close, installs silently and starts it again.
; Dezinstalare.exe and CITESTE.txt keep their old names: installed versions look for them.
Var Update

Section "$(SEC_MAIN)" SecMain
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
        MessageBox MB_OK|MB_ICONEXCLAMATION "$(STILL_OPEN)"
        Abort
      ${EndIf}
      Sleep 250
    ${Loop}
  ${EndIf}
  ; the old "Modbus Scanner" (1.3) is uninstalled silently; the application takes over its settings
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
  File "${DOCDIR}\README.txt"
  Delete "$INSTDIR\CITESTE.txt"
  WriteUninstaller "$INSTDIR\Dezinstalare.exe"

  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "$(APP_HINT)"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Manual ${APPNAME}.lnk" "$INSTDIR\${MANUAL}"
  Delete "$SMPROGRAMS\${APPNAME}\Dezinstalează ${APPNAME}.lnk"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Uninstall ${APPNAME}.lnk" "$INSTDIR\Dezinstalare.exe"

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

Section "$(SEC_DESKTOP)" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

; register lists (.mbl) open in the application by double-click (current user only)
Section "$(SEC_ASSOC)" SecAssoc
  WriteRegStr HKCU "Software\Classes\.mbl" "" "BlueModbusScanner.List"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List" "" "$(LIST_TYPE)"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List\DefaultIcon" "" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "Software\Classes\BlueModbusScanner.List\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain}    "$(DESC_MAIN)"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "$(DESC_DESKTOP)"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssoc}   "$(DESC_ASSOC)"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; last section: restart after an update
Section "-Restart"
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
    ; keeps the choices made at installation: no shortcut or association if they are missing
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
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\CITESTE.txt"
  Delete "$INSTDIR\BlueModbusScanner_eroare.txt"
  Delete "$INSTDIR\Dezinstalare.exe"
  RMDir  "$INSTDIR"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Manual ${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Uninstall ${APPNAME}.lnk"
  RMDir  "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  ; the .mbl association, only if it is still ours
  ReadRegStr $0 HKCU "Software\Classes\.mbl" ""
  StrCmp $0 "BlueModbusScanner.List" 0 +2
    DeleteRegKey HKCU "Software\Classes\.mbl"
  DeleteRegKey HKCU "Software\Classes\BlueModbusScanner.List"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  ; the settings in %APPDATA%\BlueModbusScanner stay (lists, connections, simulator registers)
SectionEnd
