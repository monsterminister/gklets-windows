; Installer for Gklets, built by release.sh with makensis (NSIS 3).
;
; Installs for the current user only and needs no administrator rights:
;   program   %LOCALAPPDATA%\Programs\Gklets   (belongs to the installer, replaced by every update)
;   settings  %APPDATA%\Gklets                 (made by Gklets itself, never touched by the installer)
;
; Silent:  Gklets-Setup-VERSION.exe /S [/AUTOSTART]     "%LOCALAPPDATA%\Programs\Gklets\Uninstall.exe" /S
; Exit code 0 = done, 1 = cancelled, 2 = not possible.

SetCompressor /SOLID lzma
!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include FileFunc.nsh

!define FOLDER "$LOCALAPPDATA\Programs\Gklets"
!define UNINSTALL "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gklets"
; the same two places as in src/Autostart.cs
!define RUN "Software\Microsoft\Windows\CurrentVersion\Run"
!define APPROVED "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

Name "Gklets"
OutFile "${OUT}"
RequestExecutionLevel user
ManifestDPIAware true
BrandingText "Gklets ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "Gklets"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey FileDescription "Gklets Setup"
VIAddVersionKey CompanyName "Martin Schenk"
VIAddVersionKey LegalCopyright "Copyright 2026 Martin Schenk, MIT License"

Var WasRunning
Var Autostart

!define MUI_ICON "src/Gklets.ico"
!define MUI_UNICON "src/Gklets.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "src/Setup.bmp" ; 164 x 314 at 200 %
!define MUI_WELCOMEPAGE_TITLE "Gklets ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Shell output on your desktop, behind the icons.$\r$\n$\r$\nGklets is installed for your user account only and needs no administrator rights. If an older version is running, it is closed and replaced. Your Gklets and settings stay as they are."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Gklets is installed"
!define MUI_FINISHPAGE_TEXT "You find Gklets in the Start menu. Its icon sits next to the clock; Windows may hide it behind the small arrow there.$\r$\n$\r$\nClick the icon to show all Gklets, right-click it for the menu."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Gklets.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start Gklets now"
; the second checkbox of the page, meant for a readme file, is used for "Start with Windows"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Start Gklets with Windows"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION Nothing
!define MUI_PAGE_CUSTOMFUNCTION_SHOW FinishShow
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE FinishLeave
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Closes a running Gklets, wherever it was started from, and waits until its files are free.
!macro QUIT_GKLETS un
Function ${un}QuitGklets
  StrCpy $WasRunning 0
  retry:
  System::Call 'kernel32::OpenEvent(i 2, i 0, t "Local\Gklets.Quit") i .r0' ; EVENT_MODIFY_STATE
  ${If} $0 <> 0
    StrCpy $WasRunning 1
    System::Call 'kernel32::SetEvent(i r0)'
    System::Call 'kernel32::CloseHandle(i r0)'
  ${EndIf}
  ${For} $1 1 100
    StrCpy $2 "free"
    System::Call 'kernel32::OpenMutex(i 0x100000, i 0, t "Local\Gklets.Instance") i .r0' ; SYNCHRONIZE
    ${If} $0 <> 0
      System::Call 'kernel32::CloseHandle(i r0)'
      StrCpy $2 "running"
    ${ElseIf} ${FileExists} "$INSTDIR\Gklets.exe"
      ClearErrors
      FileOpen $0 "$INSTDIR\Gklets.exe" a
      ${If} ${Errors}
        StrCpy $2 "running"
      ${Else}
        FileClose $0
      ${EndIf}
    ${EndIf}
    ${If} $2 == "free"
      Return
    ${EndIf}
    Sleep 100
  ${Next}
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Gklets is still running. Please quit it with a right-click on its icon next to the clock." /SD IDCANCEL IDRETRY retry
  SetErrorLevel 2
  Quit
FunctionEnd
!macroend
!insertmacro QUIT_GKLETS ""
!insertmacro QUIT_GKLETS "un."

Function .onInit
  StrCpy $INSTDIR "${FOLDER}" ; always this one: its content is replaced as a whole
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "Gklets needs Windows 10 or 11." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
!if ${ARCH} == "arm64"
  ${IfNot} ${IsNativeARM64}
    MessageBox MB_ICONSTOP "This is the version for ARM PCs. Please download the x64 version." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
