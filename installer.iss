; ScreenshotDrag 설치 프로그램 스크립트 (Inno Setup)
; 베타 테스트용 설치 프로그램

#define MyAppName "ScreenshotDrag"
#define MyAppVersion "beta 1.3"
#define MyAppVersionNumber "1.3.0.0"
#define MyAppPublisher "ScreenshotDrag Team"
#define MyAppURL "https://screenshotdrag.com"
#define MyAppExeName "CaptureDrag.exe"
#define MyAppId "{{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}"

[Setup]
; 기본 정보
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
OutputBaseFilename=CaptureDrag_beta_1.3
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
VersionInfoDescription={#MyAppName} 설치 프로그램
VersionInfoCopyright=Copyright (C) 2024 ScreenshotDrag Team

; 이전 버전 자동 제거는 InitializeSetup() 함수에서 처리

; 설치 로그 파일 생성
SetupLogging=yes

; 최소 디스크 공간 (50MB)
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
; 메인 실행 파일 및 모든 의존성
Source: "bin\Release\net8.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Self-Contained 빌드이므로 모든 파일 포함

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userappdata}\Microsoft\Internet Explorer\Quick Launch\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: quicklaunchicon

[Registry]
; 앱 설정 레지스트리 (기본값 설정)
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallDate"; ValueData: "{code:GetInstallDate}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ScreenshotDrag\Settings"; ValueType: string; ValueName: "InstallVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletevalue

; 제거 프로그램 레지스트리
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

// 로그 기록 헬퍼 함수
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

// 이전 버전 감지 및 제거
function UninstallPreviousVersion(): Boolean;
var
  UninstallString: string;
  UninstallExe: string;
  ResultCode: Integer;
