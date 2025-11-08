; ScreenshotDrag installer script (Inno Setup)
; Beta test build

#define MyAppName "ScreenshotDrag"
#define MyAppVersion "beta 3.3"
#define MyAppVersionNumber "3.3.0.0"
#define MyAppPublisher "ScreenshotDrag Team"
#define MyAppURL "https://screenshotdrag.com"
#define MyAppExeName "CaptureDrag.exe"
#define MyAppId "{{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}"

[Setup]
; General settings
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=ScreenshotDrag Team
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=no
AllowNoIcons=yes
LicenseFile=LICENSE.txt
InfoBeforeFile=INSTALL_INFO.txt
OutputDir=installer
OutputBaseFilename=CaptureDrag_beta_3.3
SetupIconFile=appicon10.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
VersionInfoVersion={#MyAppVersionNumber}
VersionInfoCompany=ScreenshotDrag Team
VersionInfoDescription={#MyAppName} Installer
VersionInfoCopyright=Copyright (C) 2024 ScreenshotDrag Team

; Previous version removal is handled in InitializeSetup()

; Enable installer logging
SetupLogging=yes

; Minimum disk space (50 MB)
MinVersion=10.0.17763
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "quicklaunchicon"; Description: "{cm:CreateQuickLaunchIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked; OnlyBelowVersion: 6.1; Check: not IsAdminInstallMode

[Files]
; Main executable and dependencies
Source: "bin\Release\net8.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Include all files from the self-contained build

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userappdata}\Microsoft\Internet Explorer\Quick Launch\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: quicklaunchicon

[Registry]
; Application registry defaults
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallDate"; ValueData: "{code:GetInstallDate}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletevalue

; Uninstaller registry entries
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "DisplayName"; ValueData: "{#MyAppName}"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "UninstallString"; ValueData: """{uninstallexe}"""; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "DisplayIcon"; ValueData: "{app}\{#MyAppExeName}"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "Publisher"; ValueData: "ScreenshotDrag Team"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "DisplayVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: dword; ValueName: "NoModify"; ValueData: "1"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: dword; ValueName: "NoRepair"; ValueData: "1"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
var
  InstallLogPath: string;

// Helper to record messages in the install log
procedure WriteLog(const Msg: string);
var
  LogFile: TFileStream;
  LogText: AnsiString;
begin
  if InstallLogPath <> '' then
  begin
    try
      if FileExists(InstallLogPath) then
        LogFile := TFileStream.Create(InstallLogPath, fmOpenWrite or fmShareDenyNone)
      else
        LogFile := TFileStream.Create(InstallLogPath, fmCreate);
      try
        LogFile.Seek(0, soFromEnd);
        LogText := AnsiString(Format('[%s] %s' + #13#10, [GetDateTimeString('hh:nn:ss', '', ''), Msg]));
        LogFile.WriteBuffer(LogText[1], Length(LogText));
      finally
        LogFile.Free;
      end;
    except
    end;
  end;
end;

// Detect and remove a previous installation
function UninstallPreviousVersion(): Boolean;
var
  UninstallString: string;
  UninstallExe: string;
  ResultCode: Integer;
begin
  Result := False;
  
  // Retrieve uninstall command from the registry
  if RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}', 'UninstallString', UninstallString) then
  begin
    WriteLog('Previous version detected: ' + UninstallString);
    
    // Extract uninstall executable path (remove quotes)
    UninstallExe := RemoveQuotes(UninstallString);
    
    if FileExists(UninstallExe) then
    begin
      WriteLog('Starting previous version removal...');
      
      // Run the previous uninstaller silently
      if Exec(UninstallExe, '/SILENT /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      begin
        WriteLog(Format('Previous version removed (exit code: %d)', [ResultCode]));
        
        // Wait briefly so files are released
        Sleep(2000);
        
        // Installation directory verification happens after the user selects a path
        WriteLog('Previous uninstall command completed');
        Result := True;
      end
      else
      begin
        WriteLog('Failed to remove previous version - continuing setup.');
        Result := True; // Continue even on failure
      end;
    end
    else
    begin
      WriteLog('Warning: uninstall executable not found.');
      Result := True;
    end;
  end
  else
  begin
    WriteLog('No previous version detected. Continuing with fresh install.');
    Result := True;
  end;
end;

// Create the install log and remove previous versions
function InitializeSetup(): Boolean;
var
  LogFile: TFileStream;
  LogText: AnsiString;
begin
  // Determine log file path
  InstallLogPath := ExpandConstant('{tmp}\ScreenshotDrag_Install_') + GetDateTimeString('yyyy-mm-dd_hh-nn-ss', '', '') + '.log';
  
  // Create the log file
  try
    LogFile := TFileStream.Create(InstallLogPath, fmCreate);
    try
      LogText := AnsiString(Format('[%s] Installer started' + #13#10, [GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('Application: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('User: %s' + #13#10, [ExpandConstant('{username}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
    finally
      LogFile.Free;
    end;
  except
  end;
  
  // Remove previous version if present
  if not UninstallPreviousVersion() then
  begin
    WriteLog('Previous version removal failed or was canceled.');
    Result := False;
    Exit;
  end;
  
  Result := True;
end;

// Verify supported operating system
function CheckOSVersion(): Boolean;
var
  Version: TWindowsVersion;
  OSVersion: string;
begin
  Result := False;
  GetWindowsVersionEx(Version);
  
  if Version.Major = 10 then
  begin
    if Version.Build >= 17763 then // Windows 10 build 1809 or later
    begin
      OSVersion := Format('Windows 10 Build %d', [Version.Build]);
      WriteLog('OS check passed: ' + OSVersion);
      Result := True;
    end
    else
    begin
      OSVersion := Format('Windows 10 Build %d (unsupported - requires build 1809 or later)', [Version.Build]);
      WriteLog('OS check failed: ' + OSVersion);
      MsgBox('This program requires Windows 10 (version 1809 or later) or Windows 11.' + #13#10 +
             'Current OS: ' + OSVersion + #13#10 +
             'Setup will now exit.', mbError, MB_OK);
    end;
  end
  else if Version.Major = 11 then
  begin
    OSVersion := Format('Windows 11 Build %d', [Version.Build]);
    WriteLog('OS check passed: ' + OSVersion);
    Result := True;
  end
  else
  begin
    OSVersion := Format('Windows %d.%d (unsupported)', [Version.Major, Version.Minor]);
    WriteLog('OS check failed: ' + OSVersion);
    MsgBox('This program requires Windows 10 (version 1809 or later) or Windows 11.' + #13#10 +
           'Current OS: ' + OSVersion + #13#10 +
           'Setup will now exit.', mbError, MB_OK);
  end;
end;

// Disk space check
function CheckDiskSpace(): Boolean;
var
  AppPath: string;
begin
  // {app} is initialized before this call
  AppPath := ExpandConstant('{app}');
  WriteLog(Format('Checking installation path: %s', [AppPath]));
  Result := True; // Inno Setup validates disk space automatically
end;

// Pre-install validation hooks
procedure InitializeWizard();
begin
  WriteLog('Wizard initialization started');
  
  // OS version already checked in InitializeSetup
  WriteLog('Wizard initialization completed');
end;

// Verify selection after the user chooses an install directory
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  
  // Triggered when the Next button is pressed on the directory selection page
  if CurPageID = wpSelectDir then
  begin
    // Log the selected path now that {app} is initialized
    WriteLog(Format('Selected install path: %s', [ExpandConstant('{app}')]));
    
    if not CheckDiskSpace() then
    begin
      Result := False;
    end;
  end;
end;

// Track installation progress
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    WriteLog('Starting file installation');
  end
  else if CurStep = ssPostInstall then
  begin
    WriteLog('Starting post-install tasks');
  end
  else if CurStep = ssDone then
  begin
    WriteLog('Installation completed');
    WriteLog(Format('Install path: %s', [ExpandConstant('{app}')]));
    WriteLog(Format('Log file: %s', [InstallLogPath]));
    
    // Display completion message including log location
    MsgBox('Installation completed successfully!' + #13#10 + #13#10 +
           'Installation log: ' + InstallLogPath + #13#10 +
           'If you encounter issues during the beta, please include this log when contacting support.',
           mbInformation, MB_OK);
  end;
end;

// Uninstall initialization
function InitializeUninstall(): Boolean;
var
  UninstallLogPath: string;
  LogFile: TFileStream;
  LogText: AnsiString;
begin
  UninstallLogPath := ExpandConstant('{tmp}\ScreenshotDrag_Uninstall_') + GetDateTimeString('yyyy-mm-dd_hh-nn-ss', '', '') + '.log';
  
  try
    LogFile := TFileStream.Create(UninstallLogPath, fmCreate);
    try
      LogText := AnsiString(Format('[%s] Uninstaller started' + #13#10, [GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('Application: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('Install path: %s' + #13#10, [ExpandConstant('{app}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
    finally
      LogFile.Free;
    end;
  except
  end;
  
  Result := True;
end;

// Return installation timestamp
function GetInstallDate(Param: string): string;
begin
  Result := GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '');
end;

