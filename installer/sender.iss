; Instalador de WiFi Audio Sender (PC 1, la que tiene la XR18 conectada por USB)
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{6B1E6B5A-2F4D-4C55-9C0E-5A3B6D5E1A01}
AppName=WiFi Audio Sender
AppVersion={#AppVersion}
AppPublisher=Lawrence
DefaultDirName={autopf}\WifiAudioSender
DefaultGroupName=WiFi Audio
OutputDir=..\dist
OutputBaseFilename=WifiAudio-Sender-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\WifiAudioSender.exe
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un icono en el escritorio"; Flags: unchecked

[Files]
Source: "..\sender\publish\WifiAudioSender.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\WiFi Audio Sender"; Filename: "{app}\WifiAudioSender.exe"
Name: "{group}\Desinstalar WiFi Audio Sender"; Filename: "{uninstallexe}"
Name: "{autodesktop}\WiFi Audio Sender"; Filename: "{app}\WifiAudioSender.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WifiAudioSender.exe"; Description: "Abrir WiFi Audio Sender"; Flags: nowait postinstall skipifsilent
