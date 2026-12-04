# Graylight: tehničke bilješke

Kako je Graylight napravljen i zašto: slojevi, render petlja, keševi i formati. Za korišćenje programa vidi
[uputstvo](manual/README.md), a za build [README](../README.md).

## O projektu

Ovo je kompletno refaktorisana i iznova napisana verzija starog projekta koji sam
napravio prije nekoliko godina. Ideja je od početka bila ista: brz, minimalan
preglednik bez ijedne suvišne funkcije, izgrađen direktno na DirectX-u - još je
originalna verzija koristila Direct3D 12, upravo zbog najboljih mogućih
performansi. Ta osnova je zadržana; iz temelja je redizajnirano *kako* se ona
koristi: upravljanje GPU resursima bez ijednog CPU-GPU stall-a, render petlja
koja radi samo kad ima šta da se crta, i dekodiranje prebačeno na WIC.

Vodeći princip: otvaranje slike i listanje foldera treba da budu ograničeni
brzinom diska i kodeka - ne arhitekturom aplikacije. Sve odluke ispod su
podređene tome.

## Zavisnosti

Potrebno: Windows 10/11 (x64), .NET 10 SDK, GPU sa D3D12 podrškom
(feature level 11_0 — rade i stariji Kepler/Haswell/GCN 1.0; bez ijednog
hardverskog D3D12 adaptera aplikacija pada na WARP softverski rasterizer, spor
ali funkcionalan). Zavisnosti su Vortice.Windows paketi (Direct3D12, DXGI,
D3DCompiler, DirectComposition, Direct2D1 - u njemu žive WIC omotači),
`Sdcb.LibRaw.runtime.win64` (LibRaw native binarke
za RAW formate — `raw_r.dll` i prateće dll-ove build sam kopira pored exe-a) i
`Imazen.WebP.NativeRuntime.win-x64` (libwebp native binarke za WebP —
`libwebp.dll` i `libwebpdemux.dll`), sve se povlači sa NuGet-a. Build očekuje `app.ico` i `app.manifest` pored
`Graylight.Desktop.csproj`.

## Prozor

Pri startu je prozor maksimizovan i potpuno bez klasičnog okvira — slika je
prostrta preko cijele površine (na Windows 11 sa nativnim zaobljenim uglovima
i DWM sjenkom), a sav UI su dva overlaya koja se
sama sklanjaju: naslovna traka na vrhu i traka thumbnailova na dnu. Obje se
pojave čim miš kroči na njihovu površinu (i kad prozor nije fokusiran),
identičnom fade animacijom; traka thumbnailova se pokaže i sama pri navigaciji
strelicama i stoji ~2 sekunde. Slika se prikazuje **1:1 ako u cijelosti staje
u prozor, inače fit** — male slike se nikad ne razvlače nasilno. Ista politika
važi i pri listanju. Prozor se pojavljuje odmah: prva slika se dekodira
asinhrono, paralelno sa inicijalizacijom GPU-a, i iskače čim je gotova — bitno
kod fajlova od više stotina megabajta. Dok se slika učitava, na ekranu ostaje
prethodna; ako učitavanje potraje duže od 200 ms, nju zamijeni thumbnail nove
slike, zamućen Gaussovim filterom i razvučen preko cijelog prozora, sa
spinnerom, koji se pretopi u sliku kad ona stigne. Fajl koji se brzo otvara to nikad ne pokaže. Fajl koji
se ne može dekodirati ne
prekida listanje: na mjestu slike stoji poruka sa imenom fajla, a ostatak
foldera ostaje dostupan kroz traku thumbnailova.

## Registracija

Registracija u Explorerov "Open with" meni (HKCU, bez administratorskih prava):

    Graylight.exe --register      # asocijacije + ikonica tipa fajla
    Graylight.exe --unregister

Napomena: registracija pamti apsolutnu putanju exe-a - poslije premještanja
aplikacije ponovo pokrenuti.

## Native AOT publish

Distribuciona binarka se pravi Native AOT kompajliranjem — jedan nativni exe,
bez JIT-a i bez potrebe za instaliranim .NET runtime-om, sa trenutnim startom:

    dotnet publish src/Graylight.Desktop -c Release -r win-x64

Izlaz: `src/Graylight.Desktop/bin/Release/net10.0-windows/win-x64/publish/` —
`Graylight.exe` plus LibRaw i libwebp native dll-ovi. Za publish je potreban MSVC linker
(Visual Studio ili Build Tools sa **"Desktop development with C++"**
workload-om); obična `dotnet build` / F5 petlja i dalje radi na CoreCLR-u i ne
traži ništa od toga — AOT se dešava isključivo pri publish-u. `app.manifest`
(PerMonitorV2 DPI), ikonica i version info se ugrađuju i u AOT exe. Prvi
publish je spor (kompajlira se i runtime); naredni su brži.

## Arhitektura

Kod je podijeljen na slojeve, svaki u svom projektu, i zavisnosti idu samo
naniže kroz ovu tabelu:

