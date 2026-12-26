; Instalador del plugin "VBAN Audio Input" para OBS Studio (PC 2, la que transmite)
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#define PluginName "obs-vban-audio"

[Setup]
AppId={{6B1E6B5A-2F4D-4C55-9C0E-5A3B6D5E1A02}
AppName=WiFi Audio - Plugin VBAN para OBS
AppVersion={#AppVersion}
AppPublisher=Lawrence
; La carpeta de destino es la de OBS Studio (se detecta sola desde el registro).
DefaultDirName={code:GetObsDir}
AppendDefaultDirName=no
DirExistsWarning=no
UsePreviousAppDir=no
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=WifiAudio-OBS-Plugin-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
CloseApplications=yes
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "firewall"; Description: "Permitir el puerto UDP 6980 de entrada en el Firewall de Windows (recomendado)"

[Files]
Source: "..\dist\{#PluginName}\bin\64bit\{#PluginName}.dll"; DestDir: "{app}\obs-plugins\64bit"; Flags: ignoreversion
Source: "..\dist\{#PluginName}\bin\64bit\{#PluginName}.pdb"; DestDir: "{app}\obs-plugins\64bit"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\dist\{#PluginName}\data\*"; DestDir: "{app}\data\obs-plugins\{#PluginName}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""WiFi Audio VBAN (UDP 6980)"" dir=in action=allow protocol=UDP localport=6980"; Flags: runhidden; Tasks: firewall

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""WiFi Audio VBAN (UDP 6980)"""; Flags: runhidden; RunOnceId: "DelFirewallRule"

[Code]
function GetObsDir(Param: String): String;
begin
  if not RegQueryStringValue(HKLM64, 'SOFTWARE\OBS Studio', '', Result) then
    Result := ExpandConstant('{commonpf64}\obs-studio');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    if not DirExists(WizardDirValue + '\obs-plugins\64bit') then
    begin
      MsgBox('La carpeta elegida no parece ser una instalación de OBS Studio (falta obs-plugins\64bit).' + #13#10 +
             'Selecciona la carpeta donde está instalado OBS.', mbError, MB_OK);
      Result := False;
    end;
  end;
end;
