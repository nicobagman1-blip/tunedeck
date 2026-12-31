; Installs TuneDeck Player for the current user, without admin rights (Q23, ADR 0011).
; Build: makensis player/installer/player.nsi (NSIS 3; from Linux or Windows)
Unicode true
Target amd64-unicode
SetCompressor /SOLID lzma
RequestExecutionLevel user
ManifestDPIAware true

!define NAME "TuneDeck Player"
!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TuneDeckPlayer"
!define BROWSER_KEY "SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"
; The songs added to the player and its settings: a browser profile of its own, so that clearing the
; everyday browser's data doesn't touch them. Kept when a newer version is installed over this one.
!define DATA "$LOCALAPPDATA\TuneDeckPlayer"

Name "${NAME}"
!ifndef OUTPUT
  !define OUTPUT "TuneDeck-Player-Setup.exe"
!endif
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\TuneDeckPlayer"
BrandingText "${NAME} ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "MIT licence"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!define MUI_ICON "player.ico"
!define MUI_UNICON "player.ico"
!define MUI_WELCOMEPAGE_TITLE "Install ${NAME}"
!define MUI_WELCOMEPAGE_TEXT "This installs ${NAME} for you on this PC, with shortcuts in the Start menu and on the desktop.$\r$\n$\r$\nIt opens in a window of its own, using Microsoft Edge or Google Chrome."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "${NAME} is installed"
!define MUI_FINISHPAGE_TEXT "In the player, choose Add a folder and pick the copy of your player's files."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Start ${NAME}"
!define MUI_FINISHPAGE_RUN_FUNCTION Start
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Var Browser

Function .onInit
  ReadRegStr $Browser HKLM "${BROWSER_KEY}\msedge.exe" ""
  ${If} $Browser == ""
  ${OrIfNot} ${FileExists} "$Browser"
    ReadRegStr $Browser HKLM "${BROWSER_KEY}\chrome.exe" ""
  ${EndIf}
  ${If} $Browser == ""
  ${OrIfNot} ${FileExists} "$Browser"
    ReadRegStr $Browser HKCU "${BROWSER_KEY}\chrome.exe" ""
  ${EndIf}
  ${If} $Browser == ""
  ${OrIfNot} ${FileExists} "$Browser"
    MessageBox MB_ICONSTOP "${NAME} needs Microsoft Edge or Google Chrome. Install one of them, then run this again." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
FunctionEnd

Function Start
  ExecShell "" "$SMPROGRAMS\${NAME}.lnk"
FunctionEnd

Section
  SetOutPath "$INSTDIR"
  File "..\index.html"
  File "..\player.css"
  File "..\library.js"
  File "..\app.js"
  File "..\sw.js"
  File "..\manifest.webmanifest"
  File "..\icon-192.png"
  File "..\icon-512.png"
  File "player.ico"
  File "..\..\LICENSE"

  StrCpy $0 '--app="file:///$INSTDIR\index.html" --user-data-dir="${DATA}" --no-first-run --no-default-browser-check --window-size=1100,680'
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$Browser" "$0" "$INSTDIR\player.ico"
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$Browser" "$0" "$INSTDIR\player.ico"

  WriteUninstaller "$INSTDIR\uninstall.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\player.ico"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  ; File by file, so nothing that isn't the player's is ever removed.
  Delete "$INSTDIR\index.html"
  Delete "$INSTDIR\player.css"
  Delete "$INSTDIR\library.js"
  Delete "$INSTDIR\app.js"
  Delete "$INSTDIR\sw.js"
  Delete "$INSTDIR\manifest.webmanifest"
  Delete "$INSTDIR\icon-192.png"
  Delete "$INSTDIR\icon-512.png"
  Delete "$INSTDIR\player.ico"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"

  ${If} ${FileExists} "${DATA}\*.*"
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also remove the songs you added to the player, and its settings?$\r$\n$\r$\nOnly the player's own copies are removed. Your original files stay. Close the player first." /SD IDNO IDNO keep
    RMDir /r "${DATA}"
    ${If} ${FileExists} "${DATA}\*.*"
      MessageBox MB_ICONEXCLAMATION "Some files are still in use. Close the player and delete this folder yourself:$\r$\n${DATA}" /SD IDOK
    ${EndIf}
    keep:
  ${EndIf}
SectionEnd