| Projekat | Šta drži |
|---|---|
| `src/Graylight.Domain` | Čista pravila bez stanja i bez diska: čitači EXIF orijentacije, rotacija piksela, prepoznavanje WebP kontejnera |
| `src/Graylight.Application` | Stanje jednog pregleda: navigacija kroz folder i zum/pan, plus portovi kroz koje se dolazi do mašine |
| `src/Graylight.Infrastructure` | Spoljni svijet: WIC, LibRaw i libwebp dekoderi, listanje foldera, registry |
| `src/Graylight.Desktop` | Win32 prozor, Direct3D 12 renderer, keševi tekstura i start aplikacije (`Graylight.exe`) |
| `tests` | Test projekat za svaki sloj, sa istim folderima kao kod koji provjerava, plus `Graylight.ArchitectureTests` |

    src/
    ├── Graylight.Domain/
    │   ├── Colour/        IccProfile, IccCurve, Srgb, ColourMatrix, SrgbTransform, DisplayTransform,
    │   │                  ExifColourSpace
    │   ├── Formats/       WebpContainer, GifContainer, ApngContainer, PngChunks, FrameCanvas,
    │   │                  PsdContainer, PsdPixels, PackBits, TgaContainer, TgaPixels, TgaRuns,
    │   │                  TiffDirectory, JpegExif
    │   ├── Orientation/   ContainerOrientation, TiffOrientation, Cr3Orientation, JpegOrientation,
    │   │                  PreviewOrientation, PixelOrientation
    │   └── Pixels/        BgraRows, BgraBlur, PixelShrink, SolidBgra
    ├── Graylight.Application/
    │   ├── Navigation/    ImageNavigator
    │   ├── Loading/       PrefetchTurns
    │   ├── Viewing/       ZoomPan, EaseOut, LaunchAnimation, RectangleAnimation,
    │   │                  TaskbarAnimation, WindowAnimations (koja teče i gdje se
    │   │                  scena crta)
    │   └── Ports/         IImageFolder
    ├── Graylight.Infrastructure/
    │   ├── Decoding/      ImageDecoder (svoj dekoder po ekstenziji: RAW, WebP, PSD, TGA; inače WIC),
    │   │   │              BgraDestinationProvider, WicDecoder, WicCodecs, RawDecoder, WebpDecoder,
    │   │   │              PsdDecoder, TgaDecoder, ImageFile (jedan način otvaranja fajla slike),
    │   │   │              SrgbConversion, RowBands, DecodedPixels
    │   │   ├── Animations/  Animation, IFrameSource, CanvasFrames, AnimatedGif, GifFramePixels,
    │   │   │                AnimatedPng, WebpFrames
    │   │   └── Native/      LibRawNative, LibWebpNative (P/Invoke ka nativnim bibliotekama)
    │   ├── Files/         ImageFolder
    │   └── Shell/         FileAssociations (HKCU registry), RecycleBin
    └── Graylight.Desktop/
        ├── Graphics/      GraphicsDevice (uređaj i život jednog frejma), Presentation (swap chain i
        │                  DirectComposition), GpuProgress (fence i odloženo oslobađanje), FrameCopy
        │                  (kadar pročitan nazad sa GPU-a),
        │                  QuadPipeline, Shaders, MipGenerator, FrameConstants, MonitorConstants,
        │                  PreparedMonitor, SrvHeap, StagingTexture, LazyTexture, UploadBuffer,
        │                  UploadHeap, Vertex, ViewConstants
        ├── Loading/       ImageLoader (raspored učitavanja), StagedDecoder (fajl u piksele za
        │                  upload), LoadedImage, GpuImage, PrefetchCache
        ├── Rendering/     Scene (šta se crta i kojim redom), ImageRenderer (glavna slika),
        │                  AnimationPlayer, MonitorColour
        ├── Overlay/       TopBar, Menu, OverlayFonts, ThumbnailStrip, LoadingPlaceholder, Spinner, FailureNotice,
        │                  OpenPrompt, Label, EdgeShade, OverlayFade (sve što se crta preko slike)
        ├── Thumbnails/    ThumbnailCache, DecodedThumbnail, CachedThumbnail
        ├── Windowing/     ViewerWindow (prozor i poruke), MaximizeAndRestore (put u maksimizovano
        │                  stanje i iz njega), MinimizeAndReturn (put do taskbara i nazad),
        │                  FullMonitorMaximize, FrozenResize, ResizeGesture, DragRestore,
        │                  TaskbarPicture, Stage
        ├── Platform/      NativeMethods (Win32 interop), OpenFileDialog, Monitors, MonitorProfile,
        │                  TextBitmap, ShareSheet (sistemski prozor za dijeljenje), SharedFile,
        │                  DataRequestedHandler, OneItemList, RuntimeObject (Windows Runtime
        │                  pozvan ručno)
        └── Viewer.cs (petlja crtanja) / ViewerInput.cs (miš i tastatura) / Program.cs

Folderi u `Desktop` zavise jedan od drugog samo u jednom smjeru. `Graphics` i
`Platform` ne znaju ni za koga. `Windowing` zna samo za `Platform`, a `Loading`
i `Thumbnails` samo za `Graphics`. `Overlay` crta kroz `Graphics` i `Platform`
i uzima sličice iz `Thumbnails`, a `Rendering` sastavlja `Loading` i `Overlay`.
Ovaj smjer čuva `DesktopFolderTests`: čita iz kompajliranog koda šta koji
folder koristi, pa ga ne može zaobići ni puno ime tipa ni klasa iz namespace-a
iznad.

`tests/Graylight.ArchitectureTests` provjerava da slojevi zavise jedan od drugog
samo ovim redom i da jedino `Desktop` dira Direct3D. Jedno svjesno odstupanje
od stroge slojevitosti: renderer zove dekodere direktno, bez porta između, jer
je dekodiranje pravo u mapiranu GPU memoriju jezgro brzine aplikacije.

Svaka klasa ima jedan posao, a veće cjeline su sastavljene od manjih:
`Viewer` vodi petlju, miš i tastaturu prevodi `ViewerInput`, a šta se crta drži `Scene`; `ImageRenderer`
drži prikaz slike, a učitavanje prepušta `ImageLoader`-u, keš susjednih slika
`PrefetchCache`-u i reprodukciju `AnimationPlayer`-u; `ViewerWindow` rutira
poruke, a pravilo maksimizovanja, promjenu veličine i povlačenje iz
maksimizovanog stanja prepušta klasama pored sebe, u `Windowing`. Interfejs postoji samo
tamo gdje ga smjer zavisnosti traži (`IImageFolder`).

Testovi se pokreću sa `dotnet test`. Oni u `Graylight.Desktop.UnitTests` označeni
sa `Category=Gpu` prave pravi Direct3D 12 uređaj nad skrivenim prozorom i čitaju
nacrtane piksele nazad iz back buffera; na mašini bez toga preskaču se sa
`dotnet test --filter "Category!=Gpu"`. Testovi prozora šalju prave Windows
poruke pravom, nikad prikazanom prozoru.

