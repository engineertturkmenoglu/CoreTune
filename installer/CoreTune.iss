; CoreTune — Inno Setup betiği (isteğe bağlı, daha profesyonel bir kurulum sihirbazı için)
; Kullanım: Inno Setup 6'yı kurun (https://jrsoftware.org/isdl.php), önce build.bat'ı çalıştırın,
; sonra bu dosyayı Inno Setup ile açıp "Compile" deyin. Çıktı: dist\CoreTune_Setup_Inno.exe

#define AppName "CoreTune"
#define AppVersion "1.6.0"

[Setup]
AppId={{6C1B2F7E-4E1D-4C55-9C1A-C0E7A11E7B01}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=CoreTune
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=CoreTune_Setup_Inno
SetupIconFile=..\assets\CoreTune.ico
UninstallDisplayIcon={app}\CoreTune.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
InfoBeforeFile=..\BENIOKU.md

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstü kısayolu oluştur"; GroupDescription: "Ek simgeler:"

[Files]
Source: "..\build\CoreTune.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\BENIOKU.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\CoreTune.exe"
Name: "{group}\Beni Oku"; Filename: "{app}\BENIOKU.md"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\CoreTune.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\CoreTune.exe"; Description: "CoreTune'u şimdi başlat"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
Filename: "{app}\CoreTune.exe"; Parameters: "--revert-all"; RunOnceId: "RevertTweaks"; Flags: waituntilterminated
; --revert-all başarısız olsa bile yönetici yetkili oturum açılış görevi geride kalmasın
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn CoreTune /f"; RunOnceId: "RemoveTask"; Flags: runhidden waituntilterminated

[UninstallDelete]
Type: filesandordirs; Name: "{commonappdata}\CoreTune"
