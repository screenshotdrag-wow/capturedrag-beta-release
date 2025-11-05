; ScreenshotDrag 설치 프로그램 스크립트 (Inno Setup)
; 베타 테스트용 설치 프로그램

#define MyAppName "ScreenshotDrag"
#define MyAppVersion "beta 1.1"
#define MyAppPublisher "ScreenshotDrag Team"
#define MyAppURL "https://screenshotdrag.com"
#define MyAppExeName "CaptureDrag.exe"
#define MyAppId "{{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}"

[Setup]
; 기본 정보
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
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
OutputBaseFilename=ScreenshotDrag-Setup-Beta-1.1
SetupIconFile=appicon10.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 설치 프로그램
VersionInfoCopyright=Copyright (C) 2024 {#MyAppPublisher}

; 이전 버전 자동 제거
UninstallPreviousVersion=true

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
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "Publisher"; ValueData: "{#MyAppPublisher}"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: string; ValueName: "DisplayVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: dword; ValueName: "NoModify"; ValueData: "1"; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}"; ValueType: dword; ValueName: "NoRepair"; ValueData: "1"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
var
  InstallLogPath: string;
  OSVersionCheckPage: TOutputProgressPage;
  DiskSpaceCheckPage: TOutputProgressPage;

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
        
        // 설치 디렉토리가 완전히 제거되었는지 확인
        if not DirExists(ExpandConstant('{app}')) then
        begin
          WriteLog('이전 버전이 완전히 제거되었습니다.');
          Result := True;
        end
        else
        begin
          WriteLog('경고: 설치 디렉토리가 아직 남아있습니다.');
          Result := True; // 계속 진행
        end;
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
  LogFile: string;
  LogHandle: Integer;
begin
  // 설치 로그 파일 경로 설정
  InstallLogPath := ExpandConstant('{tmp}\ScreenshotDrag_Install_') + FormatDateTime('yyyy-mm-dd_HH-mm-ss', Now) + '.log';
  
  // 로그 파일 생성
  LogHandle := FileOpen(InstallLogPath, fmCreate);
  if LogHandle <> -1 then
  begin
    FileWrite(LogHandle, Format('[%s] 설치 프로그램 시작' + #13#10, [FormatDateTime('yyyy-mm-dd HH:mm:ss', Now)]));
    FileWrite(LogHandle, Format('프로그램: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
    FileWrite(LogHandle, Format('사용자: %s' + #13#10, [ExpandConstant('{username}')]));
    FileWrite(LogHandle, Format('설치 경로: %s' + #13#10, [ExpandConstant('{app}')]));
    FileClose(LogHandle);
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

// 로그 기록 헬퍼 함수
procedure WriteLog(const Msg: string);
var
  LogHandle: Integer;
begin
  if InstallLogPath <> '' then
  begin
    LogHandle := FileOpen(InstallLogPath, fmOpenWrite);
    if LogHandle <> -1 then
    begin
      FileSeek(LogHandle, 0, 2); // 파일 끝으로 이동
      FileWrite(LogHandle, Format('[%s] %s' + #13#10, [FormatDateTime('HH:mm:ss', Now), Msg]));
      FileClose(LogHandle);
    end;
  end;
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
  FreeSpace: Int64;
  RequiredSpace: Int64;
  InstallDrive: string;
begin
  Result := False;
  RequiredSpace := 100 * 1024 * 1024; // 100MB (여유를 두고)
  InstallDrive := ExtractFileDrive(ExpandConstant('{app}'));
  
  FreeSpace := SysUtils.DiskFree(GetDriveNumber(InstallDrive, True));
  
  WriteLog(Format('디스크 공간 확인 - 드라이브: %s, 사용 가능: %d MB, 필요: %d MB', 
    [InstallDrive, FreeSpace div (1024 * 1024), RequiredSpace div (1024 * 1024)]));
  
  if FreeSpace >= RequiredSpace then
  begin
    Result := True;
    WriteLog('디스크 공간 확인 성공');
  end
  else
  begin
    WriteLog('디스크 공간 부족 - 설치 중단');
    MsgBox(Format('설치를 위한 디스크 공간이 부족합니다.' + #13#10 +
                  '필요 공간: %d MB' + #13#10 +
                  '사용 가능: %d MB' + #13#10 +
                  '설치를 중단합니다.',
                  [RequiredSpace div (1024 * 1024), FreeSpace div (1024 * 1024)]),
           mbError, MB_OK);
  end;
end;

// 설치 전 검증
function InitializeWizard(): Boolean;
begin
  WriteLog('설치 마법사 초기화 시작');
  
  // OS 버전 확인
  if not CheckOSVersion() then
  begin
    Result := False;
    Exit;
  end;
  
  // 디스크 공간 확인
  if not CheckDiskSpace() then
  begin
    Result := False;
    Exit;
  end;
  
  WriteLog('모든 사전 검증 완료');
  Result := True;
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
  LogHandle: Integer;
begin
  UninstallLogPath := ExpandConstant('{tmp}\ScreenshotDrag_Uninstall_') + FormatDateTime('yyyy-mm-dd_HH-mm-ss', Now) + '.log';
  
  LogHandle := FileOpen(UninstallLogPath, fmCreate);
  if LogHandle <> -1 then
  begin
    FileWrite(LogHandle, Format('[%s] 제거 프로그램 시작' + #13#10, [FormatDateTime('yyyy-mm-dd HH:mm:ss', Now)]));
    FileWrite(LogHandle, Format('프로그램: %s v%s' + #13#10, [ExpandConstant('{#MyAppName}'), ExpandConstant('{#MyAppVersion}')]));
    FileWrite(LogHandle, Format('설치 경로: %s' + #13#10, [ExpandConstant('{app}')]));
    FileClose(LogHandle);
  end;
  
  Result := True;
end;

// 설치 날짜 가져오기
function GetInstallDate(Param: string): string;
begin
  Result := FormatDateTime('yyyy-mm-dd HH:mm:ss', Now);
end;