Cijeli prikaz je jedan shader par i jedan quad: glavna slika, thumbnailovi i
UI pravougaonici (hover dugmadi, okvir selekcije) crtaju se istim
pipeline-om. `TintColor.a` bira teksturni ili solid mod, a `Opacity` je
zajednički množilac kojim obje trake blijede kao jedna ploha. Pozadina traka
nije pravougaonik nego sjenka (`EdgeShade`): najtamnija uz ivicu prozora, pa se
blago gubi do dvostruke visine trake, tako da kontrole imaju kontrast, a preko
slike nema linije na mjestu gdje traka prestaje. Tekst ide istim
putem: `TextBitmap` ga jednom nacrta kroz GDI u piksele, a `Label` ih drži kao
teksturu. Tako nastaju poruka o fajlu koji se ne otvara i simboli dugmadi
naslovne trake, koji su glifovi Windowsovog fonta sa ikonama: minimize,
maximize i X u istih 10 px u kojima ih crta i sam sistem, a meni, rotacija,
brisanje i dijeljenje u 16 px, za koliko su ostali simboli tog fonta crtani.
Sve te mjere važe za Windows skaliranje od 100 %. Aplikacija Windowsu kaže da
skaliranje prati sama (PerMonitorV2), pa je sama i množi: `InterfaceScale`
drži faktor monitora na kojem je prozor (`GetDpiForWindow`, 96 DPI je 100 %),
a gornja traka, traka thumbnailova i sami thumbnailovi računaju svoje mjere
iz njega, zaokružene na cijele piksele. Na 150 % traka je visoka 51 piksel,
a thumbnail 83. Kad prozor pređe na monitor sa drugim skaliranjem, `Scene`
pravi trake iznova: simboli se crtaju, a thumbnailovi dekodiraju u novoj
veličini, da ništa ne bude razvučeno. Slika se ne skalira; 1:1 je i dalje
jedan teksel na jedan piksel ekrana.
Prozor za dijeljenje pripada Windows Runtime-u. Microsoftova projekcija tih
klasa za .NET je oko 25 MB, deset puta više od cijele aplikacije, pa se
Windows Runtime ovdje zove ručno, kao iz C-a: `RuntimeObject` zove metodu
objekta po njenom mjestu u tabeli metoda, `SharedFile` nalazi fajl i stavlja
ga u paket za dijeljenje, `OneItemList` je lista od jedne stavke kakvu Windows
Runtime čita (`IIterable` i `IIterator`, sa svojom tabelom metoda i brojačem
referenci), `ShareSheet` otvara prozor, a `DataRequestedHandler` je objekat
koji sistem pozove kad prozor zatraži podatke.
Mjesta metoda i identifikatori interfejsa prepisani su iz zaglavlja Windows
SDK-a. Testovi ono što aplikacija preda čitaju nazad kroz Microsoftovu
projekciju, koju nosi samo test projekat.
Konstante svakog quada upisuju se redom u bafer frejma, pa nijedna klasa ne
vodi računa o tome koji joj slot pripada.

Ljuska prozora je čisti Win32: `ViewerWindow` registruje window klasu i vodi
vlastiti WndProc preko `UnmanagedCallersOnly` function pointera, a render
petlja sama prazni message queue (`PeekMessage`). Nema UI frameworka između
aplikacije i sistema — dijalozi su `MessageBoxW` i `GetOpenFileNameW`, DPI
(PerMonitorV2) dolazi iz `app.manifest`-a. Cijeli interop (Win32, LibRaw i
libwebp) je `[LibraryImport]`, čiji se marshaling generiše pri kompajliranju, pa je
aplikacija spremna za Native AOT.

Prozor se ponaša kao pravi sistemski uprkos tome što okvira nema:
`WS_THICKFRAME` (vidljivi okvir uklonjen u `WM_NCCALCSIZE`) donosi resize
ivicama/ćoškovima sa nativnim kursorima, Snap Layouts na povlačenje ka vrhu,
bočni snap i Win+strelice; drag-restore iz maksimizovanog stanja je
implementiran ručno (borderless prozoru ga sistem ne daje). Izlazak iz
maksimizovanog stanja DWM ne animira, jer prozor tada pokriva cijeli monitor,
a ulazak animira tako da prozor dobije novu veličinu prije frejma za nju, pa se
na 120 Hz u velikom prozoru na tren vidi stari frejm; zato obje animacije crta
aplikacija. Pri maksimizovanju (komandom: dvoklik na traku, dugme, sistemski
meni, Win+↑) aplikacija prvo prikaže frejm za prozor preko monitora, sa scenom
tamo gdje je prozor bio i ničim oko nje, prozor zatim stane preko monitora, a
scena u njemu izraste do pune veličine. Maksimizovanje povlačenjem na vrh
ekrana i dalje animira DWM. Pri povratku prozor ostaje preko monitora dok se
scena u njemu skuplja do pravougaonika vraćenog prozora, pa se tek onda
geometrija stvarno promijeni. U oba pravca pravougaonik prozora i frejm za
njega stižu na ekran odvojeno, i nijednim redoslijedom ni razmakom ne stižu
svaki put u istoj kompoziciji: ili se novi frejm na tren vidi u starom prozoru,
ili stari u novom. Zato se prozor mijenja dok u njemu nema slike. Aplikacija
ima i drugi prozor, `Stage`: pokriva sve monitore, ne pomjera se, sam ne
prikazuje ništa i na ekranu je samo dok primopredaja traje. `Presentation`
svoj kompozicioni visual jednim `Commit`-om premješta iz prozora u `Stage` i
nazad, a frejm za promijenjeni prozor pomjera (`SetMatrixTransform` na swap
chainu, koji stiže na ekran zajedno sa frejmom) za onoliko za koliko će se ugao
prozora pomjeriti. Nijedan od ta tri koraka ne mijenja ono što je na ekranu, pa
je svejedno kad koji stigne; čeka se samo da `Stage` bude na ekranu prije nego
što slika pređe u njega, i da promijenjeni prozor bude na ekranu prije nego što
se slika u njega vrati. Slika sve vrijeme ide istim putem do ekrana, pa su joj
boje iste i na HDR ekranu, što slika ekrana uzeta kroz GDI nije mogla.
Povratak zatražen dok scena još raste preuzima je tamo dokle je stigla. Pri
minimizovanju se
scena skuplja ka sredini donje ivice i blijedi, a prozor se minimizuje kad od
nje ne ostane ništa. Povratak iz taskbara je isto to unazad: prozor je odmah
tu, prazan kao njegov posljednji frejm, a scena u njemu raste od donje ivice i
pojavljuje se; DWM-ove tranzicije su za to vrijeme isključene. Naslov
(`WS_CAPTION`) se prije tog minimizovanja ne vraća na prozor: Windows bi
maksimizovan prozor sa naslovom odmah pomjerio na radnu površinu, a ta
promjena veličine prozoru izgleda kao njegov povratak. Pošto DWM za
minimizovan prozor u taskbaru prikazuje ono što je prozor posljednje
prikazao, a to je prazan frejm, prozor mu javlja da sliku daje sam
(`DWMWA_FORCE_ICONIC_REPRESENTATION` i `DWMWA_HAS_ICONIC_BITMAP`):
`TaskbarPicture` drži frejm pročitan sa GPU-a prije silaska i daje ga DWM-u
umanjenog za sliku iznad dugmeta i cijelog za pogled na prozor. Interaktivni
resize mišem je *frozen-geometry* gest: OS prozor se jednom parkira na
maksimalni doseg gesta i više se ne mijenja do puštanja dugmeta — po pokretu
miša mijenja se samo sadržaj (offset + prividna veličina u prevelikom baferu,
prozor sam clip-uje), čime se DWM-ova dva asinhrona kanala (geometrija,
sadržaj) svode na jedan i resize je bez treptaja po konstrukciji, jednako
gladak za lijevu i desnu ivicu. Swap chain baferi su od starta veliki kao svi
monitori zajedno i poslije toga samo rastu, pa tranzicije gesta i
maximize/restore ne pogode `ResizeBuffers` procjep, u kojem je prozor prazan
dok novi baferi ne dobiju frejm.

