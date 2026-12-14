Unicode true
RequestExecutionLevel user
!include "${NANO_CONFIG}"
!include "MUI2.nsh"
!include "x64.nsh"
!include "FileFunc.nsh"
!include "nsDialogs.nsh"
!include "LogicLib.nsh"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\NanoInstaller"
!define MACHINE_DIR "$PROGRAMFILES64\Nano Installer"
!define MUI_ICON "${NANO_ICON}"
!define MUI_UNICON "${NANO_ICON}"
!define MUI_ABORTWARNING

Name "Nano Installer ${NANO_PRODUCT_VERSION}"
OutFile "${NANO_OUTPUT}"
InstallDir ""
SetCompressor /SOLID lzma
VIProductVersion "${NANO_FILE_VERSION}"
VIAddVersionKey /LANG=1033 "ProductName" "Nano Installer"
VIAddVersionKey /LANG=1033 "ProductVersion" "${NANO_PRODUCT_VERSION}"
VIAddVersionKey /LANG=1033 "FileVersion" "${NANO_FILE_VERSION}"
VIAddVersionKey /LANG=1033 "FileDescription" "Nano Installer Studio and CLI"
VIAddVersionKey /LANG=1033 "LegalCopyright" "Yohuke no Symphony"

Var Scope
Var UserFolder
Var DesktopFlag
Var PathFlag
Var MachineRadio
Var DesktopBox
Var PathBox

!insertmacro MUI_PAGE_WELCOME
Page custom ScopePage ScopeLeave
!define MUI_PAGE_CUSTOMFUNCTION_PRE DirectoryPre
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "Japanese"

!macro Text Id English Chinese Japanese
    LangString ${Id} ${LANG_ENGLISH} "${English}"
    LangString ${Id} ${LANG_SIMPCHINESE} "${Chinese}"
    LangString ${Id} ${LANG_JAPANESE} "${Japanese}"
!macroend

!insertmacro Text ScopeTitle "Installation options" "安装选项" "インストール設定"
!insertmacro Text ScopePrompt "Who can use Nano Installer?" "谁可以使用 Nano Installer？" "Nano Installer を利用するユーザー"
!insertmacro Text Current "Only me" "仅当前用户" "現在のユーザーのみ"
!insertmacro Text Machine "All users (requires administrator approval)" "所有用户（需要管理员权限）" "すべてのユーザー（管理者権限が必要）"
!insertmacro Text Desktop "Create a desktop shortcut" "创建桌面快捷方式" "デスクトップにショートカットを作成"
!insertmacro Text AddPath "Add the CLI to PATH" "将命令行工具添加到 PATH" "CLI を PATH に追加"
!insertmacro Text Invalid "Check the installation scope, location and permissions." "请检查安装范围、目录和权限。" "インストール先と権限を確認してください。"
!insertmacro Text Unsupported "64-bit Windows is required." "需要 64 位 Windows。" "64 ビット版 Windows が必要です。"
!insertmacro Text Failure "Close Studio and CLI. Check file ownership, free space and Windows PowerShell availability." "请先关闭工作台和 CLI，检查文件归属、磁盘空间及 Windows PowerShell 可用性。" "Studio と CLI を閉じ、ファイル、空き容量と Windows PowerShell を確認してください。"

!macro Fail Message
    MessageBox MB_OK|MB_ICONSTOP "$(${Message})" /SD IDOK
    SetErrorLevel 1
    Abort
!macroend

!macro Option Name Flag Value
    ClearErrors
    ${GetOptions} $R0 "/${Name}" $R1
    ${IfNot} ${Errors}
        StrCpy ${Flag} "${Value}"
    ${EndIf}
!macroend

Function .onInit
    ${IfNot} ${RunningX64}
        !insertmacro Fail Unsupported
    ${EndIf}
    SetRegView 64
    StrCpy $Scope CurrentUser
    StrCpy $DesktopFlag -1
    StrCpy $PathFlag -1
    StrCpy $UserFolder "$INSTDIR"
    ${If} $UserFolder == ""
        ReadRegStr $UserFolder HKCU "${KEY}" "InstallLocation"
        ${If} $UserFolder == ""
            StrCpy $UserFolder "$LOCALAPPDATA\Programs\Nano Installer"
        ${EndIf}
    ${EndIf}
    ${GetParameters} $R0
    !insertmacro Option AllUsers $Scope AllUsers
    !insertmacro Option DesktopShortcut $DesktopFlag 1
    !insertmacro Option NoDesktopShortcut $DesktopFlag 0
    !insertmacro Option AddToPath $PathFlag 1
    !insertmacro Option NoAddToPath $PathFlag 0
    ${If} $Scope == AllUsers
        ClearErrors
        ${GetOptions} $R0 "/CurrentUser" $R1
        ${IfNot} ${Errors}
            !insertmacro Fail Invalid
        ${EndIf}
        ${If} $INSTDIR != ""
        ${AndIf} $INSTDIR != "${MACHINE_DIR}"
            !insertmacro Fail Invalid
        ${EndIf}
        StrCpy $INSTDIR "${MACHINE_DIR}"
    ${Else}
        StrCpy $INSTDIR "$UserFolder"
    ${EndIf}
FunctionEnd

