; Instalador del plugin "VBAN Audio Input" para OBS Studio (PC 2, la que transmite).
; Se instala en la carpeta de plugins del usuario (%APPDATA%\obs-studio\plugins): no necesita administrador
; y puede actualizarse en silencio cuando OBS se cierra.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define PluginName "obs-vban-audio"
#define FwRule "WiFi Audio VBAN (UDP 6980)"

[Setup]
AppId={{E3F2A9C4-1B7D-4E5A-8C60-7A9D2B4F6C12}
AppName=WiFi Audio - VBAN para OBS
AppVersion={#AppVersion}
AppPublisher=Lawrence
DefaultDirName={userappdata}\obs-studio\plugins\{#PluginName}
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WifiAudio-OBS-Plugin-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "firewall"; Description: "Permitir el puerto UDP 6980 de entrada en el Firewall de Windows (pide permiso de administrador)"

[Files]
Source: "..\dist\{#PluginName}\bin\64bit\{#PluginName}.dll"; DestDir: "{app}\bin\64bit"; Flags: ignoreversion
Source: "..\dist\{#PluginName}\bin\64bit\{#PluginName}.pdb"; DestDir: "{app}\bin\64bit"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\dist\{#PluginName}\data\*"; DestDir: "{app}\data"; Flags: ignoreversion recursesubdirs createallsubdirs

[Run]
; La regla del Firewall necesita administrador: solo en la instalación manual y solo si no existe ya.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#FwRule}"" dir=in action=allow protocol=UDP localport=6980"; Verb: "runas"; Flags: shellexec runhidden; Tasks: firewall; Check: NeedFirewallRule

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#FwRule}"""; Verb: "runas"; Flags: shellexec runhidden; RunOnceId: "DelFirewallRule"; Check: not UninstallSilent

[Code]
function NeedFirewallRule(): Boolean;
var
  Code: Integer;
begin
  Result := not WizardSilent;
  if Result then
    if Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall show rule name="{#FwRule}"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
      Result := (Code <> 0);
end;

function InitializeSetup(): Boolean;
var
  ObsDir: String;
begin
  Result := True;
  // Las versiones 1 y 2 copiaban el plugin dentro de la carpeta de OBS (con administrador). Dos copias chocarían.
  if RegQueryStringValue(HKLM64, 'SOFTWARE\OBS Studio', '', ObsDir) then
    if FileExists(ObsDir + '\obs-plugins\64bit\{#PluginName}.dll') then
    begin
      MsgBox('Se detectó una versión anterior del plugin instalada dentro de la carpeta de OBS.' + #13#10 +
             'Desinstala "WiFi Audio - Plugin VBAN para OBS" desde Configuración > Aplicaciones y vuelve a ejecutar este instalador.',
             mbError, MB_OK);
      Result := False;
    end;
end;
