; Deniz Station setup (a second till): the Cashier (Gym.Cafeteria.exe) and/or the Admin app, beside the server PC,
; shortcuts, and %ProgramData%\Deniz\station.json with the server address. Built in CI by installer/build-installers.ps1.
; Silent: Deniz-Station-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /COMPONENTS="cafeteria"
;         /SERVERURL=http://SERVER-PC:5090 [/LOG=file]
; Exit code 1 = invalid /SERVERURL, 7 = no app chosen, 21 = station.json could not be written,
; 22 = the Visual C++ runtime for the camera could not be installed (the apps are installed),
; 23 = the updater service could not be registered (the apps are installed, but this PC would not update by itself).
; With the Admin app it installs the bundled Visual C++ v14 x64 runtime (vc_redist.x64.exe /install /quiet /norestart)
; when it is missing or older, for OpenCV (the camera). The setup log says what it did ("VC++ runtime x64: ...").
; Uninstall: the dialog (common.iss) offers "Also delete all shop data", unchecked. Silent: unins00N.exe /VERYSILENT
;   [/WIPEDATA]: without /WIPEDATA the station data is kept; with it station-wipe.ps1 deletes local\ and the station's log
;   (station.json is kept).

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef FileVersion
  #define FileVersion "0.0.0.0"
#endif
#ifndef PayloadDir
  #error Define PayloadDir: the folder with Gym.Cafeteria.exe and Gym.Admin.exe
#endif
#ifndef BrandDir
  #error Define BrandDir: the folder with the wizard images and deniz.ico
#endif
#ifndef SetupCompression
  #define SetupCompression "lzma2/max"
#endif
#ifndef VCRedistVersion
  #error Define VCRedistVersion: the file version of PayloadDir\vc_redist.x64.exe, e.g. 14.44.35211.0
#endif

