; Package an extracted Windows desktop release. See docs/releasing.md.
Target amd64-unicode
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "WordFunc.nsh"

!define APPDIR "$LOCALAPPDATA\Programs\WattLedger"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\WattLedger"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define EXE "$INSTDIR\WattLedger.exe"

Name "WattLedger"
OutFile "${OUTPUT}"
RequestExecutionLevel user
InstallDir "${APPDIR}"
ManifestDPIAware true
SetCompressor zlib
CRCCheck force
AutoCloseWindow true
ShowInstDetails nevershow
ShowUninstDetails nevershow
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "WattLedger"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "WattLedger Setup (x64)"
VIAddVersionKey "LegalCopyright" "WattLedger contributors (MIT)"

!define MUI_ICON "WattLedger.ico"
!define MUI_UNICON "WattLedger.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_WELCOMEPAGE_TITLE "$(SetupTitle)"
!define MUI_WELCOMEPAGE_TEXT "$(SetupBody)"
!define MUI_PAGE_CUSTOMFUNCTION_PRE UpdateInPlace
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_UNCONFIRMPAGE_TEXT_TOP "$(RemoveBody)"
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"

LangString SetupTitle ${LANG_ENGLISH} "Install WattLedger ${VERSION}"
LangString SetupTitle ${LANG_SIMPCHINESE} "安装 WattLedger ${VERSION}"
LangString SetupBody ${LANG_ENGLISH} "Track your laptop's battery use and see how much power it uses during sleep.$\r$\n$\r$\nChoose Install to add WattLedger to your Start menu and open it. Only your Windows account is affected.$\r$\n$\r$\nUpdating? Quit WattLedger first. Your history and settings will stay in place."
LangString SetupBody ${LANG_SIMPCHINESE} "记录笔记本的日常用电，看看睡眠期间消耗了多少电量。$\r$\n$\r$\n点击“安装”后，WattLedger 会添加到开始菜单并自动打开。仅为当前用户安装。$\r$\n$\r$\n如果已安装旧版，请先从托盘退出 WattLedger。历史记录和设置都会保留。"
LangString RemoveBody ${LANG_ENGLISH} "Remove WattLedger and its Start menu shortcut? Your history and settings will stay on this computer."
LangString RemoveBody ${LANG_SIMPCHINESE} "卸载 WattLedger 并移除开始菜单快捷方式？历史记录和设置会保留在这台电脑上。"
LangString Busy ${LANG_ENGLISH} "Quit WattLedger from the system tray, then choose Retry."
LangString Busy ${LANG_SIMPCHINESE} "请从系统托盘退出 WattLedger，然后点击“重试”。"
LangString Failed ${LANG_ENGLISH} "Setup could not finish. Check free disk space and write access to $INSTDIR, then try again."
LangString Failed ${LANG_SIMPCHINESE} "安装未完成。请检查磁盘空间以及 $INSTDIR 的写入权限，然后重试。"

LangString AnotherSetup ${LANG_ENGLISH} "Another WattLedger installer is running. Wait for it to finish."
LangString AnotherSetup ${LANG_SIMPCHINESE} "已有 WattLedger 安装程序正在运行，请等待其完成。"
LangString NewerInstalled ${LANG_ENGLISH} "A newer version of WattLedger is already installed."
LangString NewerInstalled ${LANG_SIMPCHINESE} "已安装更新版本的 WattLedger，本次安装已取消。"

!macro LockSetup
  ; Keep the handle alive until the installer process exits, including during /UPDATE.
  System::Call 'kernel32::CreateMutexW(p 0, i 0, w "Local\WattLedger.Setup") p.r0 ?e'
  Pop $1
  ${If} $0 == 0
  ${OrIf} $1 == 183
    MessageBox MB_OK|MB_ICONEXCLAMATION "$(AnotherSetup)" /SD IDOK
    Abort
  ${EndIf}
!macroend

!macro CheckClosed
  check:
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\WattLedger.SingleInstance") p.r0'
    ${If} $0 != 0
      System::Call 'kernel32::CloseHandle(p r0)'
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(Busy)" /SD IDCANCEL IDRETRY check
      Abort
    ${EndIf}
!macroend

