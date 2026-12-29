; Instalador de WiFi Audio Sender (PC 1, la que tiene la consola conectada por USB).
; Se instala solo para el usuario actual (sin administrador) para que pueda actualizarse en silencio.
; Compilar la versión de 32 bits: ISCC /DX86=1 sender.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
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
AppId={{B7C3A6D2-6E0F-4B8B-9A55-0C3D1F7A2E11}
AppName=WiFi Audio Sender{#NameSuffix}
AppVersion={#AppVersion}
AppPublisher=Lawrence
DefaultDirName={autopf}\WifiAudioSender
DefaultGroupName=WiFi Audio
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WifiAudio-Sender{#OutSuffix}-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
#ifndef X86
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
CloseApplications=yes
RestartApplications=no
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
; Instalación manual: casilla "Abrir WiFi Audio Sender"
Filename: "{app}\WifiAudioSender.exe"; Description: "Abrir WiFi Audio Sender"; Flags: nowait postinstall skipifsilent
; Actualización automática (en silencio): la app se vuelve a abrir sola, minimizada
Filename: "{app}\WifiAudioSender.exe"; Parameters: "--minimized"; Flags: nowait; Check: WizardSilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
  // Las versiones 1 a 4 se instalaban para todos los usuarios (con administrador).
  if RegKeyExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6B1E6B5A-2F4D-4C55-9C0E-5A3B6D5E1A01}_is1') then
    MsgBox('Se detectó una versión anterior de WiFi Audio Sender instalada para todos los usuarios.' + #13#10 +
           'Desinstálala una vez desde Configuración > Aplicaciones para evitar accesos directos duplicados.',
           mbInformation, MB_OK);
end;