Tok jednog frejma: `Update` (animacije i raspored) → `BeginFrame` → uploadi
tekstura snimljeni u frejmovu command listu → glavna slika → traka
thumbnailova → naslovna traka → `EndFrame` (Present + fence signal). Sva
dekodiranja se dešavaju na thread poolu i nikad ne dodiruju render thread.

## Zašto je brzo

Šest odluka nosi praktično sav efekat.

**1. Nula CPU–GPU stall-ova u toku rada.** Klasična zamka D3D12 aplikacija je
čekanje GPU-a poslije svakog upload-a teksture. Ovdje se uploadi (glavna slika
i thumbnailovi) snimaju direktno u frejmovu command listu — redoslijed
izvršavanja na istoj queue garantuje da je kopija gotova prije crtanja — a
upload baferi, stare teksture i SRV slotovi oslobađaju se odloženo: svaki
resurs nosi fence vrijednost i pušta se tek kad je GPU prođe. CPU čeka GPU
jedino pri resize-u i gašenju.

**2. Render na zahtjev.** Petlja crta samo dok se nešto dešava (animacija
zuma/skrola, prevlačenje, decode ili upload u toku, frejm animacije na redu);
kad se sve smiri, aplikacija spava uz ~4 ms poll. Statična slika na ekranu
znači približno 0 % CPU-a i GPU-a. Frejmovi se prezentuju bez čekanja na
vsync, a tempo drži `DwmFlush`, pa nit nikad ne visi u `Present`-u daleko od
message pumpe.

**3. Dekodiranje pravo u GPU upload memoriju.** Svi dekoderi daju 32-bitni
BGRA, a teksture su `B8G8R8A8_UNorm`, pa nema zamjene kanala. WIC i libwebp
pišu redove direktno u mapirani upload bafer na radnoj niti; između dekodera
i GPU-a ne postoji nijedan managed niz. Render nit samo snimi kopiju.

**4. Thumbnailovi bez punog dekodiranja.** Skaler zakačen direktno na WIC
frame pušta JPEG kodeku da dekodira na umanjenu rezoluciju (DCT skaliranje),
pa se 50 MP fotografija nikad ne dekodira cijela da bi se dobio thumbnail od
55 px (pri skaliranju od 100 %). Thumbnailovi se dekodiraju tačno u veličini u kojoj se crtaju, pa ih
GPU ne resampluje.

**5. Prefetch susjeda i promocija.** Dok je na ekranu slika N, u pozadini se
dekodiraju N−1 i N+1 i čuvaju kao gotove teksture (najviše 4 slike / 256 MB),
pa je pritisak na strelicu zamjena jedne teksture drugom. Slika koja napušta
ekran vraća se u isti keš, pa je i povratak trenutan. Ako zahtjev za
navigaciju stigne dok prefetch iste slike još traje, on se *promoviše*: gotov
prefetch se isporuči kao odgovor, umjesto da krene drugi decode istog fajla.
Prefetch pamti uz koju sliku je zatražen. Ako pogled ode dalje prije nego što
se za njega oslobodi nit, on odustaje i fajl se ne dekodira: dok se tipka
drži, pogled prelazi fajlove brže nego što se dekodiraju, i svaki pređeni bi
inače ostavio svoje susjede u redu, ispred slike na kojoj se pogled
zaustavi. Prefetch koji nova slika opet zatraži, ili na koji je promovisan
zahtjev, ostaje. Odjednom se dekodiraju najviše dva prefetcha, koliko slika
ima susjeda; ostali čekaju mjesto (`PrefetchTurns`), a kad se ono oslobodi,
prvi ide fajl na koji čeka zahtjev. Dekodiranja koja rade jedno pored drugog
usporavaju se međusobno: osam demozaika odjednom traje po tri sekunde svaki,
a jedan sam oko jedne. Demozaik koji je već krenuo, a pogled je u međuvremenu
otišao dalje, prekida se: LibRaw između faza svog posla pita da li da
nastavi, a loader odgovara da slika više nikom ne treba. Tako mjesto ne drži
slika koju niko neće pogledati.

**6. Ograničen posao u stripu.** Dekodiraju se samo thumbnailovi koji su u
kadru i nekoliko ćelija oko njega, uploaduje ih se najviše 4 po frejmu, a LRU
keš drži 120 tekstura i izbacuje najdavnije crtanu kroz isti odloženi
mehanizam — opet bez stall-a.

Uz to: blending je premultiplied alpha jer DWM čita alfa kanal swap chaina i
njime miješa prozor sa desktopom iza, a kad se animacija smiri, slika se
poravna na cijele piksele, pa je 1:1 prikaz bit-perfect (bez zamućenja kad je
razlika prozor − slika neparna).

### Umanjeni prikaz: mip nivoi

Fotografija od 24 MP uklopljena u prozor ima desetak puta više teksela nego
što ekran ima piksela. Bez umanjenih kopija svaki piksel ekrana pokaže ona
četiri teksela koja slučajno pogodi, pa sitan detalj treperi pri svakom
pomjeranju, a pravilne šare prave moiré. Zato tekstura glavne slike ima mip
nivoe: niz kopija, svaka upola manja od prethodne, do jednog teksela. Sampler
bira nivo čiji su tekseli veličine piksela ekrana i linearno miješa dva
susjedna, pa piksel pokazuje prosjek onoga što pokriva.

Nivoe pravi grafička kartica, a ne procesor (`MipGenerator`): svaki se crta
iz prethodnog, u upola manju metu. Direct3D 12 nema gotov poziv za to. Na
procesoru se ne može raditi bez gubitka onoga iz tačke 3: pikseli slike
postoje samo u upload memoriji, koja se ne smije čitati. Shader usrednjava po
dva puta dva teksela i pri tome boje važe prema alfi, jer tekstura drži pravu
(ne premultiplied) alfu: providan teksel nema boju koju bi dao.

Cijena, izmjerena za sliku od 24 MP: render nit snimi frejm za isto vrijeme
kao prije (oko 0,4 ms), kartica završi upload za oko 8 ms umjesto 6, a
tekstura zauzima trećinu više video memorije. Keš unaprijed učitanih slika to
računa, pa u 256 MB i dalje staju dvije takve fotografije.

Ograničenja:

