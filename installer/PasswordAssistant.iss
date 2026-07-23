#ifndef MyAppVersion
  #define MyAppVersion "0.3.0"
#endif

[Setup]
AppId={{2B22D91D-6E48-48A6-AAB9-E3F774C73E20}
AppName=怪兽密码助手
AppVersion={#MyAppVersion}
AppPublisher=Password Assistant
DefaultDirName={localappdata}\Programs\PasswordAssistant
DefaultGroupName=怪兽密码助手
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=PasswordAssistant-{#MyAppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\PasswordAssistant.exe
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\怪兽密码助手"; Filename: "{app}\PasswordAssistant.exe"
Name: "{autodesktop}\怪兽密码助手"; Filename: "{app}\PasswordAssistant.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PasswordAssistant.exe"; Description: "启动怪兽密码助手"; Flags: nowait postinstall skipifsilent
