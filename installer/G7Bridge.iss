#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PackageDir
  #define PackageDir "..\artifacts\package"
#endif
#define AppName "G7 InputBridge"
#define AppExe "G7InputBridge.exe"
#define AppMutexName "Local\G7InputBridge"
; Earlier identities this installer replaces: the upstream "G7 Bridge" and "G7 GyroLink".
#define BridgeAppId "{EE3C8A87-8DA9-4A19-8382-716F559B6587}_is1"
#define BridgeMutex "Local\Grimm.G7Bridge"
#define GyroLinkAppId "{2A7E4F6F-CFB1-4497-AA34-E41BBD362FC1}_is1"
#define GyroLinkMutex "Local\G7GyroLink"

[Setup]
AppId={{32C4B260-3664-4A79-B827-1E41DDFD5652}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Rayekkk
AppPublisherURL=https://github.com/Rayekkk/G7InputBridge
AppSupportURL=https://github.com/Rayekkk/G7InputBridge/issues
AppUpdatesURL=https://github.com/Rayekkk/G7InputBridge/releases
LicenseFile=..\vendor\licenses\GameInput-LICENSE.txt
DefaultDirName={autopf}\{#AppName}
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DefaultGroupName={#AppName}
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.26100
PrivilegesRequired=admin
OutputDir=..\artifacts\installer
OutputBaseFilename=G7InputBridge-{#AppVersion}-Setup-x64
SetupIconFile=..\assets\G7InputBridge.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
AppMutex={#AppMutexName}
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage
UsePreviousLanguage=no
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany=Rayekkk
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "dutch"; MessagesFile: "compiler:Languages\Dutch.isl"

[CustomMessages]
english.DesktopShortcut=Create a desktop shortcut
polish.DesktopShortcut=Utwórz skrót na pulpicie
dutch.DesktopShortcut=Een snelkoppeling op het bureaublad maken
english.Launch=Open {#AppName}
polish.Launch=Uruchom {#AppName}
dutch.Launch={#AppName} openen
english.Components=Installs {#AppName}, its controller service, and required HidHide / USB virtual-controller drivers. A driver installation may briefly reconnect USB devices. Restart Windows if requested. No firmware updates or Windows Developer Mode are needed.
polish.Components=Instaluje {#AppName}, jego usługę kontrolera oraz wymagane sterowniki HidHide i wirtualnego kontrolera USB. Podczas instalacji sterowników urządzenia USB mogą się na chwilę rozłączyć. Uruchom ponownie Windows, jeśli pojawi się taka prośba. Aktualizacje firmware ani tryb dewelopera nie są potrzebne.
dutch.Components=Installeert {#AppName}, de controllerdienst en de benodigde HidHide-/virtuele USB-controllerdrivers. Bij driverinstallatie kunnen USB-apparaten kort opnieuw verbinden. Herstart Windows als daarom wordt gevraagd. Firmwareupdates en Windows-ontwikkelaarsmodus zijn niet nodig.
english.Preparing=Preparing the controller service...
polish.Preparing=Przygotowywanie usługi kontrolera...
dutch.Preparing=De controllerdienst voorbereiden...
english.Configuring=Installing controller drivers and configuring {#AppName}. This may take a few minutes...
polish.Configuring=Instalowanie sterowników i konfigurowanie {#AppName}. To może potrwać kilka minut...
dutch.Configuring=Controllerdrivers installeren en {#AppName} instellen. Dit kan enkele minuten duren...
english.Failed={#AppName} setup could not complete (code %1). See %2 for details. Restart Windows if a driver installation is pending, then run this installer again.
polish.Failed=Nie udało się dokończyć instalacji {#AppName} (kod %1). Szczegóły: %2. Jeśli instalacja sterownika czeka na restart, uruchom ponownie Windows i jeszcze raz ten instalator.
dutch.Failed=De installatie van {#AppName} kon niet worden voltooid (code %1). Zie %2 voor details. Herstart Windows als een driverinstallatie nog niet voltooid is en voer deze installer opnieuw uit.
english.FixedPath={#AppName} must be installed in its default Program Files folder.
polish.FixedPath={#AppName} musi być zainstalowany w domyślnym folderze Program Files.
dutch.FixedPath={#AppName} moet in de standaardmap onder Program Files worden geinstalleerd.
english.CloseFirst=Exit {#AppName} from its system tray menu before continuing.
polish.CloseFirst=Zamknij {#AppName} z menu w zasobniku systemowym, zanim przejdziesz dalej.
dutch.CloseFirst=Sluit {#AppName} via het systeemvakmenu voordat je verdergaat.
english.CloseLegacy=Exit the earlier %1 from its system tray menu first; it is removed and replaced by {#AppName}.
polish.CloseLegacy=Najpierw zamknij wcześniejszy %1 z menu w zasobniku; zostanie usunięty i zastąpiony przez {#AppName}.
dutch.CloseLegacy=Sluit eerst de eerdere %1 via het systeemvakmenu; die wordt verwijderd en vervangen door {#AppName}.
english.LegacyFailed=The earlier %1 could not be removed (code %2). Uninstall it from Windows Settings, then run this installer again.
polish.LegacyFailed=Nie udało się usunąć wcześniejszego programu %1 (kod %2). Odinstaluj go w Ustawieniach Windows i uruchom ten instalator ponownie.
dutch.LegacyFailed=De eerdere %1 kon niet worden verwijderd (code %2). Verwijder die via Windows-instellingen en voer deze installer opnieuw uit.
english.RemovalFailed=The controller service or its device-hiding rules could not be removed. Files have been kept. See %1.
polish.RemovalFailed=Nie udało się usunąć usługi kontrolera albo jej reguł ukrywania urządzeń. Pliki zostały zachowane. Zobacz %1.
dutch.RemovalFailed=De controllerdienst of de eigen verbergregels konden niet worden verwijderd. De bestanden zijn behouden. Zie %1.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"

[Files]
Source: "{#PackageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commonprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:Launch}"; Flags: postinstall nowait skipifsilent runasoriginaluser; Check: CanLaunch

[Code]
var
  DriverRestartRequired: Boolean;
  Prepared: Boolean;

function ErrorLog: String;
begin
  Result := ExpandConstant('{commonappdata}\G7InputBridge\setup-error.txt');
end;

function CanLaunch: Boolean;
begin
  Result := not DriverRestartRequired;
end;

// Earlier builds used another service, folder and hiding record. Their own uninstaller
// stops that service and removes its HidHide rule before we install.
function RemoveLegacy(Key, Mutex, RunValue: String): String;
var
  Command: String;
  Code, I: Integer;
begin
  Result := '';
  if not RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + Key, 'UninstallString', Command) then Exit;
  if CheckForMutexes(Mutex) then
  begin
    Result := FmtMessage(CustomMessage('CloseLegacy'), [RunValue]);
    Exit;
  end;
  if not Exec(RemoveQuotes(Command), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
  begin
    Result := FmtMessage(CustomMessage('LegacyFailed'), [RunValue, IntToStr(Code)]);
    Exit;
  end;
  // An Inno uninstaller relaunches itself from a temporary copy and returns at once;
  // wait until it has really finished (its uninstall key disappears).
  for I := 0 to 120 do
  begin
    if not RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + Key) then Break;
    Sleep(500);
  end;
  if RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + Key) then
    Result := FmtMessage(CustomMessage('LegacyFailed'), [RunValue, 'timeout']);
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', RunValue);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Helper: String;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\{#AppName}')) <> 0 then
  begin
    Result := CustomMessage('FixedPath');
    Exit;
  end;
  if CheckForMutexes('{#AppMutexName}') then
  begin
    Result := CustomMessage('CloseFirst');
    Exit;
  end;
  if Prepared then Exit;
  Result := RemoveLegacy('{#BridgeAppId}', '{#BridgeMutex}', 'G7 Bridge');
  if Result <> '' then Exit;
  Result := RemoveLegacy('{#GyroLinkAppId}', '{#GyroLinkMutex}', 'G7 GyroLink');
  if Result <> '' then Exit;
  WizardForm.StatusLabel.Caption := CustomMessage('Preparing');
  // Run the new helper before overwriting an older installation. The same files
  // are stored once in the installer. No installed app or service is launched.
  ExtractTemporaryFiles('{app}\*');
  Helper := ExpandConstant('{tmp}\') + '{app}\{#AppExe}';
  if not Exec(Helper, '--prepare-setup', ExtractFileDir(Helper), SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := FmtMessage(CustomMessage('Failed'), [IntToStr(Code), ErrorLog])
  else if Code <> 0 then
    Result := FmtMessage(CustomMessage('Failed'), [IntToStr(Code), ErrorLog])
  else
    Prepared := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    WizardForm.StatusLabel.Caption := CustomMessage('Configuring');
    if not Exec(ExpandConstant('{app}\{#AppExe}'), '--configure-service', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      RaiseException(FmtMessage(CustomMessage('Failed'), [IntToStr(Code), ErrorLog]));
    if (Code <> 0) and (Code <> 3010) then
      RaiseException(FmtMessage(CustomMessage('Failed'), [IntToStr(Code), ErrorLog]));
    DriverRestartRequired := Code = 3010;
  end;
end;

function NeedRestart: Boolean;
begin
  Result := DriverRestartRequired;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := CustomMessage('Components') + NewLine + NewLine + MemoDirInfo + NewLine + MemoTasksInfo;
end;

function InitializeUninstall: Boolean;
begin
  Result := not CheckForMutexes('{#AppMutexName}');
  if not Result then MsgBox(CustomMessage('CloseFirst'), mbError, MB_OK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  // Run after the user's uninstall confirmation, before Inno deletes any files.
  if CurUninstallStep = usUninstall then
  begin
    if not Exec(ExpandConstant('{app}\{#AppExe}'), '--uninstall-service', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      RaiseException(FmtMessage(CustomMessage('RemovalFailed'), [ErrorLog]));
    if Code <> 0 then RaiseException(FmtMessage(CustomMessage('RemovalFailed'), [ErrorLog]));
    // The app creates its sign-in start per user; remove it for the uninstalling user.
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', '{#AppName}');
  end;
end;
