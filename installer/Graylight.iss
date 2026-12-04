; ============================================================================
;  Graylight - installer
;
;  Build:
;    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" /DMyAppVersion=1.0.0 installer\Graylight.iss
;
;  Ocekuje Native AOT publish u .\publish :
;    dotnet publish src/Graylight.Desktop/Graylight.Desktop.csproj -c Release -r win-x64 -o publish
;  (PublishAot je u csproj-u; masina koja radi publish mora imati MSVC linker -
;   "Desktop development with C++" workload. Krajnjem korisniku .NET runtime
;   NIJE potreban: exe je nativan i samodostatan.)
;
;  Jedina runtime zavisnost koju instaler rjesava je Microsoft Visual C++
;  Runtime (vcruntime140/msvcp140) - treba je raw_r.dll (LibRaw, vcpkg build sa
;  dinamickim CRT-om) za NEF/RAW podrsku. Ako nedostaje, preuzme se i instalira.
;  Zahtijeva Inno Setup 6.3 ili noviji (CreateDownloadPage + x64compatible).
; ============================================================================

#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif

#define MyAppName        "Graylight"
#define MyAppPublisher   "Finity Software"
#define MyAppURL         "https://github.com/finitysoftware/graylight"
#define MyAppExeName     "Graylight.exe"
#define MyProgId         "Graylight.Image"
#define PublishDir       "..\publish"

; VC++ 2015-2022 Redistributable (x64) - zvanicni Microsoft permalink.
; Treba ga iskljucivo raw_r.dll (LibRaw); bez njega aplikacija radi, ali NEF
; podrska tiho nestaje (RawDecoder.IsAvailable = false). Ako se LibRaw ikad
; rebuilduje sa statickim CRT-om, cijeli VC redist mehanizam se moze obrisati.
#define VCRedistUrl      "https://aka.ms/vs/17/release/vc_redist.x64.exe"

; VersionInfoVersion mora biti cisto numericki (x.y.z) - ako verzija ima
; sufiks poput 1.2.0-beta, za version info se koristi samo numericki dio.
#if Pos("-", MyAppVersion) > 0
  #define MyFileVersion Copy(MyAppVersion, 1, Pos("-", MyAppVersion) - 1)
#else
  #define MyFileVersion MyAppVersion
#endif

[Setup]
; Identitet aplikacije kroz sve buduce verzije.
; NE mijenjaj nakon prvog objavljenog release-a - inace se update instalira
; kao zasebna kopija umjesto da zamijeni postojecu.
AppId={{7C4F1B92-3A5E-4D18-9C6A-2E8B4F0D71A3}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyFileVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup

DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=Graylight-{#MyAppVersion}-win-x64-setup
SetupIconFile=..\src\Graylight.Desktop\app.ico

; Zadrzano admin: eventualna instalacija VC++ runtimea trazi admina, a i
; rezim instalacije ne treba mijenjati poslije prvog objavljenog release-a
; (promjena rezima napravi dvostruku instalaciju umjesto update-a).
PrivilegesRequired=admin

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "associate";   Description: "Register Graylight as an option for image files"; GroupDescription: "File associations:"

[Files]
; PDB simboli ne idu korisnicima - samo nepotrebno sire instalaciju.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}";  Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; VC++ runtime prvi (ako je preuzet), aplikacija poslije. [Run] stavke se
; izvrsavaju redom. Svaka stavka MORA biti u jednom redu - Inno Setup nema
; nastavak reda u sekcijama.
Filename: "{tmp}\vc_redist.x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installing Microsoft Visual C++ Runtime..."; Check: VCRedistInstallerDownloaded; Flags: waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Registry]
; ---------------------------------------------------------------------------
; ProgID - opisuje KAKO Graylight otvara sliku.
; Registruje se uvijek; sam po sebi ne mijenja korisnikov default.
; ---------------------------------------------------------------------------
Root: HKA; Subkey: "Software\Classes\{#MyProgId}"; ValueType: string; ValueData: "Image File"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#MyProgId}\DefaultIcon"; ValueType: string; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#MyProgId}\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""

