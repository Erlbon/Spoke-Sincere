; Sincere's setup. pack.ps1 compiles it: makensis /DVERSION=0.1.0.2 /DVERSION4=0.1.0.2 /DSRCDIR=<files> /DOUTFILE=<exe>
;
; For one user, without administrator rights, as Roda's own setup. The folder and the record in the registry are the
; ones Roda's Spoke manager looks for (roadmap 2625B, 2673A): it then shows Sincere as "Installed by its own setup".

Unicode True
SetCompressor /SOLID lzma
Name "Sincere"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Spoke-Sincere"
RequestExecutionLevel user
ManifestDPIAware true

!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Spoke-Sincere"
!define RECORD "Software\Spokes\Sincere"
!define PUTBY "Spoke-Sincere setup"

VIProductVersion "${VERSION4}"
VIAddVersionKey "ProductName" "Sincere"
VIAddVersionKey "FileDescription" "Sincere setup"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Apache License 2.0"

!define MUI_ABORTWARNING
!define MUI_ICON "..\src\Sincere.App\Sincere.ico"
!define MUI_UNICON "..\src\Sincere.App\Sincere.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\SincereWindow.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start Sincere now"
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; A program that runs cannot be replaced. It is never closed from here: a disk test or a sensor log may be running.
!macro WaitForSincere FILE
  ClearErrors
  ${If} ${FileExists} "$INSTDIR\${FILE}"
    ${Do}
      ClearErrors
      FileOpen $0 "$INSTDIR\${FILE}" a
      ${IfNot} ${Errors}
        FileClose $0
        ${ExitDo}
      ${EndIf}
      ${If} ${Cmd} `MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Sincere is running. Close it, then press Retry." /SD IDCANCEL IDCANCEL`
        SetErrorLevel 2
        Quit
      ${EndIf}
    ${Loop}
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "Sincere needs 64-bit Windows 10 or 11." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
FunctionEnd

Section "Sincere (required)" secSincere
  SectionIn RO
  !insertmacro WaitForSincere "SincereWindow.exe"
  !insertmacro WaitForSincere "sincere.exe"
  SetOutPath "$INSTDIR"
  File "${SRCDIR}\SincereWindow.exe"
  File "${SRCDIR}\sincere.exe"
  File "${SRCDIR}\README.md"
  File "${SRCDIR}\LICENSE"
  File "${SRCDIR}\THIRD-PARTY-NOTICES.md"
  SetOutPath "$INSTDIR\Fonts"
  File "${SRCDIR}\Fonts\*-OFL.txt"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall Sincere.exe"
  CreateShortcut "$SMPROGRAMS\Sincere.lnk" "$INSTDIR\SincereWindow.exe"

  WriteRegStr HKCU "${RECORD}" "Folder" "$INSTDIR"
  WriteRegStr HKCU "${RECORD}" "Version" "${VERSION}"
  WriteRegStr HKCU "${RECORD}" "PutBy" "${PUTBY}"

  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "Sincere"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\SincereWindow.exe"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Erlbon"
  WriteRegStr HKCU "${UNINSTKEY}" "URLInfoAbout" "https://github.com/Erlbon/Spoke-Sincere"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall Sincere.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall Sincere.exe" /S'
  SectionGetSize ${secSincere} $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
SectionEnd

Section /o "Desktop icon" secDesktop
  CreateShortcut "$DESKTOP\Sincere.lnk" "$INSTDIR\SincereWindow.exe"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${secSincere} "The window, the command line (sincere.exe), a Start menu entry and the uninstaller."
  !insertmacro MUI_DESCRIPTION_TEXT ${secDesktop} "Puts Sincere on the desktop too."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; Only what the setup put there: reports and logs somebody saved in the folder stay, and the folder with them.
Section "Uninstall"
  !insertmacro WaitForSincere "SincereWindow.exe"
  !insertmacro WaitForSincere "sincere.exe"
  Delete "$INSTDIR\SincereWindow.exe"
  Delete "$INSTDIR\sincere.exe"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.md"
  Delete "$INSTDIR\Fonts\*-OFL.txt"
  RMDir "$INSTDIR\Fonts"
  Delete "$INSTDIR\Uninstall Sincere.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Sincere.lnk"
  Delete "$DESKTOP\Sincere.lnk"
  DeleteRegKey HKCU "${RECORD}"
  DeleteRegKey /ifempty HKCU "Software\Spokes"
  DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd
