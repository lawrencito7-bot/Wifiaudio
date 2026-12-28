; Instalador de WiFi Audio Sender (PC 1, la que tiene la XR18 conectada por USB)
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

; Compilar la versión de 32 bits: ISCC /DX86=1 sender.iss
#ifdef X86
  #define PublishDir "..\sender\publish-x86"
  #define OutSuffix "-x86"
  #define NameSuffix " (32 bits)"
#else
  #define PublishDir "..\sender\publish"
  #define OutSuffix ""
  #define NameSuffix ""
#endif

[Setup]
AppId={{6B1E6B5A-2F4D-4C55-9C0E-5A3B6D5E1A01}
AppName=WiFi Audio Sender{#NameSuffix}
AppVersion={#AppVersion}
AppPublisher=Lawrence
DefaultDirName={autopf}\WifiAudioSender
DefaultGroupName=WiFi Audio
OutputDir=..\dist
OutputBaseFilename=WifiAudio-Sender{#OutSuffix}-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
#ifndef X86
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
PrivilegesRequired=admin
UninstallDisplayIcon={app}\WifiAudioSender.exe
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un icono en el escritorio"; Flags: unchecked

[Files]
Source: "{#PublishDir}\WifiAudioSender.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\WiFi Audio Sender{#NameSuffix}"; Filename: "{app}\WifiAudioSender.exe"
Name: "{group}\Desinstalar WiFi Audio Sender"; Filename: "{uninstallexe}"
Name: "{autodesktop}\WiFi Audio Sender"; Filename: "{app}\WifiAudioSender.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WifiAudioSender.exe"; Description: "Abrir WiFi Audio Sender"; Flags: nowait postinstall skipifsilent
