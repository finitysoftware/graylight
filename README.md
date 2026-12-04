<p align="center">
  <img src="docs/images/graylight.png" width="112" alt="Graylight logo">
</p>

<h1 align="center">Graylight</h1>

<p align="center">
  <b>A fast, minimal image viewer for Windows.</b><br>
  Drawn with Direct3D 12 and compiled ahead of time, so pictures open as fast as the disk can read them.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%2B-0078D4?logo=windows&logoColor=white" alt="Windows 10+">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/Direct3D-12-107C10" alt="Direct3D 12">
  <img src="https://img.shields.io/badge/NativeAOT-native%20binary-2EA44F" alt="NativeAOT">
  <img src="https://img.shields.io/badge/license-MIT-E0662B" alt="MIT license">
</p>

<p align="center">
  <a href="https://finitysoftware.io">Website</a> |
  <a href="https://github.com/finitysoftware/graylight/releases">Download</a> |
  <a href="docs/manual/README.md">User manual</a> |
  <a href="#-building-from-source">Build from source</a>
</p>

---

Graylight shows one picture at a time, across the whole window, and keeps everything else out of the way until you
reach for it. There is no frame or toolbar; the top bar and the thumbnail strip appear only when the mouse comes near
them. Browsing a folder with the arrow keys is limited by the disk and the codec, not by the application. It is
developed by Finity Software.

## ✨ Why Graylight

- ⚡ **Fast.** Pictures are decoded on background threads straight into GPU memory, the neighbours are read ahead
  while you look, and the window draws only when something changes.
- 🖼️ **The picture comes first.** There is no frame and no toolbar. The top bar and the thumbnail strip appear when
  the mouse comes near them and fade away again.
- 🎨 **Colours as intended.** Embedded ICC profiles are honoured and the picture is converted to your monitor's
  profile.
- 📦 **One native executable.** Graylight ships as a single NativeAOT executable with no .NET runtime to install, so
  it starts instantly.

## 🚀 Features

| Area | What you get |
|---|---|
| **Formats** | PNG, JPEG, BMP, GIF, TIFF, ICO, WebP, JPEG XR, DDS, TGA, PSD and PSB, plus HEIC, AVIF and JPEG XL with their Windows extensions |
| **RAW** | The RAW files of most cameras, among them NEF, CR2, CR3, ARW, RAF, ORF, RW2 and DNG |
| **Animation** | Animated GIF, PNG and WebP pictures play |
| **Browsing** | The arrow keys, Home and End move through the folder, with a thumbnail strip at the bottom |
| **Zoom** | Zoom towards the mouse, real size or fitted, and drag to move a zoomed picture |
| **Actions** | Rotate on screen, send to the Recycle Bin, share, copy and print |
| **Info** | A panel with the dimensions, format, colour profile, camera and exposure |
| **Explorer** | Open the picture's folder with the picture selected, and register Graylight under "Open with" |

## 📖 User manual

The [user manual](docs/manual/README.md) walks through Graylight's window with screenshots: the empty window, the
picture and its keys, the menu, the thumbnail strip and the info panel.

## 📥 Download

Every release is available on the [Releases](https://github.com/finitysoftware/graylight/releases) page.

**Installer.** The installer sets Graylight up for all users and requires administrator rights. It downloads the
Microsoft Visual C++ Runtime that the RAW and WebP decoders need, if it is not already installed.

**Portable ZIP.** The portable ZIP runs without installing and carries the runtime next to the executable. To list
Graylight under "Open with" in File Explorer, run `Graylight.exe --register` once; `--unregister` removes it again.
Registration remembers where the executable is, so run it again after moving the folder.

`SHA256SUMS.txt` next to the downloads lets you check them.

## ✅ Requirements

- Windows 10 (1809) or newer, 64-bit
- A graphics card with Direct3D 12 at feature level 11_0

Without such a graphics card, Graylight falls back to WARP, the software renderer built into Windows, which is slower
but works.

## 🛠️ Building from source

Building requires the .NET 10 SDK.

```
dotnet build Graylight.sln -c Release
dotnet run --project src/Graylight.Desktop -c Release -- path\to\picture.jpg
```

Release builds use NativeAOT and produce a single native executable that does not require the .NET runtime on the
target machine. The NativeAOT build requires the Visual Studio C++ Build Tools with the "Desktop development with
C++" workload:

```
dotnet publish src/Graylight.Desktop -c Release -r win-x64
```

The output is written to `src/Graylight.Desktop/bin/Release/net10.0-windows/win-x64/publish`. To build the installer
from it, install Inno Setup 6.3 or newer and run:

```
ISCC.exe /DMyAppVersion=1.0.0 installer\Graylight.iss
```

## 🧪 Running the tests

```
dotnet test Graylight.sln
```

The tests marked `Category=Gpu` draw real frames on the graphics card. To run only the rest:

```
dotnet test Graylight.sln --filter "Category!=Gpu"
```

## 🗂️ Project structure

| Folder | What it holds |
|---|---|
| `src/Graylight.Domain` | Rules without state or disk access: colour profiles, EXIF orientation, pixel rotation |
| `src/Graylight.Application` | The state of one viewing session: navigating the folder, zoom and pan, animations |
| `src/Graylight.Infrastructure` | Integration with the outside world: the WIC, LibRaw and libwebp decoders, folders and the registry |
| `src/Graylight.Desktop` | The Win32 window, the Direct3D 12 renderer and application startup |
| `tests` | A test project for each layer |
| `installer` | The Inno Setup script for the installer |
| `docs` | The user manual and the [technical notes](docs/technical-notes.md) on how Graylight is built |

`tests/Graylight.ArchitectureTests` verifies that the layers depend on each other only in this order.

## 🤝 Contributing

Bug reports and pull requests are welcome. For larger changes, please open an issue first so the approach can be agreed
on before any work starts.

## 📄 License

Graylight is released under the [MIT License](LICENSE).

<p align="center">
  Made by <a href="https://finitysoftware.io">Finity Software</a>
</p>