begin
  Result := False;
  
  // 레지스트리에서 이전 버전의 언인스톨 경로 확인
  if RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}', 'UninstallString', UninstallString) then
  begin
    WriteLog('이전 버전 감지됨: ' + UninstallString);
    
    // 언인스톨 프로그램 경로 추출 (따옴표 제거)
    UninstallExe := RemoveQuotes(UninstallString);
    
    if FileExists(UninstallExe) then
    begin
      WriteLog('이전 버전 제거 시작...');
      
      // 이전 버전 언인스톨 실행 (조용히 자동 제거)
      if Exec(UninstallExe, '/SILENT /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      begin
        WriteLog(Format('이전 버전 제거 완료 (종료 코드: %d)', [ResultCode]));
        
        // 잠시 대기 (파일이 완전히 해제될 때까지)
        Sleep(2000);
        
        // 설치 디렉토리 확인은 사용자가 설치 경로를 선택한 후에 수행
        WriteLog('이전 버전 제거 요청 완료');
        Result := True;
      end
      else
      begin
        WriteLog('이전 버전 제거 실패 - 계속 진행합니다.');
        Result := True; // 실패해도 계속 진행
      end;
    end
    else
    begin
      WriteLog('경고: 언인스톨 프로그램을 찾을 수 없습니다.');
      Result := True;
    end;
  end
  else
  begin
    WriteLog('이전 버전이 감지되지 않았습니다. 새 설치로 진행합니다.');
    Result := True;
  end;
end;

// 설치 시작 시 로그 파일 생성 및 이전 버전 제거
function InitializeSetup(): Boolean;
var
  LogFile: TFileStream;
  LogText: AnsiString;
begin
  // 설치 로그 파일 경로 설정
  InstallLogPath := ExpandConstant('{tmp}\ScreenshotDrag_Install_') + GetDateTimeString('yyyy-mm-dd_hh-nn-ss', '', '') + '.log';
  
  // 로그 파일 생성
  try
    LogFile := TFileStream.Create(InstallLogPath, fmCreate);
    try
      LogText := AnsiString(Format('[%s] 설치 프로그램 시작' + #13#10, [GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('프로그램: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('사용자: %s' + #13#10, [ExpandConstant('{username}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
    finally
      LogFile.Free;
    end;
  except
  end;
  
  // 이전 버전 제거
  if not UninstallPreviousVersion() then
  begin
    WriteLog('이전 버전 제거 실패 또는 취소됨');
    Result := False;
    Exit;
  end;
  
  Result := True;
end;

// OS 버전 확인
function CheckOSVersion(): Boolean;
var
  Version: TWindowsVersion;
  OSVersion: string;
begin
  Result := False;
  GetWindowsVersionEx(Version);
  
  if Version.Major = 10 then
  begin
    if Version.Build >= 17763 then // Windows 10 1809 이상
    begin
      OSVersion := Format('Windows 10 Build %d', [Version.Build]);
      WriteLog('OS 확인 성공: ' + OSVersion);
      Result := True;
    end
    else
    begin
      OSVersion := Format('Windows 10 Build %d (지원되지 않음 - 최소 1809 필요)', [Version.Build]);
      WriteLog('OS 확인 실패: ' + OSVersion);
      MsgBox('이 프로그램은 Windows 10 (버전 1809 이상) 또는 Windows 11에서만 실행됩니다.' + #13#10 +
             '현재 OS: ' + OSVersion + #13#10 +
             '설치를 중단합니다.', mbError, MB_OK);
    end;
  end
  else if Version.Major = 11 then
  begin
    OSVersion := Format('Windows 11 Build %d', [Version.Build]);
    WriteLog('OS 확인 성공: ' + OSVersion);
    Result := True;
  end
  else
  begin
    OSVersion := Format('Windows %d.%d (지원되지 않음)', [Version.Major, Version.Minor]);
    WriteLog('OS 확인 실패: ' + OSVersion);
    MsgBox('이 프로그램은 Windows 10 (버전 1809 이상) 또는 Windows 11에서만 실행됩니다.' + #13#10 +
           '현재 OS: ' + OSVersion + #13#10 +
           '설치를 중단합니다.', mbError, MB_OK);
  end;
end;

// 디스크 공간 확인
function CheckDiskSpace(): Boolean;
var
  AppPath: string;
begin
  // {app}이 초기화된 후에만 호출되므로 안전하게 사용 가능
  AppPath := ExpandConstant('{app}');
  WriteLog(Format('설치 경로 확인: %s', [AppPath]));
  Result := True; // 디스크 공간 확인은 Inno Setup이 자동으로 처리
end;

// 설치 전 검증
procedure InitializeWizard();
begin
  WriteLog('설치 마법사 초기화 시작');
  
  // OS 버전 확인은 InitializeSetup에서 이미 수행됨
  WriteLog('설치 마법사 초기화 완료');
end;

// 설치 경로가 선택된 후 디스크 공간 확인
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  
  // 설치 경로 선택 페이지에서 다음 버튼을 클릭한 경우 디스크 공간 확인
  if CurPageID = wpSelectDir then
  begin
    // 이제 {app}이 초기화되었으므로 로그에 기록
    WriteLog(Format('설치 경로 선택: %s', [ExpandConstant('{app}')]));
    
    if not CheckDiskSpace() then
    begin
      Result := False;
    end;
  end;
end;

// 설치 진행 중 및 완료
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    WriteLog('파일 설치 시작');
  end
  else if CurStep = ssPostInstall then
  begin
    WriteLog('설치 후 작업 시작');
  end
  else if CurStep = ssDone then
  begin
    WriteLog('설치 완료');
    WriteLog(Format('설치 경로: %s', [ExpandConstant('{app}')]));
    WriteLog(Format('로그 파일 위치: %s', [InstallLogPath]));
    
    // 설치 완료 메시지에 로그 파일 위치 포함
    MsgBox('설치가 완료되었습니다!' + #13#10 + #13#10 +
           '설치 로그: ' + InstallLogPath + #13#10 +
           '베타 테스트 중 문제가 발생하면 이 로그 파일을 함께 제공해주세요.',
           mbInformation, MB_OK);
  end;
end;

// 제거 시작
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
      LogText := AnsiString(Format('[%s] 제거 프로그램 시작' + #13#10, [GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('프로그램: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
      LogText := AnsiString(Format('설치 경로: %s' + #13#10, [ExpandConstant('{app}')]));
      LogFile.WriteBuffer(LogText[1], Length(LogText));
    finally
      LogFile.Free;
    end;
  except
  end;
  
  Result := True;
end;

// 설치 날짜 가져오기
function GetInstallDate(Param: string): string;
begin
  Result := GetDateTimeString('yyyy-mm-dd hh:nn:ss', '', '');
end;