- Animacije nemaju mip nivoe: njihova tekstura se puni iznova za svaki frejm.
- Sličice u traci ih nemaju jer se crtaju u veličini u kojoj su dekodirane.
- Prosjek se računa nad vrijednostima kakve su u fajlu (gama prostor), ne u
  linearnom svjetlu, pa sitan detalj jakog kontrasta u umanjenom prikazu
  ispadne malo tamniji nego što bi trebalo.
- Na razmjeri između dva nivoa slika je mrvicu mekša od idealne, što je
  cijena za to da ne treperi. Ako se pokaže premekom, sampler može dobiti
  mali negativan LOD pomak.

## Podržani formati

PNG, JPEG, BMP, GIF, TIFF, ICO, WebP, JPEG XR (`.jxr`, `.wdp`), DDS, TGA te
Photoshop PSD i PSB — uvijek. JPEG se otvara i pod imenima `.jpe` i `.jfif`,
BMP i kao `.dib`, a PNG i kao `.apng`. `.mpo` je JPEG iz aparata koji u jednom fajlu nosi više
slika (na primjer 3D par); prikazuje se prva. Od DDS-a se otvaraju samo
blok-kompresovane varijante DXT1 do DXT5, jer WIC druge ne čita.

Tri formata zavise od Windows kodek ekstenzija i nude se samo ako su na
mašini:

- HEIC/HEIF, uključujući `.hif` kako ga zovu aparati: "HEIF Image
  Extensions", a za HEVC-kodiran HEIC dodatno i HEVC kodek.
- AVIF: ista HEIF ekstenzija plus "AV1 Video Extension". Pošto prisustvo
  kontejnera ne govori ništa o AV1 kodeku, pri startu se dekodira jedan mali
  AVIF i format se nudi samo ako to uspije.
- JPEG XL: "JPEG XL Image Extension".

Detekcija je runtime: ekstenzije se pojavljuju u navigaciji i dijalogu samo
kad stvarno rade, pa nema tihih promašaja.

### Profili boja (ICC)

Slike držimo kao sRGB. Slika koja nosi profil drugog RGB prostora (Adobe RGB,
ProPhoto, Display P3) pretvara se u sRGB pri dekodiranju; bez toga bi
izgledala isprano. Od sRGB-a do monitora vodi zaseban korak, opisan u
odjeljku „Profil monitora". Dijelovi:

- `IccProfile` (Domain) kaže da li profil uopšte treba pretvarati. Većina
  slika sa profilom nosi sam sRGB, i njih ne diramo: sRGB se prepoznaje po
  tri primara i po krivoj. Takva slika ide istim putem kao slika bez profila
  i njeni pikseli ostaju tačno oni iz fajla.
- `SrgbTransform` (Domain) pretvara piksele vlastitim računom, onako kako
  profil propisuje: svaka vrijednost prolazi kroz krivu profila u linearno
  svjetlo (`IccCurve`), tri kanala se miješaju matricom koja primare profila
  prevodi u primare sRGB-a, a rezultat se sRGB krivom vraća u bajt. Boja koju
  sRGB ne može prikazati odsijeca se na njegovoj ivici, kanal po kanal.
- `SrgbConversion` (Infrastructure) je pretvaranje za jednu sliku: dijeli je
  na trake od 128 redova i pretvara ih paralelno. Slika se zato prvo dekodira
  u vlastitu memoriju, jer pretvaranje čita piksele, a GPU upload memorija je
  samo za pisanje.

Vlastiti račun radi za profile opisane primarima i krivom, što su gotovo svi
radni RGB prostori. Profil opisan tabelama, ili krivom koju ne čitamo,
pretvara WIC. WIC je bio i prvi izbor za sve, ali se pokazao netačnim: kod
tamnih, jako zasićenih boja kanal koji treba biti nula vraća kao 26. Naš
račun se sa LittleCMS-om i sa ručnom aritmetikom slaže unutar jednog nivoa
na svakom pikselu probne slike, sa prosječnom razlikom 0,03 nivoa.

Izmjereno na JPEG-u od 24 MP (8 logičkih procesora): bez profila ili sa sRGB
profilom 51 do 58 ms, sa Adobe RGB profilom 71 do 115 ms. Samo pretvaranje je
oko 85 ms na jednoj niti, a oko 25 ms paralelno.

Pretvaraju se pune slike, sličice u traci, frejmovi animiranog PNG-a i
JPEG previewi iz RAW fajlova. Odakle profil dolazi:

- Iz fajla, za sve što dekodira WIC (JPEG, TIFF, PNG, JPEG XR, HEIC).
- Iz Photoshop fajla: resurs 1039. Isti profil se primjenjuje i na mali JPEG
  iz kog se pravi sličica, jer je on u prostoru boja dokumenta, a nema svoj
  profil.
- Iz WebP-a: `ICCP` chunk, koji format stavlja odmah iza prvog chunka.
- Bez profila, za JPEG iz aparata podešenog na Adobe RGB. Takav aparat ne
  ugrađuje profil: u EXIF upiše da prostor boja „nije naveden", a u zaseban
  direktorijum oznaku `R03`. `ExifColourSpace` nađe tu oznaku, a
  `SrgbTransform.AdobeRgb` zna primare i krivu Adobe RGB-a. Profil u fajlu,
  kad postoji, uvijek ima prednost nad oznakom. JPEG čiji EXIF direktno kaže
  Adobe RGB (`ColorSpace` = 2) pokriva WIC, koji mu sam dodijeli profil.

Ograničenja:

- Slika se prvo svodi na sRGB, pa tek onda na monitor. Boje izvan sRGB-a
  zato ostaju odsječene i na monitoru širokog gamuta koji bi ih mogao
  prikazati.
- Boje izvan sRGB-a se odsijecaju, bez ikakvog prilagođavanja gamuta.
- CMYK i sivi profili se ne primjenjuju; takve slike se prikazuju kao prije.
- Frejmovi animiranog WebP-a se prikazuju sa bojama iz fajla; profil se
  primjenjuje samo na mirne WebP slike.
- Photoshop fajl sa profilom se, za razliku od ostalih, dekodira cijeli u
  memoriju prije pretvaranja, pa veliki PSB sa Adobe RGB profilom traži
  onoliko memorije koliko ima piksela. 16-bitni fajl se pretvara poslije
  svođenja na 8 bita.
- Oznaka `R03` se čita samo iz JPEG-a, ne i iz TIFF-a.
- Od kriva zadatih formulom čitaju se tri vrste (obična potencija i dvije
  koje koristi sRGB); profil sa nekom drugom ide kroz WIC, sa njegovom
  netačnošću.
- Profil koji ni mi ni WIC ne možemo upotrijebiti ne obara sliku: prikaže se
  sa bojama iz fajla.

### Profil monitora