Function UpdateInPlace
  ; The desktop has already obtained confirmation. Give its recorder time to close.
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/UPDATE" $1
  IfErrors normal
  StrCpy $2 100
  waitForExit:
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\WattLedger.SingleInstance") p.r0'
    IntCmp $0 0 update
    System::Call 'kernel32::CloseHandle(p r0)'
    Sleep 100
    IntOp $2 $2 - 1
    IntCmp $2 0 update update waitForExit
  update:
    Abort
  normal:
FunctionEnd

Function .onInit
  !insertmacro LockSetup
  ; Use the same per-user path as Install.cmd, even with a /D override.
  StrCpy $INSTDIR "${APPDIR}"
FunctionEnd

Section "WattLedger"
  SetShellVarContext current
  SetRegView 64
  !insertmacro CheckClosed
  ; Also covers legacy Install.cmd installations without an uninstall registry key.
  ${If} ${FileExists} "${EXE}"
    ${GetFileVersion} "${EXE}" $0
    ${IfNot} ${Errors}
      ${VersionCompare} "$0" "${VERSION}.0" $1
      ${If} $1 == 1
        MessageBox MB_OK|MB_ICONEXCLAMATION "$(NewerInstalled)" /SD IDOK
        Abort
      ${EndIf}
    ${EndIf}
  ${EndIf}
  ClearErrors
  SetOutPath "$INSTDIR"
  ; Finish extraction before replacing the user's working copy.
  File /oname=WattLedger.exe.new "${PAYLOAD}\WattLedger.exe"
  System::Call 'kernel32::MoveFileExW(w "$INSTDIR\WattLedger.exe.new", w "${EXE}", i 1) i.r0'
  ${If} $0 == 0
    Delete "$INSTDIR\WattLedger.exe.new"
    Goto failed
  ${EndIf}
  File "${PAYLOAD}\LICENSE"
  File "${PAYLOAD}\THIRD_PARTY_NOTICES.md"
  File "WattLedger.ico"
  SetOutPath "$INSTDIR\Fonts"
  File "${PAYLOAD}\Fonts\Inter-OFL.txt"
  File "${PAYLOAD}\Fonts\NotoSansSC-OFL.txt"
  SetOutPath "$INSTDIR\Aniterial"
  File "${PAYLOAD}\Aniterial\LICENSE.txt"
  SetOutPath "$INSTDIR"
  ClearErrors
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\WattLedger.lnk" "${EXE}" "" "$INSTDIR\WattLedger.ico"
  WriteRegStr HKCU "${ARP}" "DisplayName" "WattLedger"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "Publisher" "Nara-F"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\WattLedger.ico"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  IfErrors failed
  IfSilent done
  Exec '"${EXE}"'
  Goto done
  failed:
    MessageBox MB_OK|MB_ICONSTOP "$(Failed)" /SD IDOK
    Abort
  done:
SectionEnd

Section "Uninstall"
  !insertmacro LockSetup
  SetShellVarContext current
  SetRegView 64
  ${If} $INSTDIR != "${APPDIR}"
    Abort
  ${EndIf}
  !insertmacro CheckClosed
  ClearErrors
  Delete "${EXE}"
  ${If} ${Errors}
    MessageBox MB_OK|MB_ICONSTOP "$(Busy)" /SD IDOK
    Abort
  ${EndIf}
  ; Leave startup registrations for portable copies alone.
  ReadRegStr $0 HKCU "${RUNKEY}" "WattLedger"
  StrCpy $1 '"${EXE}" --tray'
  StrLen $2 $1
  StrCpy $0 $0 $2
  ${If} $0 == $1
    DeleteRegValue HKCU "${RUNKEY}" "WattLedger"
  ${EndIf}
  DeleteRegKey HKCU "${ARP}"
  Delete "$SMPROGRAMS\WattLedger.lnk"
  Delete "$INSTDIR\Fonts\Inter-OFL.txt"
  Delete "$INSTDIR\Fonts\NotoSansSC-OFL.txt"
  RMDir "$INSTDIR\Fonts"
  Delete "$INSTDIR\Aniterial\LICENSE.txt"
  RMDir "$INSTDIR\Aniterial"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD_PARTY_NOTICES.md"
  Delete "$INSTDIR\WattLedger.ico"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