!else
  ${If} ${IsNativeARM64}
    MessageBox MB_YESNO|MB_ICONQUESTION "This PC has an ARM processor, for which there is a faster version (arm64). Install the x64 version anyway?" /SD IDYES IDYES go
    Quit
    go:
  ${ElseIfNot} ${IsNativeAMD64}
    MessageBox MB_ICONSTOP "Gklets needs a 64-bit Windows." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
!endif
FunctionEnd

Function SetAutostart
  WriteRegStr HKCU "${RUN}" "Gklets" '"$INSTDIR\Gklets.exe"'
  DeleteRegValue HKCU "${APPROVED}" "Gklets" ; switched off in Task Manager before
FunctionEnd

Section
  ; before an update, keep "Start with Windows" as it is; suggest it for a new installation
  StrCpy $Autostart 1
  ${If} ${FileExists} "$INSTDIR\Gklets.exe"
    ReadRegStr $0 HKCU "${RUN}" "Gklets"
    ${If} $0 == ""
      StrCpy $Autostart 0
    ${EndIf}
    ; switched off in Task Manager: the first byte is odd
    System::Alloc 64
    Pop $2
    System::Call 'advapi32::RegGetValue(i 0x80000001, t "${APPROVED}", t "Gklets", i 8, i 0, i r2, *i 64) i .r1' ; HKCU, REG_BINARY
    ${If} $1 = 0
      System::Call '*$2(&i1 .r1)'
      IntOp $1 $1 & 1
      ${If} $1 = 1
        StrCpy $Autostart 0
      ${EndIf}
    ${EndIf}
    System::Free $2
  ${EndIf}

  Call QuitGklets
  RMDir /r "$INSTDIR"
  SetOutPath "$INSTDIR"
  File /r /x *.pdb "${SOURCE}/*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Gklets.lnk" "$INSTDIR\Gklets.exe"

  WriteRegStr HKCU "${UNINSTALL}" "DisplayName" "Gklets"
  WriteRegStr HKCU "${UNINSTALL}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL}" "Publisher" "Martin Schenk"
  WriteRegStr HKCU "${UNINSTALL}" "DisplayIcon" "$INSTDIR\Gklets.exe"
  WriteRegStr HKCU "${UNINSTALL}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL}" "URLInfoAbout" "https://github.com/monsterminister/gklets-windows"
  WriteRegStr HKCU "${UNINSTALL}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNINSTALL}" "EstimatedSize" $0

  ${If} ${Silent}
    ${GetParameters} $0
    ClearErrors
    ${GetOptions} $0 "/AUTOSTART" $1
    ${IfNot} ${Errors}
      Call SetAutostart
    ${EndIf}
    ${If} $WasRunning = 1
      Exec '"$INSTDIR\Gklets.exe"'
    ${EndIf}
  ${EndIf}
SectionEnd

Function Nothing
FunctionEnd

Function FinishShow
  ${If} $Autostart = 0
    SendMessage $mui.FinishPage.ShowReadme ${BM_SETCHECK} ${BST_UNCHECKED} 0
  ${EndIf}
FunctionEnd

Function FinishLeave
  SendMessage $mui.FinishPage.ShowReadme ${BM_GETCHECK} 0 0 $0
  ${If} $0 = ${BST_CHECKED}
    Call SetAutostart
  ${Else}
    DeleteRegValue HKCU "${RUN}" "Gklets"
  ${EndIf}
FunctionEnd

Function un.onInit
  StrCpy $INSTDIR "${FOLDER}" ; never the folder a copy of Uninstall.exe happens to be in
FunctionEnd

Section Uninstall
  Call un.QuitGklets
  RMDir /r "$INSTDIR"
  Delete "$SMPROGRAMS\Gklets.lnk"
  ReadRegStr $0 HKCU "${RUN}" "Gklets"
  ${If} $0 == '"$INSTDIR\Gklets.exe"' ; not if it belongs to a copy somewhere else
    DeleteRegValue HKCU "${RUN}" "Gklets"
    DeleteRegValue HKCU "${APPROVED}" "Gklets"
  ${EndIf}
  DeleteRegKey HKCU "Software\Gklets"
  DeleteRegKey HKCU "${UNINSTALL}"
  ${If} ${FileExists} "$APPDATA\Gklets\*.*"
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also delete your settings, scripts and pictures?$\r$\n$\r$\n$APPDATA\Gklets" /SD IDNO IDNO keep
    RMDir /r "$APPDATA\Gklets"
    keep:
  ${EndIf}
SectionEnd
