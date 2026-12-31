; Instalador do Lume. Compilado por instalador-windows.ps1 (Inno Setup).
#ifndef Versao
  #define Versao "0.0.0"
#endif

; com /DTeste sai uma cópia com outra identidade, para testar instalação e remoção sem tocar na real
#ifdef Teste
  #define Nome "Lume Teste"
  #define Codigo "{{1D0B7E55-0000-4C3A-9F11-7E57C0DE0001}"
#else
  #define Nome "Lume"
  #define Codigo "{{8E2C6C1A-5B7D-4E55-9C0B-2F4E9A7D31B6}"
#endif

[Setup]
AppId={#Codigo}
AppName={#Nome}
AppVersion={#Versao}
AppPublisher=Glyson Cavalcanti
DefaultDirName={autopf}\Lume
; por usuário, sem pedir senha de administrador (a pessoa pode escolher instalar para todos)
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=..\assets\logo\lume.ico
LicenseFile=..\LICENCA.txt
WizardSmallImageFile=..\dist\logo-instalador.bmp
UninstallDisplayIcon={app}\Lume.exe
UninstallDisplayName={#Nome}
CloseApplications=yes
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist\instalador
OutputBaseFilename=Lume-Setup-{#Versao}

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; versões anteriores não deixam arquivos velhos para trás
Type: filesandordirs; Name: "{app}\*.dll"

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#Nome}"; Filename: "{app}\Lume.exe"
Name: "{autodesktop}\{#Nome}"; Filename: "{app}\Lume.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Lume.exe"; Description: "{cm:LaunchProgram,Lume}"; Flags: nowait postinstall skipifsilent

[Code]
// a primeira versão do Lume usava outro instalador: tira antes, para não ficarem dois
procedure CurStepChanged(CurStep: TSetupStep);
var
  Command: String;
  Code: Integer;
begin
#ifndef Teste
  if (CurStep = ssInstall) and RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\LumeApp', 'QuietUninstallString', Command) then
    Exec(ExpandConstant('{cmd}'), '/C "' + Command + '"', '', SW_HIDE, ewWaitUntilTerminated, Code);
#endif
end;

// os dados do app só são apagados se a pessoa pedir; a biblioteca, em Documentos, nunca
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  Data := ExpandConstant('{localappdata}\Lume');
  if (CurUninstallStep = usPostUninstall) and DirExists(Data) then
    if SuppressibleMsgBox('Apagar também os seus dados do Lume?' + #13#10 + #13#10 +
        'Isso inclui os projetos, os marcadores, os ajustes e as cópias de segurança guardadas em ' + Data + '.' + #13#10 +
        'A sua biblioteca, em Documentos\Biblioteca Lume, fica.' + #13#10 +
        'Os seus arquivos PDF e EPUB não são tocados. Não dá para desfazer.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(Data, True, True, True);
end;
