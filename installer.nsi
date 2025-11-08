; CaptureDrag Installer Script (NSIS)
; Beta Test Version

;--------------------------------
; Basic Settings

!define APP_NAME "CaptureDrag"
!define APP_VERSION "beta 3.3"
!define APP_VERSION_NUMBER "3.3.0.0"
!define APP_PUBLISHER "CaptureDrag Team"
!define APP_URL "https://screenshotdrag.com"
!define APP_EXE_NAME "CaptureDrag.exe"
!define APP_ID "{{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}}"

; Installer Information
Name "${APP_NAME}"
OutFile "installer\CaptureDrag_beta_3.3_installer.exe"
InstallDir "$PROGRAMFILES\${APP_NAME}"
RequestExecutionLevel admin

; Compression Settings
SetCompressor /SOLID lzma

; Icon
!define MUI_ICON "appicon10.ico"
!define MUI_UNICON "appicon10.ico"

;--------------------------------
; Interface Settings

!include "MUI2.nsh"

; Installer Pages
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "LICENSE.txt"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE_NAME}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME}"
!insertmacro MUI_PAGE_FINISH

; Uninstaller Pages
!insertmacro MUI_UNPAGE_WELCOME
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

; Languages
!insertmacro MUI_LANGUAGE "Korean"
!insertmacro MUI_LANGUAGE "English"

;--------------------------------
; Install Section

Function .onInit
    ; Close application if running
    ExecWait 'taskkill /F /IM ${APP_EXE_NAME} /T' $0
FunctionEnd

Function GetDesktopPath
    Push $0
    ; Try reading from registry first
    ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders" "Desktop"
    StrCmp $0 "" 0 +2
    ; If registry fails, use environment variable
    ReadEnvStr $0 "USERPROFILE"
    StrCmp $0 "" 0 +2
    StrCpy $0 "$PROFILE"
    StrCpy $0 "$0\Desktop"
    Exch $0
FunctionEnd

Section "Main Program" SecMain
    SectionIn RO
    
    ; CRITICAL: Use 'all users' context for desktop shortcuts
    ; This ensures desktop shortcut is created even when running as administrator
    SetShellVarContext all
    
    ; Remove previous installation if exists
    IfFileExists "$INSTDIR\${APP_EXE_NAME}" 0 +3
        RMDir /r "$INSTDIR"
        Sleep 1000
    
    SetOutPath "$INSTDIR"
    
    ; Copy all files
    File /r "bin\Release\net8.0-windows\win-x64\publish\*"
    
    ; Verify main executable exists
    IfFileExists "$INSTDIR\${APP_EXE_NAME}" +2
        MessageBox MB_OK "Error: Main executable not found!"
    
    ; Start Menu shortcuts (create in a folder)
    CreateDirectory "$SMPROGRAMS\${APP_NAME}"
    CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE_NAME}" "" "$INSTDIR\${APP_EXE_NAME}" 0
    CreateShortcut "$SMPROGRAMS\${APP_NAME}\Uninstall.lnk" "$INSTDIR\Uninstall.exe" "" "$INSTDIR\Uninstall.exe" 0
    
    ; Desktop shortcut (always create)
    ; Using DESKTOP variable with SetShellVarContext all (creates in current user's desktop)
    DetailPrint "Creating desktop shortcut at: $DESKTOP"
    CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE_NAME}" "" "$INSTDIR\${APP_EXE_NAME}" 0 SW_SHOWNORMAL "" "Launch ${APP_NAME}"
    
    ; Registry settings
    WriteRegStr HKCU "Software\CaptureDrag\Settings" "InstallPath" "$INSTDIR"
    WriteRegStr HKCU "Software\CaptureDrag\Settings" "InstallDate" ""
    WriteRegStr HKCU "Software\CaptureDrag\Settings" "InstallVersion" "${APP_VERSION}"
    
    ; Uninstaller registry
    WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "DisplayName" "${APP_NAME}"
    WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "UninstallString" "$INSTDIR\Uninstall.exe"
    WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "DisplayIcon" "$INSTDIR\${APP_EXE_NAME}"
    WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "Publisher" "${APP_PUBLISHER}"
    WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "DisplayVersion" "${APP_VERSION}"
    WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "NoModify" 1
    WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "NoRepair" 1
    
    ; Create uninstaller
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    
    ; Refresh Start Menu and Desktop
    System::Call 'shell32::SHChangeNotify(i 0x8000000, i 0, i 0, i 0)'
    System::Call 'shell32::SHChangeNotify(i 0x8000000, i 0, i 0, i 0)'
SectionEnd

Section "Desktop Shortcut" SecDesktop
    SectionIn RO
    ; This section is now read-only (always installed) - shortcut is created in Main Program section
SectionEnd

;--------------------------------
; Uninstall Section

Function un.GetDesktopPath
    Push $0
    ; Try reading from registry first
    ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders" "Desktop"
    StrCmp $0 "" 0 +2
    ; If registry fails, use environment variable
    ReadEnvStr $0 "USERPROFILE"
    StrCmp $0 "" 0 +2
    StrCpy $0 "$PROFILE"
    StrCpy $0 "$0\Desktop"
    Exch $0
FunctionEnd

Section "Uninstall"
    ; Delete program files
    RMDir /r "$INSTDIR"
    
    ; Delete Start Menu shortcuts and folder
    Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
    Delete "$SMPROGRAMS\${APP_NAME}\Uninstall.lnk"
    RMDir "$SMPROGRAMS\${APP_NAME}"
    
    ; Delete Desktop shortcuts
    Call un.GetDesktopPath
    Pop $0
    Delete "$0\${APP_NAME}.lnk"
    Delete "$DESKTOP\${APP_NAME}.lnk"
    Delete "$PROFILE\Desktop\${APP_NAME}.lnk"
    
    ; Delete registry keys
    DeleteRegKey HKCU "Software\CaptureDrag"
    DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}"
SectionEnd