Monitor svaku vrijednost pretvara u svjetlo po svojim primarima i svojoj
krivoj. Na monitoru čiji su primari širi od sRGB-a slika poslata bez izmjene
izgleda zasićenije nego što jeste. Zato se, kad Windows za monitor vodi
profil koji nije sRGB, svaka boja koja se crta pretvara u vrijednosti koje
taj monitor treba da bi je prikazao. Dijelovi:

- `MonitorProfile` (Platform) čita profil koji Windows vodi za monitor
  (`GetICMProfile` nad kontekstom uređaja otvorenim baš za taj monitor;
  kontekst prozora bi odgovorio za primarni monitor).
- `DisplayTransform` (Domain) iz profila izračuna brojeve: matricu koja
  primare sRGB-a prevodi u primare monitora, i svaku od tri krive monitora
  unazad, kao 256 tačaka. Tačke su raspoređene po kubnom korijenu svjetla,
  pa su najgušće u tamnom, gdje su krive najstrmije; čitana između dvije
  najbliže, kriva odstupa manje od stotog dijela jednog 8-bitnog nivoa.
- Pixel shader `PSForMonitor` radi račun za svaki piksel: sRGB krivom u
  linearno svjetlo, matricom u primare monitora, odsijecanje na ono što
  monitor može prikazati, pa krivom monitora unazad, između dvije najbliže
  tačke.

Pretvara se sve što se crta: slika, sličice i interfejs. Radi se na kartici,
a ne pri dekodiranju, jer je monitor osobina prikaza, a ne slike. Teksture i
keš ostaju sRGB, pa prelazak prozora na drugi monitor mijenja samo konstante
shadera. Aplikacija u svakom prolazu petlje pita na kom je monitoru veći dio
prozora, i kad se on promijeni čita njegov profil.

Za sRGB monitor ništa od ovoga ne ulazi u frejm: crta se istim shaderom kao
prije i pikseli na ekranu su tačno oni iz teksture. Shader za monitor se
prevodi tek kad ga neki monitor zatreba. Čitanje profila (3 do 15 ms) i to
prvo prevođenje (oko 160 ms) rade se na pozadinskoj niti, pa prozor na njih
ne čeka; na monitoru koji nije sRGB prvi frejmovi zato mogu izaći bez
pretvaranja.

Kad Windows sam upravlja bojama monitora (HDR, ili automatsko upravljanje
bojama u Windowsu 11), programu ne daje profil monitora. Pikseli su tada za
program sRGB, a ostalo radi Windows, pa nema dvostrukog pretvaranja. To je
ponašanje opisano u Microsoftovoj dokumentaciji; na takvom monitoru nije
isprobano.

Račun se sa LittleCMS-om slaže unutar jednog nivoa za tri profila monitora:
Adobe RGB (kriva je obična potencija), Display P3 (sRGB kriva zadata
formulom) i `SurfaceVivid.icm` iz Windowsa (kriva zadata tabelom od 1024
vrijednosti). Shader je provjeren GPU testovima na istim brojevima, i još za
monitor uži od sRGB-a i za monitor sa različitom krivom po kanalu.

Ograničenja:

- Profil monitora opisan tabelama, bez primara i kriva, ne primjenjuje se;
  boje se tada crtaju kao na sRGB monitoru.
- Profil promijenjen u Windowsu dok prozor stoji na istom monitoru ne
  primijeti se do prelaska na drugi monitor ili ponovnog pokretanja.
- Boja koju monitor ne može prikazati odsijeca se kanal po kanal.
- Nije isprobano na stvarnom monitoru širokog gamuta: monitori na kojima je
  ovo razvijano prijavljuju sRGB.

### Orijentacija (JPEG, TIFF)

Aparat i telefon sliku zapisuju onako kako leži senzor, a u fajl upišu kako
je uređaj držan: EXIF orijentaciju, broj od 1 do 8. WIC to ne primjenjuje, pa
bi portretni snimak ležao na boku. `WicDecoder` zato pročita orijentaciju
istim čitačima koje koristi RAW (`JpegOrientation` iz početka JPEG-a,
`TiffOrientation` iz IFD0) i sliku uspravi.

Slika koju ne treba okretati ide starim putem, pravo u GPU memoriju. Ona koju
treba dekodira se u vlastitu memoriju, pa je `PixelOrientation` red po red
upisuje okrenutu u odredište, paralelno po trakama od 128 redova. Sličica se
okreće poslije isijecanja kvadrata, što je isto kao da je okrenuta cijela
slika, uz djelić posla. Kad slika ima i profil boja, prvo se pretvore boje,
pa se okrene.

WIC ima vlastiti rotator, ali je izmjeren kao neupotrebljiv: bez keširanja
slika od 24 MP ne završi ni za deset minuta, a sa keširanjem dodaje 175 ms.
Naše okretanje dodaje oko 45 ms: položen JPEG od 24 MP traje 44 do 56 ms,
uspravljen za četvrtinu kruga 84 do 103 ms, a okrenut naglavačke 48 do 60 ms.
Rezultat je za svih osam orijentacija, u JPEG-u i TIFF-u, identičan onome što
daje Pillow.

Ograničenja: orijentacija se čita samo za JPEG i TIFF, ne i iz EXIF bloka
PNG-a ili WebP-a. U JPEG-u se traži u prvih 128 KB fajla.

### Photoshop (PSD, PSB)

Photoshop fajl se prikazuje preko spojene slike koju Photoshop upisuje na
kraj fajla; slojevi se ne čitaju. Dekoder je vlastiti, bez biblioteke.
`PsdContainer` čita zaglavlje i preskače tri sekcije ispred slike, a
`PsdDecoder` čita kanale. Fajl drži svaki kanal zasebno, cijeli jedan iza
drugog, pa se svaki kanal boje čita kroz svoj stream: svi idu kroz fajl
redom, redovi izlaze isprepleteni pravo u GPU memoriju, a u memoriji je u
svakom trenutku samo po jedan red svakog kanala, bez obzira na veličinu fajla.

Podržano: RGB, grayscale (i duotone, preko svoje jedne ploče) i CMYK, 8 i 16
bita po kanalu, nepakovano ili PackBits, PSD i PSB. Thumbnail u traci se
pravi iz malog JPEG-a koji Photoshop čuva u fajlu, pa se veliki fajlovi za
traku ne dekodiraju cijeli. Ograničenja:

- Fajl sačuvan bez "Maximize Compatibility" nema pravu spojenu sliku, pa se
  ne prikazuje kako izgleda u Photoshopu.
- Providnost se ne čita: slika je uvijek neprovidna, a providni dijelovi su
  na bijeloj podlozi kako ih je Photoshop spojio.
- CMYK se pretvara bez ICC profila, pa su boje približne. Spot kanali se ne
  prikazuju: fajl čija je slika samo na spot bojama izgleda prazno.
- 32-bitni (float), Lab, indeksirani i bitmap fajlovi se ne otvaraju.

### TGA

WIC nema dekoder za TGA (Truevision Targa), pa je dekoder vlastiti, bez
biblioteke. Format nema potpis, pa se fajl prepoznaje po ekstenziji i po tome
da li 18 bajtova zaglavlja imaju smisla. `TgaContainer` čita zaglavlje i
paletu, `TgaRuns` raspakuje RLE pakete, a `TgaPixels` pretvara red u BGRA.

Podržano: slike u boji sa 16, 24 i 32 bita po pikselu, sive sa 8 bita ili sa
8 bita i alfa kanalom, i paletne sa 8-bitnim indeksima i paletom od 16, 24
ili 32 bita; sve to nepakovano ili RLE, sa prvim redom odozdo (uobičajeno)
ili odozgo. Thumbnail se pravi iz cijele dekodirane slike. Ograničenja:

- Alfa se čita samo kad zaglavlje kaže da je piksel ima. Mnogi 32-bitni
  fajlovi ostavljaju četvrti bajt prazan, pa bi slika inače bila nevidljiva.
  Fajl koji ima pravu alfu, a u zaglavlju je ne prijavi, prikazuje se
  neprovidan. Paleta je uvijek neprovidna.
- Fajl se učitava cijeli u memoriju prije dekodiranja.
- Slike zapisane zdesna nalijevo prikazuju se u ogledalu; taj bit zaglavlja
  se ne čita jer ga praktično niko ne koristi.
- Paletne slike sa 16-bitnim indeksima se ne otvaraju.

### Animirani GIF

Animirani GIF se reprodukuje istim playerom kao animirani WebP. `Animation`
vodi takt ciklusa i pravilo o prekratkim trajanjima, a format joj daje samo
izvor frejmova (`IFrameSource`): za WebP je to libwebp (`WebpFrames`), a za GIF
i animirani PNG `CanvasFrames`, kojem format daje samo piksele svakog frejma.
Piksele svakog GIF frejma dekodira WIC, i to samo pravougaonik koji taj frejm
pokriva. Gdje taj pravougaonik leži, koliko traje i šta biva s njim poslije
čita `GifContainer` iz samog fajla, a `FrameCanvas` slaže frejmove: providni
pikseli ostavljaju ono ispod, a frejm poslije sebe ili ostaje, ili mu se
pravougaonik briše, ili se vraća ono što je bilo ispod. GIF sa jednim frejmom
i dalje ide običnim WIC putem.

### Animirani PNG (APNG)

Animirani PNG se reprodukuje istim playerom i slaže na istom platnu
(`FrameCanvas`) kao GIF. WIC od takvog fajla čita samo običnu sliku, pa
frejmove vadimo sami, ali ih ne dekodiramo sami: pikseli svakog frejma su u
fajlu kompresovani tačno kao pikseli cijelog PNG-a. `ApngContainer` zato od
frejma napravi mali samostalan PNG (zaglavlje fajla sa veličinom frejma,
paleta i ostalo što stoji ispred slike, pa kompresovani podaci tog frejma) i
taj PNG dekodira WIC. Tako rade sve dubine boja, palete i interlacing koje
WIC ionako zna, bez vlastitog PNG dekodera.

Za razliku od GIF-a, PNG frejm može imati djelimičnu providnost i sam kaže
kako se spaja sa platnom: ili se polaže preko onoga što je tamo (pravo alfa
miješanje), ili ga zamjenjuje zajedno sa providnošću. Da li je PNG animiran
piše u `acTL` chunku ispred slike, pa se za to pročita samo početak fajla,
bez obzira na veličinu. Obični PNG-ovi zato ne plaćaju ništa primjetno.

Ograničenja: animacija se vrti u krug bez obzira na broj ponavljanja upisan
u fajlu (isto kao kod GIF-a), a thumbnail u traci je obična slika fajla.
Oštećene kompresovane podatke WIC ne prijavljuje nego ih čita kao prazne
piksele, pa se takav frejm prikaže prazan umjesto da zaustavi animaciju.

### WebP

WebP se dekodira kroz bundlovan **libwebp** (`libwebp.dll` i
`libwebpdemux.dll` iz `Imazen.WebP.NativeRuntime.win-x64` paketa,
BSD-3-Clause), pa radi na svakoj mašini bez "WebP Image Extensions" kodeka.
Statične slike se dekodiraju direktno u mapiranu GPU upload memoriju, kao i
WIC put. Animirani WebP se reprodukuje u petlji: frejmovi stižu komponovani u
punoj veličini platna, pa se ista tekstura samo dopunjava na mjestu, a render
petlja se budi tek kad je sljedeći frejm na redu — animacija od 10 fps ne
tjera 60 Hz presentova. Trajanja frejma do 10 ms tretiraju se kao 100 ms, isto
kao u Chromiumu i Firefoxu. Animirani fajlovi ne ulaze u prefetch keš
(keširana tekstura bi bila jedan zamrznut frejm).

### RAW

RAW formati se dekodiraju kroz bundlovan **LibRaw** (`raw_r.dll`, thread-safe
build iz `Sdcb.LibRaw.runtime.win64` paketa):

| Proizvođač | Ekstenzije |
|------------|------------|
| Nikon | `.nef`, `.nrw` |
| Adobe i aparati koji ga pišu | `.dng` |
| Fujifilm | `.raf` |
| Canon | `.cr2`, `.cr3`, `.crw` |
| Sony | `.arw`, `.sr2`, `.srf` |
| Panasonic, Leica kompakti | `.rw2`, `.rwl` |
| Olympus / OM System | `.orf`, `.ori` |
| Pentax | `.pef` |
| Samsung | `.srw` |
| Hasselblad | `.3fr`, `.fff` |
| Phase One, Leaf, Mamiya | `.iiq`, `.mos`, `.mef` |
| Epson, Kodak, Minolta | `.erf`, `.dcr`, `.kdc`, `.mrw` |

Svaki format je otvoren bar jednim fajlom iz aparata (javni uzorci sa
raw.pixls.us; nisu u repou). Testovi u repou rade sa ručno sastavljenim
fajlovima: dokazuju da ekstenzija stiže do LibRaw-a i da se orijentacija čita
iz kontejnera. Šta su stvarni fajlovi pokazali:

- Brzim putem, preko ugrađenog previewa, idu CR2, CR3, PEF, SRW, KDC, noviji
  ORF te RW2/RWL kompakata (40–300 ms).