[Setup]
AppId={{12C4C131-731A-44D3-83CB-9901A61E5025}
AppName=Deniz Station
AppVersion={#AppVersion}
AppVerName=Deniz Station {#AppVersion}
AppPublisher=Deniz
AppCopyright=Copyright (C) Deniz
VersionInfoVersion={#FileVersion}
VersionInfoProductName=Deniz Bakery
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription=Deniz Station Setup
DefaultDirName={autopf}\Deniz
DisableDirPage=yes
DefaultGroupName=Deniz
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=Deniz-Station-Setup-{#AppVersion}
Compression={#SetupCompression}
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern dark
WizardImageFile={#BrandDir}\wizard-202x386.png,{#BrandDir}\wizard-269x515.png,{#BrandDir}\wizard-336x643.png,{#BrandDir}\wizard-430x824.png
WizardSmallImageFile={#BrandDir}\small-58.png,{#BrandDir}\small-77.png,{#BrandDir}\small-97.png,{#BrandDir}\small-124.png,{#BrandDir}\small-159.png
SetupIconFile={#BrandDir}\deniz.ico
UninstallDisplayIcon={app}\Setup\deniz.ico
UninstallDisplayName=Deniz Station
SetupLogging=yes
ShowLanguageDialog=yes
; Never let Restart Manager close programs: it closes every program that has one of our files open, also one that only
; reads it (an antivirus, a backup or management agent; in CI the runner's own agent). close-apps.ps1 closes our own
; apps before the files are replaced (PrepareToInstall) or removed (the uninstall) and waits for such readers.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"

[CustomMessages]
; The uninstall dialog and its last message (common.iss; they replace Inno Setup's own question and message).
; %1 = the data folder (C:\ProgramData\Deniz), %2 = an error code or reason.
en.UninstallTitle=Uninstall Deniz Station
ar.UninstallTitle=إزالة محطة دينيز
en.UninstallIntro=Remove Deniz Station from this PC?%n%nThe apps and their shortcuts are removed. The station's data stays on this PC for the next install: its copy of the shop data, with any changes not sent to the server yet (%1\local), and the station settings (%1\station.json).
ar.UninstallIntro=هل تريد إزالة محطة دينيز من هذا الجهاز؟%n%nستُزال التطبيقات واختصاراتها. بيانات المحطة تبقى على هذا الجهاز للتثبيت القادم: نسختها من بيانات المحل مع أي تغييرات لم تُرسل إلى الخادم بعد (%1\local)، وإعدادات المحطة (%1\station.json).
en.WipeOption=Also delete all shop data
ar.WipeOption=حذف كل بيانات المحل أيضًا
en.WipeNote=This PC's copy of the shop data, its offline logins, the changes not sent to the server yet, and its logs. The station settings (server address, camera, printer, language, theme) are kept.
ar.WipeNote=نسخة هذا الجهاز من بيانات المحل، وحسابات الدخول دون اتصال، والتغييرات التي لم تُرسل إلى الخادم بعد، وسجلاته. إعدادات المحطة (عنوان الخادم والكاميرا والطابعة واللغة والمظهر) تبقى.
en.WipeWarning=Delete the shop data on this PC?%n%nThis deletes, on this PC only:%n• its encrypted copy of the shop data and its key%n• the offline logins%n• the changes not sent to the server yet: work done offline that is still waiting is lost%n• the station logs%n%nKept: the station settings (server address, camera, printer, language, theme). The server's data is not touched: after a new Station setup, this PC loads everything from the server again.%n%nThis cannot be undone. Delete the shop data on this PC and uninstall?
ar.WipeWarning=هل تريد حذف بيانات المحل على هذا الجهاز؟%n%nسيُحذف، على هذا الجهاز فقط:%n• نسخته المشفّرة من بيانات المحل ومفتاحها%n• حسابات الدخول دون اتصال%n• التغييرات التي لم تُرسل إلى الخادم بعد: العمل الذي تم دون اتصال وما زال ينتظر سيضيع%n• سجلات المحطة%n%nيبقى: إعدادات المحطة (عنوان الخادم والكاميرا والطابعة واللغة والمظهر). بيانات الخادم لا تُمس: بعد إعداد محطة جديد يحمّل هذا الجهاز كل شيء من الخادم مرة أخرى.%n%nلا يمكن التراجع عن هذا. هل تريد حذف بيانات المحل على هذا الجهاز والإزالة؟
en.UninstallButton=Uninstall
ar.UninstallButton=إزالة
en.UninstallCancel=Cancel
ar.UninstallCancel=إلغاء
en.UninstallKept=Deniz Station was removed. The station's data and settings were kept in %1.
ar.UninstallKept=تمت إزالة محطة دينيز. بيانات المحطة وإعداداتها بقيت محفوظة في %1.
en.UninstallWiped=Deniz Station was removed and the shop data on this PC was deleted. The station settings were kept in %1\station.json.
ar.UninstallWiped=تمت إزالة محطة دينيز وحُذفت بيانات المحل على هذا الجهاز. إعدادات المحطة بقيت في %1\station.json.
en.UninstallWipeFailed=Deniz Station was removed, but not all of the shop data on this PC could be deleted (error %2).%n%nDelete the folder %1\local by hand.
ar.UninstallWipeFailed=تمت إزالة محطة دينيز، لكن تعذر حذف كل بيانات المحل على هذا الجهاز (الخطأ %2).%n%nاحذف المجلد %1\local يدويًا.
en.UninstallRestartFailed=The uninstall could not be started: %2%n%nNothing was removed.
ar.UninstallRestartFailed=تعذر بدء الإزالة: %2%n%nلم يُحذف أي شيء.
en.TypeCustom=Choose the apps for this PC
ar.TypeCustom=اختر التطبيقات لهذا الجهاز
en.CompCafeteria=Cashier (sales and stock)
ar.CompCafeteria=الكاشير (المبيعات والمخزون)
en.CompAdmin=Admin app
ar.CompAdmin=تطبيق الإدارة
en.NoComponent=Choose at least one app: Cashier or Admin.
ar.NoComponent=اختر تطبيقًا واحدًا على الأقل: الكاشير أو الإدارة.
en.ServerTitle=Server address
ar.ServerTitle=عنوان الخادم
en.ServerDescription=Where is the Deniz Server?
ar.ServerDescription=أين يوجد خادم دينيز؟
en.ServerIntro=Enter the address shown at the end of the Server setup on the admin PC: http:// + the admin PC's name or IP address + :5090.
ar.ServerIntro=أدخل العنوان الظاهر في نهاية إعداد الخادم على جهاز الإدارة: http:// ثم اسم جهاز الإدارة أو عنوان IP الخاص به ثم :5090.
en.ServerLabel=Server address (for example http://SERVER-PC:5090):
ar.ServerLabel=عنوان الخادم (مثل http://SERVER-PC:5090):
en.InvalidServerUrl=The server address "%1" is not valid.%n%nUse the form http://SERVER-PC:5090: http or https, the PC name or IP address, an optional port, no path.
ar.InvalidServerUrl=عنوان الخادم "%1" غير صالح.%n%nاستخدم الشكل http://SERVER-PC:5090: http أو https، ثم اسم الجهاز أو عنوان IP، ثم منفذ اختياري، بدون مسار.
en.ServerUnreachable=The server %1 does not answer right now.%n%nInstall anyway? The apps connect as soon as the server runs and this PC can reach it.
ar.ServerUnreachable=الخادم %1 لا يستجيب الآن.%n%nهل تريد التثبيت على أي حال؟ تتصل التطبيقات عندما يعمل الخادم ويستطيع هذا الجهاز الوصول إليه.
en.UpdaterFailed=The updater service could not be registered, so this PC will not update by itself. The apps work. Run this setup again.
ar.UpdaterFailed=تعذر تسجيل خدمة التحديث، لذلك لن يُحدَّث هذا الجهاز تلقائيًا. التطبيقات تعمل. شغّل هذا الإعداد مرة أخرى.
en.ConfigFailed=The station settings %1 could not be written (error %2).
ar.ConfigFailed=تعذرت كتابة إعدادات المحطة %1 (الخطأ %2).
en.StatusVCRuntime=Installing the Microsoft Visual C++ runtime for the camera...
ar.StatusVCRuntime=جارٍ تثبيت مكتبة Microsoft Visual C++ اللازمة للكاميرا...
en.VCRuntimeFailed=The Microsoft Visual C++ runtime could not be installed (error %1). The apps are installed, but the camera of the Admin app may show "Camera not available" until it is installed.%n%nRun this setup again, or install vc_redist.x64.exe from Microsoft. Details: %2
ar.VCRuntimeFailed=تعذر تثبيت مكتبة Microsoft Visual C++ (الخطأ %1). تم تثبيت التطبيقات، لكن كاميرا تطبيق الإدارة قد تُظهر "الكاميرا غير متاحة" حتى يتم تثبيتها.%n%nشغّل هذا الإعداد مرة أخرى، أو ثبّت vc_redist.x64.exe من Microsoft. التفاصيل: %2
en.LaunchCafeteria=Open the Cashier
ar.LaunchCafeteria=فتح الكاشير
en.LaunchAdmin=Open the Admin app
ar.LaunchAdmin=فتح تطبيق الإدارة

[Types]
Name: "custom"; Description: "{cm:TypeCustom}"; Flags: iscustom

[Components]
Name: "cafeteria"; Description: "{cm:CompCafeteria}"
Name: "admin"; Description: "{cm:CompAdmin}"

[Dirs]
; station.json and local\ live here; never removed by the uninstaller ("Also delete all shop data" or /WIPEDATA deletes
; local\ and the station's log with station-wipe.ps1; station.json is always kept).
Name: "{commonappdata}\Deniz"; Flags: uninsneveruninstall

[Files]
Source: "{#PayloadDir}\Gym.Admin.exe"; DestDir: "{app}\Admin"; Components: admin; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "{#PayloadDir}\Gym.Cafeteria.exe"; DestDir: "{app}\Cafeteria"; Components: cafeteria; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "scripts\station-config.ps1"; DestDir: "{app}\Setup"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "scripts\station-wipe.ps1"; DestDir: "{app}\Setup"; Flags: ignoreversion
Source: "scripts\close-apps.ps1"; DestDir: "{app}\Setup"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "{#BrandDir}\deniz.ico"; DestDir: "{app}\Setup"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "scripts\updater-service.ps1"; DestDir: "{app}\Setup"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "{#PayloadDir}\product.json"; DestDir: "{app}\Setup"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
Source: "{#PayloadDir}\Gym.Updater.exe"; DestDir: "{app}\Updater"; Flags: ignoreversion sharedfile uninsnosharedfileprompt
; This setup itself: a later update that does not work goes back to it (docs/PLAN.md "One-press update").
Source: "{srcexe}"; DestDir: "{app}\Updates\station\installed"; DestName: "setup.exe"; Flags: external ignoreversion; Check: IsNotTheKeptSetup
; Microsoft Visual C++ v14 x64 runtime installer (signature checked in CI): only unpacked when it must run.
Source: "{#PayloadDir}\vc_redist.x64.exe"; DestDir: "{tmp}"; Flags: dontcopy

[UninstallDelete]
; The updater's downloads, logs and kept setup.
Type: filesandordirs; Name: "{app}\Updates\station"
Type: files; Name: "{app}\Updates\lock"
Type: dirifempty; Name: "{app}\Updates"

[Icons]
Name: "{group}\دينيز - الكاشير"; Filename: "{app}\Cafeteria\Gym.Cafeteria.exe"; IconFilename: "{app}\Setup\deniz.ico"; Components: cafeteria
Name: "{autodesktop}\دينيز - الكاشير"; Filename: "{app}\Cafeteria\Gym.Cafeteria.exe"; IconFilename: "{app}\Setup\deniz.ico"; Components: cafeteria
Name: "{group}\دينيز - الإدارة"; Filename: "{app}\Admin\Gym.Admin.exe"; IconFilename: "{app}\Setup\deniz.ico"; Components: admin
Name: "{autodesktop}\دينيز - الإدارة"; Filename: "{app}\Admin\Gym.Admin.exe"; IconFilename: "{app}\Setup\deniz.ico"; Components: admin

[Run]
Filename: "{app}\Cafeteria\Gym.Cafeteria.exe"; Description: "{cm:LaunchCafeteria}"; Components: cafeteria; Flags: postinstall nowait skipifsilent runasoriginaluser
Filename: "{app}\Admin\Gym.Admin.exe"; Description: "{cm:LaunchAdmin}"; Components: admin; Flags: postinstall nowait skipifsilent runasoriginaluser unchecked

[Code]
#include "common.iss"

const
  DefaultServerUrl = 'http://SERVER-PC:5090';
  VCRuntimeKey = 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64';
  VCRedistVersion = '{#VCRedistVersion}';

var
  ServerPage: TInputQueryWizardPage;
  ConfigureRan: Boolean;
  ConfigOk: Boolean;
  UpdaterStopped: Boolean;
  UpdaterFailed: Boolean;
  VCRuntimeFailed: Boolean;
  VCRuntimeRestart: Boolean;

function StationConfigPath: String;
begin
  Result := ExpandConstant('{commonappdata}\Deniz\station.json');
end;

{ Trimmed, without trailing slashes. }
function NormalizeServerUrl(const Value: String): String;
begin
  Result := Trim(Value);
  while Length(Result) > 0 do
  begin
    if Result[Length(Result)] <> '/' then
      break;
    Result := Copy(Result, 1, Length(Result) - 1);
  end;
end;

function IsHostChar(C: Char): Boolean;
begin
  Result := ((C >= 'a') and (C <= 'z')) or ((C >= 'A') and (C <= 'Z')) or ((C >= '0') and (C <= '9')) or
    (C = '-') or (C = '.');
end;

{ http(s)://host[:port] with a PC name, a DNS name or an IPv4 address; no path, query or user info. }
function IsValidServerUrl(const Value: String): Boolean;
var
  Url, Rest, Host, Port: String;
  P, I, PortNumber: Integer;
begin
  Result := False;
  Url := NormalizeServerUrl(Value);
  if Pos('http://', Lowercase(Url)) = 1 then
    Rest := Copy(Url, 8, Length(Url))
  else if Pos('https://', Lowercase(Url)) = 1 then
    Rest := Copy(Url, 9, Length(Url))
  else
    exit;

  P := Pos(':', Rest);
  if P > 0 then
  begin
    Host := Copy(Rest, 1, P - 1);
    Port := Copy(Rest, P + 1, Length(Rest));
    if (Length(Port) < 1) or (Length(Port) > 5) then
      exit;
    for I := 1 to Length(Port) do
      if (Port[I] < '0') or (Port[I] > '9') then
        exit;
    PortNumber := StrToIntDef(Port, 0);
    if (PortNumber < 1) or (PortNumber > 65535) then
      exit;
  end
  else
    Host := Rest;

  if Length(Host) = 0 then
    exit;
  if (Host[1] = '.') or (Host[1] = '-') then
    exit;
  if (Host[Length(Host)] = '.') or (Host[Length(Host)] = '-') then
    exit;
  for I := 1 to Length(Host) do
    if not IsHostChar(Host[I]) then
      exit;
  Result := True;
end;

{ The "serverUrl" of an existing station.json, or ''. }
function ExistingServerUrl: String;
var
  Raw: AnsiString;
  Text: String;
  P: Integer;
begin
  Result := '';
  if not LoadStringFromFile(StationConfigPath, Raw) then
    exit;
  Text := String(Raw);
  P := Pos('"serverurl"', Lowercase(Text));
  if P = 0 then
    exit;
  Text := Copy(Text, P + 11, Length(Text));
  P := Pos('"', Text);
  if P = 0 then
    exit;
  Text := Copy(Text, P + 1, Length(Text));
  P := Pos('"', Text);
  if P > 0 then
    Result := Copy(Text, 1, P - 1);
end;

function InitialServerUrl: String;
begin
  Result := NormalizeServerUrl(ExpandConstant('{param:SERVERURL|}'));
  if Result = '' then
    Result := ExistingServerUrl;
  if Result = '' then
    Result := DefaultServerUrl;
end;

function InitializeSetup: Boolean;
var
  Url: String;
begin
  Result := True;
  Url := NormalizeServerUrl(ExpandConstant('{param:SERVERURL|}'));
  if (Url <> '') and not IsValidServerUrl(Url) then
  begin
    Log('Invalid /SERVERURL: ' + Url);
    SuppressibleMsgBox(FmtMessage(CustomMessage('InvalidServerUrl'), [Url]), mbError, MB_OK, IDOK);
    Result := False;
  end;
end;

procedure InitializeWizard;
begin
  ServerPage := CreateInputQueryPage(wpSelectComponents, CustomMessage('ServerTitle'), CustomMessage('ServerDescription'),
    CustomMessage('ServerIntro'));
  ServerPage.Add(CustomMessage('ServerLabel'), False);
  ServerPage.Values[0] := InitialServerUrl;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Url, Response: String;
  Status: Integer;
begin
  Result := True;
  if WizardSilent then
    exit;   { silent installs are checked in InitializeSetup and PrepareToInstall }

  if CurPageID = wpSelectComponents then
  begin
    if WizardSelectedComponents(False) = '' then
    begin
      MsgBox(CustomMessage('NoComponent'), mbError, MB_OK);
      Result := False;
    end;
  end
  else if CurPageID = ServerPage.ID then
  begin
    Url := NormalizeServerUrl(ServerPage.Values[0]);
    if not IsValidServerUrl(Url) then
    begin
      MsgBox(FmtMessage(CustomMessage('InvalidServerUrl'), [Url]), mbError, MB_OK);
      Result := False;
      exit;
    end;
    ServerPage.Values[0] := Url;
    if HttpRequest('GET', Url + '/health', '', Status, Response) then
      if Status = 200 then
        exit;
    Result := MsgBox(FmtMessage(CustomMessage('ServerUnreachable'), [Url]), mbConfirmation, MB_YESNO) = IDYES;
  end;
end;

{ Upgrade: close the running apps this setup replaces (only ours, see close-apps.ps1). }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Files: String;
begin
  Result := '';
  if WizardSelectedComponents(False) = '' then
  begin
    Result := CustomMessage('NoComponent');
    exit;
  end;
  Files := '';
  if WizardIsComponentSelected('admin') then
    Files := Files + ',Admin\Gym.Admin.exe';
  if WizardIsComponentSelected('cafeteria') then
    Files := Files + ',Cafeteria\Gym.Cafeteria.exe';
  ExtractTemporaryFile('close-apps.ps1');
  UpdaterStopped := True;
  StopUpdater;
  CloseOwnApps(Files);
end;

{ The Visual C++ v14 x64 runtime in one registry view: Installed = 1 and the version from Major, Minor, Bld and Rbld
  (or the Version text, "v14.44.35211.00"). }
function ReadVCRuntime(RootKey: Integer; var Version: Int64; var Text: String): Boolean;
var
  Installed, Major, Minor, Bld, Rbld: Cardinal;
  VersionText: String;
begin
  Result := False;
  if not RegQueryDWordValue(RootKey, VCRuntimeKey, 'Installed', Installed) then
    exit;
  if Installed <> 1 then
    exit;
  if RegQueryDWordValue(RootKey, VCRuntimeKey, 'Major', Major) and RegQueryDWordValue(RootKey, VCRuntimeKey, 'Minor', Minor) and
    RegQueryDWordValue(RootKey, VCRuntimeKey, 'Bld', Bld) then
  begin
    if not RegQueryDWordValue(RootKey, VCRuntimeKey, 'Rbld', Rbld) then
      Rbld := 0;
    Text := IntToStr(Major) + '.' + IntToStr(Minor) + '.' + IntToStr(Bld) + '.' + IntToStr(Rbld);
  end
  else if RegQueryStringValue(RootKey, VCRuntimeKey, 'Version', VersionText) then
  begin
    Text := Trim(VersionText);
    if (Length(Text) > 0) and ((Text[1] = 'v') or (Text[1] = 'V')) then
      Text := Copy(Text, 2, Length(Text));
  end
  else
    exit;
  Result := StrToVersion(Text, Version);
end;

{ The installed runtime: the redistributable registers it in the 32-bit registry view (WOW6432Node); the 64-bit view
  is read too, and the newer of the two counts. }
function InstalledVCRuntime(var Version: Int64; var Text: String): Boolean;
var
  Version32, Version64: Int64;
  Text32, Text64: String;
  Has32, Has64: Boolean;
begin
  Has32 := ReadVCRuntime(HKLM32, Version32, Text32);
  Has64 := ReadVCRuntime(HKLM64, Version64, Text64);
  Result := Has32 or Has64;
  if Has32 then
  begin
    Version := Version32;
    Text := Text32;
  end;
  if Has64 then
    if (not Has32) or (ComparePackedVersion(Version64, Version32) > 0) then
    begin
      Version := Version64;
      Text := Text64;
    end;
end;

{ For the camera of the Admin app: OpenCV builds of OpenCvSharp have needed the Visual C++ v14 x64 runtime (2015-2022 and later;
  the current one links it statically, CI lists its imports), so the setup makes sure it is there. Runs the bundled
  vc_redist.x64.exe when the runtime is missing or older than it. Exit codes 0, 1638 (a newer one is installed) and
  3010 (Windows must restart) are success. The uninstaller never removes it (other programs share it). }
procedure InstallVCRuntime;
var
  Installed, Bundled: Int64;
  InstalledText, LogDir, LogFile: String;
  Code: Integer;
begin
  if not WizardIsComponentSelected('admin') then
  begin
    Log('VC++ runtime x64: not needed (the Admin app is not chosen), step skipped.');
    exit;
  end;
  if not StrToVersion(VCRedistVersion, Bundled) then
    Bundled := 0;
  if InstalledVCRuntime(Installed, InstalledText) then
  begin
    if ComparePackedVersion(Installed, Bundled) >= 0 then
    begin
      Log('VC++ runtime x64: installed ' + InstalledText + ', bundled ' + VCRedistVersion + ': up to date, step skipped.');
      exit;
    end;
  end
  else
    InstalledText := 'none';

  Log('VC++ runtime x64: installed ' + InstalledText + ', bundled ' + VCRedistVersion +
    ': running vc_redist.x64.exe /install /quiet /norestart');
  WizardForm.StatusLabel.Caption := CustomMessage('StatusVCRuntime');
  WizardForm.FilenameLabel.Caption := '';
  ExtractTemporaryFile('vc_redist.x64.exe');
  LogDir := ExpandConstant('{commonappdata}\Deniz\logs');
  ForceDirectories(LogDir);
  LogFile := LogDir + '\vc_redist-x64.log';
  if not Exec(ExpandConstant('{tmp}\vc_redist.x64.exe'), '/install /quiet /norestart /log "' + LogFile + '"', '',
    SW_HIDE, ewWaitUntilTerminated, Code) then
  begin
    Log('VC++ runtime x64: vc_redist.x64.exe did not start: ' + SysErrorMessage(Code));
    VCRuntimeFailed := True;
  end
  else if Code = 0 then
    Log('VC++ runtime x64: vc_redist.x64.exe exit code 0: installed.')
  else if Code = 1638 then
    Log('VC++ runtime x64: vc_redist.x64.exe exit code 1638: a newer version is already installed.')
  else if Code = 3010 then
  begin
    Log('VC++ runtime x64: vc_redist.x64.exe exit code 3010: installed; Windows must restart before the camera works.');
    VCRuntimeRestart := True;
  end
  else
  begin
    Log('VC++ runtime x64: vc_redist.x64.exe exit code ' + IntToStr(Code) + ': FAILED (log ' + LogFile + ').');
    VCRuntimeFailed := True;
  end;
  if VCRuntimeFailed then
    SuppressibleMsgBox(FmtMessage(CustomMessage('VCRuntimeFailed'), [IntToStr(Code), LogFile]), mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Params: String;
begin
  if CurStep <> ssPostInstall then
    exit;
  InstallVCRuntime;
  { The Cashier keeps its encrypted database in %ProgramData%\Deniz\local (locked folder). }
  Params := '-ServerUrl "' + NormalizeServerUrl(ServerPage.Values[0]) + '"';
  if WizardIsComponentSelected('admin') or WizardIsComponentSelected('cafeteria') then
    Params := Params + ' -LocalFolder';
  Code := RunPowerShellScript(ExpandConstant('{app}\Setup\station-config.ps1'), Params);
  ConfigureRan := True;
  ConfigOk := (Code = 0);
  if not ConfigOk then
    SuppressibleMsgBox(FmtMessage(CustomMessage('ConfigFailed'), [StationConfigPath, IntToStr(Code)]), mbError, MB_OK, IDOK);
  UpdaterStopped := False;
  UpdaterFailed := RunPowerShellScript(ExpandConstant('{app}\Setup\updater-service.ps1'), '-Action install') <> 0;
  if UpdaterFailed then
    SuppressibleMsgBox(CustomMessage('UpdaterFailed'), mbError, MB_OK, IDOK);
end;

{ Cancelled or failed after the updater was stopped: start it again. }
procedure DeinitializeSetup;
begin
  if UpdaterStopped then
    StartUpdater;
end;

{ vc_redist.x64.exe answered 3010: the finished page asks to restart Windows (a silent /NORESTART install does not). }
function NeedRestart: Boolean;
begin
  Result := VCRuntimeRestart;
  if Result then
    Log('A restart of Windows is needed for the Visual C++ runtime.');
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if ConfigureRan and not ConfigOk then
    Result := 21
  else if VCRuntimeFailed then
    Result := 22
  else if UpdaterFailed then
    Result := 23;
end;

{ Uninstall: the dialog with "Also delete all shop data" (unchecked), or the silent switches (common.iss). }
function InitializeUninstall: Boolean;
begin
  Result := StartUninstall;
end;

{ Uninstall: first our running apps whose files are removed are closed (close-apps.ps1; only the apps the
  Server setup on this PC does not keep). With the data: station-wipe.ps1 then deletes local\ and the station's log before the apps
  are removed. station.json and the Server setup's files are kept. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Files: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    Files := '';
    if UninstallRemovesApp('{FF60EE6B-3BE8-45E5-AAA9-AE4ED123CC1B}', 'admin') then
      Files := Files + ',Admin\Gym.Admin.exe';
    if UninstallRemovesApp('{FF60EE6B-3BE8-45E5-AAA9-AE4ED123CC1B}', 'cafeteria') then
      Files := Files + ',Cafeteria\Gym.Cafeteria.exe';
    if Files <> '' then
      CloseOwnApps(Files);
    RunPowerShellScript(ExpandConstant('{app}\Setup\updater-service.ps1'), '-Action remove -Role station');
    if UninstallWipeData then
      UninstallWipeCode := RunPowerShellScript(ExpandConstant('{app}\Setup\station-wipe.ps1'), '');
  end
  else if CurUninstallStep = usDone then
    ShowUninstallResult;
end;