; ---------------------------------------------------------------------------
; Registracija aplikacije - ovim se Graylight pojavljuje u "Open with" listi.
; ---------------------------------------------------------------------------
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\DefaultIcon"; ValueType: string; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""

Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jpg";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jpeg"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jpe";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jfif"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".mpo";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".png";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".apng"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".bmp";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".dib";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".gif";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tif";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tiff"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".webp"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".ico";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".psd";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".psb";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jxr";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".wdp";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".dds";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tga";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".heic"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".heif"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".hif";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".avif"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jxl";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".nef";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".nrw";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".dng";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".raf";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".cr2";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".arw";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".sr2";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".srf";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".pef";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".srw";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".3fr";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".fff";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".iiq";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".mos";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".mef";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".erf";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".dcr";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".kdc";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".orf";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".rw2";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".rwl";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".cr3";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".crw";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".mrw";  ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".ori";  ValueData: ""

; ---------------------------------------------------------------------------
; Capabilities - ovim Graylight ulazi u Settings > Default apps, gdje ga
; korisnik moze postaviti kao podrazumijevani. Windows 10+ ne dozvoljava da to
; instaler uradi umjesto njega (default handler je zasticen hesom).
; ---------------------------------------------------------------------------
Root: HKA; Subkey: "Software\{#MyAppName}"; Tasks: associate; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"; Tasks: associate; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Fast GPU-accelerated image viewer for Windows"; Tasks: associate

Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpg";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpeg"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpe";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jfif"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mpo";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".png";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".apng"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".bmp";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".dib";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gif";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tif";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tiff"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".webp"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".ico";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".psd";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".psb";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jxr";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wdp";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".dds";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tga";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".heic"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".heif"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".hif";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".avif"; ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jxl";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".nef";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".nrw";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".dng";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".raf";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".cr2";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".arw";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".sr2";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".srf";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".pef";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".srw";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".3fr";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".fff";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".iiq";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mos";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mef";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".erf";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".dcr";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".kdc";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".orf";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".rw2";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".rwl";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".cr3";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".crw";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mrw";  ValueData: "{#MyProgId}"; Tasks: associate
Root: HKA; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".ori";  ValueData: "{#MyProgId}"; Tasks: associate

Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\{#MyAppName}\Capabilities"; Tasks: associate; Flags: uninsdeletevalue

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

; ============================================================================
[Code]
var
  DownloadPage: TDownloadWizardPage;
  VCRedistChecked: Boolean;
  VCRedistMissing: Boolean;

{ VC++ 2015-2022 runtime (x64): zvanicni registry kljuc, plus fallback provjera
  samih dll-ova u System32 - ako su tamo, ucitavanje radi bez obzira na
  registry. Rezultat se kesira jer se funkcija poziva i iz [Run] Check-a. }
function DetectVCRedist: Boolean;
var
  Installed: Cardinal;
begin
  Result :=
    (RegQueryDWordValue(HKLM64,
       'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64',
       'Installed', Installed) and (Installed = 1))
    or (FileExists(ExpandConstant('{sys}\vcruntime140.dll')) and
        FileExists(ExpandConstant('{sys}\msvcp140.dll')));
end;

function NeedsVCRedist: Boolean;
begin
  if not VCRedistChecked then
  begin
    VCRedistMissing := not DetectVCRedist;
    VCRedistChecked := True;
  end;
  Result := VCRedistMissing;
end;

{ [Run] stavka za runtime se izvrsava samo ako je fajl stvarno preuzet -
  stiti od pada kada preuzimanje ne uspije a korisnik izabere nastavak. }
function VCRedistInstallerDownloaded: Boolean;
begin
  Result := NeedsVCRedist and
            FileExists(ExpandConstant('{tmp}\vc_redist.x64.exe'));
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(
    SetupMessage(msgWizardPreparing),
    'Setup is downloading the Microsoft Visual C++ Runtime, which Graylight''s RAW and WebP support requires.',
    nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if (CurPageID = wpReady) and NeedsVCRedist then
  begin
    DownloadPage.Clear;
    DownloadPage.Add('{#VCRedistUrl}', 'vc_redist.x64.exe', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
      except
        { Preuzimanje nije uspjelo - ponudi nastavak: aplikacija radi i bez
          toga, samo RAW (NEF) podrska nece biti dostupna dok se runtime ne
          instalira rucno. }
        if SuppressibleMsgBox(
             'Could not download the Microsoft Visual C++ Runtime:' + #13#10#13#10 +
             GetExceptionMessage + #13#10#13#10 +
             'Graylight will work without it, but RAW and WebP support will be unavailable.' + #13#10 +
             'You can install it manually from https://aka.ms/vs/17/release/vc_redist.x64.exe' + #13#10 +
             'Continue installing Graylight anyway?',
             mbError, MB_YESNO, IDYES) = IDNO then
          Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;

{ ---------------------------------------------------------------------------
  Ciscenje per-user "Open with" kesa pri deinstalaciji.
  Windows u HKCU kesira kandidate nezavisno od HKLM registracije; uninstaller
  po difoltu brise samo ono sto je sam upisao, pa bi bez ovoga u listi ostala
  mrtva stavka. Cisti se samo nalog koji pokrece deinstalaciju - kes drugih
  korisnickih naloga nije dostupan.
  --------------------------------------------------------------------------- }
const
  FileExtsKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\';

procedure CleanExplorerCacheForExt(const Ext: String);
var
  Key, Data, ProgId: String;
  Names: TArrayOfString;
  I: Integer;
begin
  { OpenWithList - MRU vrijednosti (a, b, c...) cija je vrijednost ime exe-a }
  Key := FileExtsKey + Ext + '\OpenWithList';
  if RegGetValueNames(HKCU, Key, Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if RegQueryStringValue(HKCU, Key, Names[I], Data) and
         (CompareText(Data, '{#MyAppExeName}') = 0) then
        RegDeleteValue(HKCU, Key, Names[I]);

  { OpenWithProgids - vrijednost sa imenom naseg ProgID-a }
  RegDeleteValue(HKCU, FileExtsKey + Ext + '\OpenWithProgids', '{#MyProgId}');

  { UserChoice - samo ako je bas Graylight bio default; tudji izbor se ne dira }
  Key := FileExtsKey + Ext + '\UserChoice';
  if RegQueryStringValue(HKCU, Key, 'ProgId', ProgId) and
     (Pos('graylight', Lowercase(ProgId)) = 1) then
    RegDeleteKeyIncludingSubkeys(HKCU, Key);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    CleanExplorerCacheForExt('.jpg');
    CleanExplorerCacheForExt('.jpeg');
    CleanExplorerCacheForExt('.jpe');
    CleanExplorerCacheForExt('.jfif');
    CleanExplorerCacheForExt('.mpo');
    CleanExplorerCacheForExt('.png');
    CleanExplorerCacheForExt('.apng');
    CleanExplorerCacheForExt('.bmp');
    CleanExplorerCacheForExt('.dib');
    CleanExplorerCacheForExt('.gif');
    CleanExplorerCacheForExt('.tif');
    CleanExplorerCacheForExt('.tiff');
    CleanExplorerCacheForExt('.webp');
    CleanExplorerCacheForExt('.ico');
    CleanExplorerCacheForExt('.psd');
    CleanExplorerCacheForExt('.psb');
    CleanExplorerCacheForExt('.jxr');
    CleanExplorerCacheForExt('.wdp');
    CleanExplorerCacheForExt('.dds');
    CleanExplorerCacheForExt('.tga');
    CleanExplorerCacheForExt('.heic');
    CleanExplorerCacheForExt('.heif');
    CleanExplorerCacheForExt('.hif');
    CleanExplorerCacheForExt('.avif');
    CleanExplorerCacheForExt('.jxl');
    CleanExplorerCacheForExt('.nef');
    CleanExplorerCacheForExt('.nrw');
    CleanExplorerCacheForExt('.dng');
    CleanExplorerCacheForExt('.raf');
    CleanExplorerCacheForExt('.cr2');
    CleanExplorerCacheForExt('.arw');
    CleanExplorerCacheForExt('.sr2');
    CleanExplorerCacheForExt('.srf');
    CleanExplorerCacheForExt('.pef');
    CleanExplorerCacheForExt('.srw');
    CleanExplorerCacheForExt('.3fr');
    CleanExplorerCacheForExt('.fff');
    CleanExplorerCacheForExt('.iiq');
    CleanExplorerCacheForExt('.mos');
    CleanExplorerCacheForExt('.mef');
    CleanExplorerCacheForExt('.erf');
    CleanExplorerCacheForExt('.dcr');
    CleanExplorerCacheForExt('.kdc');
    CleanExplorerCacheForExt('.orf');
    CleanExplorerCacheForExt('.rw2');
    CleanExplorerCacheForExt('.rwl');
    CleanExplorerCacheForExt('.cr3');
    CleanExplorerCacheForExt('.crw');
    CleanExplorerCacheForExt('.mrw');
    CleanExplorerCacheForExt('.ori');
  end;
end;