- Kod ARW, SR2, SRF, ERF, starijeg ORF, RW2 sa G-serije, 3FR, FFF, IIQ, MOS,
  MEF, DCR, CRW i MRW preview je manji od pola rezolucije senzora, pa ide
  demozaik: 0,4–3 s po slici. Sony ARW (preview 1616×1080) je tu najbitniji.
- Orijentacija je potvrđena na uspravnim snimcima za CR3, SRW i MEF (iz
  kontejnera) i CRW (iz EXIF bloka previewa). Za ostale formate uspravnog
  uzorka nije bilo.

Sigma `.x3f` nije na listi jer ovaj build LibRaw-a nema X3F podršku.

Politika je *preview-first*: iz RAW-a se izvuče JPEG preview koji
kamera ugrađuje (obično puna rezolucija) i dekodira kroz postojeći WIC put —
čita se samo JPEG blok, senzorski podaci se ne diraju, pa je otvaranje reda
milisekundi umjesto sekundi. Pravi demozaik (LibRaw dcraw pipeline, kamera WB
preko `cam_mul`) radi samo kao fallback kad upotrebljiv preview ne postoji.
U praksi: kamera fajlovi (NEF/NRW/RAF, in-camera DNG) praktično uvijek lete
preview putem; Adobe-konvertovani DNG zna imati samo srednji preview
(~1024 px) koji veličinski gate ispravno odbije — tada ide demozaik, sporiji
ali pošten (kod RAF-a bi bio i osjetno sporiji zbog X-Trans senzora, pa je
preview put tamo još bitniji).

EXIF orijentacija se čita iz kontejnera: gotovo svi formati su TIFF, pa se
Orientation tag čita iz IFD0 (vlastiti mini čitač, nezavisan od verzije
LibRaw-a). ORF i RW2 su TIFF u svemu osim magičnog broja u zaglavlju, pa ih
isti čitač prihvata. CR3 je ISO „kutijasti“ fajl: orijentacija je u bloku
`CMT1` Canonove `uuid` kutije unutar `moov`, a taj blok je opet mali TIFF.
RAF nije TIFF, pa se tag čita iz EXIF bloka ugrađenog JPEG-a koji
je ionako već u memoriji (`JpegOrientation` nađe APP1/Exif segment i preda ga
istom TIFF čitaču). Kad ugrađeni JPEG nema svoj EXIF blok, LibRaw mu ga pri
izvlačenju sam dodaje, sa orijentacijom koju je sam izračunao, pa isti put
pokriva i formate čiji kontejner ne čitamo. Ta orijentacija važi za podatke
senzora; neki aparati (Leaf) preview sami usprave, pa se on okreće samo ako
leži isto kao podaci senzora (`PreviewOrientation`). Demozaik put rotaciju dobija besplatno jer je LibRaw sam
primjenjuje. Napomena o bojama: preview je kamerin JPEG rendering (picture
control, izoštravanje), pa se od "sirovog" demozaika može minimalno
razlikovati — za preglednik je to poželjno, slika izgleda kao na poleđini
aparata.

LibRaw sloj je format-agnostičan (LibRaw fajl prepoznaje po sadržaju, ne po
ekstenziji), pa se dalji formati dodaju jednom ekstenzijom u
`RawDecoder.Extensions` + istom ekstenzijom u instaleru (test drži te dvije
liste usklađene) + testom.
Licenca: native binarke su LGPL-2.1-only OR CDDL-1.0 (dinamičko linkovanje,
kompatibilno sa MIT licencom projekta; zahtijevaju VC++ runtime — instaler ga
rješava preuzimanjem, portable ZIP ga nosi app-local).

## TODO

- [ ] **Mip nivoi u linearnom svjetlu** — umanjene kopije glavne slike se
  sad usrednjavaju u gama prostoru; tačno bi bilo u linearnom svjetlu
  (sRGB pogledi na teksturu pri pravljenju nivoa).
- [ ] **Boje** — profili slika se pretvaraju u sRGB, a sRGB u profil
  monitora (vidi „Profili boja" i „Profil monitora"). Ostaje: put od profila
  slike pravo do monitora, bez svođenja na sRGB, da monitor širokog gamuta
  pokaže i boje izvan sRGB-a; profili monitora opisani tabelama; promjena
  profila dok aplikacija radi; CMYK i sivi profili; profil u animiranom
  WebP-u.
- [ ] **Formati** — ostaju `.x3f` (treba LibRaw build sa X3F podrškom),
  32-bitni PSD, HDR i EXR (traže mapiranje tonova) i JPEG 2000.
- [ ] **Spori RAW formati** — gdje je ugrađeni preview mali (Sony ARW prije
  svega), slika se čeka do demozaika, a dotle stoji zamućeni thumbnail sa
  spinnerom. Bolje bi bilo odmah prikazati taj mali preview, pa ga zamijeniti
  demozaikom kad stigne.
- [ ] **Držanje tipke preko sporih RAW fajlova** — poslije puštanja tipke
  slika stiže za oko 0,8 s, koliko god fajlova da je pređeno (ARW od 10 MP,
  8 niti; to je približno jedan demozaik tog fajla). Demozaik koji više nikom
  ne treba se prekida, ali LibRaw pita samo između faza svog posla, a
  najduža, interpolacija, traje oko pola demozaika i ne može se prekinuti
  usred. Dalje bi se moglo samo bržim demozaikom.
- [ ] Windows 10 ne radi associate files u exe setup
- [ ] Sortiranje po datumu (i veličini) pored abecednog.
- [ ] Borderless fullscreen (F11) bez naslovne trake.
- [ ] **Ostatak interfejsa ne prati Windows skaliranje** — trake ga prate, a
  poruka o fajlu koji se ne otvara, prsten koji se vrti dok se slika učitava,
  pojas uz ivicu prozora za promjenu veličine i početna veličina prozora su i
  dalje u fiksnim pikselima.
- [ ] **Komande u meniju** — meni se otvara i crta, ali Open, Open folder,
  Copy, Print i Info još ništa ne rade. Meni ostaje otvoren i kad prozor
  izgubi fokus.
- [ ] **Brisanje koje ne uspije** — kad fajl ne ode u Recycle Bin (drugi
  program ga drži otvorenog, putanja je duža od 260 znakova), slika ostaje
  na ekranu i ništa se ne javlja. Trebalo bi reći zašto.
- [ ] **Rotacija koja se pamti** — dugme okreće samo prikaz. Da se okret
  sačuva, u fajl bi se upisala EXIF orijentacija: to je bez gubitka, ali
  mijenja korisnikov fajl i postoji samo za formate koji imaju EXIF (JPEG,
  TIFF, HEIC), a ni sličica u traci se sada ne okreće.
