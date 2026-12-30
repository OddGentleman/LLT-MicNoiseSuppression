; Inno Setup script: a per-user setup.exe that adds the Noise Suppression plugin to any
; Lenovo Legion Toolkit install. Build with Inno Setup 6:
;   ISCC.exe NoiseSuppression.iss /DSourceDir=<folder with NoiseSuppression.dll>
; make-noise-suppression.bat package runs this automatically when Inno Setup is installed.

#ifndef SourceDir
  #define SourceDir "..\bin\Publish"
#endif
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{6B0F8C2E-6C47-4F38-9E0B-5A1D2C7E4B19}
AppName=Noise Suppression plugin for Lenovo Legion Toolkit
AppVersion={#AppVersion}
AppPublisher=LenovoLegionToolkit Plugins (community)
DefaultDirName={localappdata}\LenovoLegionToolkit\Plugins\NoiseSuppression
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputBaseFilename=NoiseSuppression-Setup-{#AppVersion}
OutputDir=..\..\out
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Noise Suppression plugin for Lenovo Legion Toolkit
CloseApplications=no

[Files]
Source: "{#SourceDir}\NoiseSuppression.dll"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\LenovoLegionToolkit\Plugins\Configs\NoiseSuppression"

[Code]
function IsLltRunning(): Boolean;
var
  ResultCode: Integer;
begin
  { tasklist exits 0 either way; findstr sets the code. }
  Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq Lenovo Legion Toolkit.exe" | findstr /I "Lenovo Legion Toolkit.exe" >nul',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := ResultCode = 0;
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  while IsLltRunning() do
  begin
    if MsgBox('Lenovo Legion Toolkit is running. Close it (tray icon > Exit), then click Retry.', mbError, MB_RETRYCANCEL) = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := InitializeSetup();
end;
