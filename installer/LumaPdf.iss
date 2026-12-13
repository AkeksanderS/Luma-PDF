#define AppName "Luma PDF"
#define AppVersion "1.4.0"
#define AppPublisher "Luma PDF"
#define AppExeName "LumaPdf.exe"

[Setup]
AppId={{F75AB713-5A3C-4826-9E55-3E095E023B7C}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
DefaultDirName={autopf}\Luma PDF
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir=..\artifacts\installer
OutputBaseFilename=LumaPdf-Setup-{#AppVersion}-win-x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные ярлыки:"; Flags: unchecked

[Files]
Source: "..\src\LumaPdf.App\bin\Release\net10.0-windows\win-x64\publish\*"; DestDir: "{app}"; Excludes: "*.pdb,portable.flag,Data\*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKLM64; Subkey: "Software\Classes\LumaPdf.Document"; ValueType: string; ValueName: ""; ValueData: "PDF Document"; Flags: uninsdeletekey
Root: HKLM64; Subkey: "Software\Classes\LumaPdf.Document\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExeName},0"
Root: HKLM64; Subkey: "Software\Classes\LumaPdf.Document\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKLM64; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "LumaPdf.Document"; ValueData: ""; Flags: uninsdeletevalue
Root: HKLM64; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".pdf"; ValueData: ""; Flags: uninsdeletekey
Root: HKLM64; Subkey: "Software\LumaPdf\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKLM64; Subkey: "Software\LumaPdf\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Просмотр и работа с PDF-документами"
Root: HKLM64; Subkey: "Software\LumaPdf\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\{#AppExeName},0"
Root: HKLM64; Subkey: "Software\LumaPdf\Capabilities\FileAssociations"; ValueType: string; ValueName: ".pdf"; ValueData: "LumaPdf.Document"
Root: HKLM64; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#AppName}"; ValueData: "Software\LumaPdf\Capabilities"; Flags: uninsdeletevalue
