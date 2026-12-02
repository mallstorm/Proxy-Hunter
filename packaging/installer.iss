#ifndef AppVersion
#error AppVersion required
#endif
[Setup]
AppId=Mallstorm.ProxyHunter
AppName=Proxy Hunter Preview
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\ProxyHunter
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts
OutputBaseFilename=ProxyHunter-{#AppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\ProxyHunter.Desktop.exe
[Files]
Source: "..\artifacts\installed-scd\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userprograms}\Proxy Hunter Preview"; Filename: "{app}\ProxyHunter.Desktop.exe"