Function LoadOptions
    ${NSD_GetState} $MachineRadio $0
    ${If} $0 == ${BST_CHECKED}
        SetShellVarContext all
    ${Else}
        SetShellVarContext current
    ${EndIf}
    ReadRegDWORD $0 SHCTX "${KEY}" "DesktopShortcut"
    ReadRegDWORD $1 SHCTX "${KEY}" "AddToPath"
    ${If} $DesktopFlag != -1
        StrCpy $0 $DesktopFlag
    ${EndIf}
    ${If} $PathFlag != -1
        StrCpy $1 $PathFlag
    ${EndIf}
    ${NSD_SetState} $DesktopBox $0
    ${NSD_SetState} $PathBox $1
FunctionEnd

Function ScopeChanged
    Pop $0
    Call LoadOptions
FunctionEnd

Function ScopePage
    !insertmacro MUI_HEADER_TEXT "$(ScopeTitle)" "$(ScopePrompt)"
    nsDialogs::Create 1018
    Pop $0
    ${If} $0 == error
        !insertmacro Fail Invalid
    ${EndIf}
    ${NSD_CreateRadioButton} 0 6u 100% 14u "$(Current)"
    Pop $1
    ${NSD_CreateRadioButton} 0 26u 100% 14u "$(Machine)"
    Pop $MachineRadio
    ${If} $Scope == AllUsers
        ${NSD_Check} $MachineRadio
    ${Else}
        ${NSD_Check} $1
    ${EndIf}
    ${NSD_OnClick} $1 ScopeChanged
    ${NSD_OnClick} $MachineRadio ScopeChanged
    ${NSD_CreateCheckbox} 0 64u 100% 14u "$(Desktop)"
    Pop $DesktopBox
    ${NSD_CreateCheckbox} 0 84u 100% 14u "$(AddPath)"
    Pop $PathBox
    Call LoadOptions
    nsDialogs::Show
FunctionEnd

Function ScopeLeave
    ${NSD_GetState} $MachineRadio $0
    ${If} $0 == ${BST_CHECKED}
        StrCpy $Scope AllUsers
        StrCpy $INSTDIR "${MACHINE_DIR}"
    ${Else}
        StrCpy $Scope CurrentUser
        StrCpy $INSTDIR $UserFolder
    ${EndIf}
    ${NSD_GetState} $DesktopBox $DesktopFlag
    ${NSD_GetState} $PathBox $PathFlag
FunctionEnd

Function DirectoryPre
    ${If} $Scope == AllUsers
        Abort
    ${EndIf}
FunctionEnd

!macro RunHelper Mode
    SetOutPath "$PLUGINSDIR"
    File "/oname=NanoInstaller.Install.ps1" "${NANO_HELPER}"
    ClearErrors
    nsExec::ExecToLog '"$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$PLUGINSDIR\NanoInstaller.Install.ps1" -Mode ${Mode} -Scope $Scope -Root "$INSTDIR\." -Desktop $DesktopFlag -AddPath $PathFlag -ProductVersion "${NANO_PRODUCT_VERSION}" -FileVersion "${NANO_FILE_VERSION}" -EstimatedSize ${NANO_SIZE}'
    Pop $0
    ${If} $0 != 0
        !insertmacro Fail Failure
    ${EndIf}
    SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=3000
    SetErrorLevel 0
!macroend

!macro Elevate Program Options
    UserInfo::GetAccountType
    Pop $0
    ${If} $0 != "Admin"
        ClearErrors
        ExecShellWait "runas" "${Program}" "/S /AllUsers ${Options}" SW_SHOWNORMAL $0
        ${If} ${Errors}
        ${OrIf} $0 != 0
            !insertmacro Fail Invalid
        ${EndIf}
        SetErrorLevel 0
        Goto done
    ${EndIf}
!macroend

Section "Nano Installer"
    ${If} $Scope == AllUsers
        StrCpy $2 ""
        ${If} $DesktopFlag == 1
            StrCpy $2 "/DesktopShortcut"
        ${ElseIf} $DesktopFlag == 0
            StrCpy $2 "/NoDesktopShortcut"
        ${EndIf}
        ${If} $PathFlag == 1
            StrCpy $2 "$2 /AddToPath"
        ${ElseIf} $PathFlag == 0
            StrCpy $2 "$2 /NoAddToPath"
        ${EndIf}
        !insertmacro Elevate "$EXEPATH" "$2"
    ${EndIf}
    InitPluginsDir
    ClearErrors
    !include "${NANO_PAYLOAD}"
    WriteUninstaller "$PLUGINSDIR\payload\Uninstall.exe"
    ${If} ${Errors}
        !insertmacro Fail Failure
    ${EndIf}
    !insertmacro RunHelper Install
done:
SectionEnd

Function un.onInit
    SetRegView 64
    StrCpy $DesktopFlag 0
    StrCpy $PathFlag 0
    ReadRegStr $0 HKLM "${KEY}" "InstallLocation"
    ${If} $INSTDIR == "$0"
    ${AndIf} $INSTDIR == "${MACHINE_DIR}"
        StrCpy $Scope AllUsers
    ${Else}
        ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
        ${If} $INSTDIR != "$0"
            !insertmacro Fail Invalid
        ${EndIf}
        StrCpy $Scope CurrentUser
    ${EndIf}
FunctionEnd

Section "Uninstall"
    ${If} $Scope == AllUsers
        !insertmacro Elevate "$INSTDIR\Uninstall.exe" ""
    ${EndIf}
    InitPluginsDir
    !insertmacro RunHelper Uninstall
done:
SectionEnd
