# SceneFlow for Rhino 8

**Public preview · 0.23.5 · Windows x64 and Apple Silicon · Rhino 8 / .NET 8**

AI assets → physical-scale materials and UV → planting → layered PSD → AI postproduction.

[Windows download](https://github.com/baoying-liu/RhinoSceneFlow/releases/tag/v0.23.5) · [Mac download](https://github.com/baoying-liu/RhinoSceneFlow/releases/tag/v0.23.5-mac.preview.6) · [Windows setup](docs/Getting-Started.md) · [Mac setup](macOS/README.md#install-the-public-preview) · [Report an issue](https://github.com/baoying-liu/RhinoSceneFlow/issues)

## Videos

| Feature introduction | Tutorial 1: installation to 4K rendering |
| --- | --- |
| [![Watch the SceneFlow feature introduction](docs/images/video-introduction.jpg)](https://youtu.be/jZdimsuU_Iw) | [![Watch the first SceneFlow tutorial](docs/images/video-tutorial-01.jpg)](https://youtu.be/-htcKoRhU-o) |
| **[Watch on YouTube](https://youtu.be/jZdimsuU_Iw)** · 4 min<br>AI materials, planting, layered PSD and AI rendering. | **[Watch on YouTube](https://youtu.be/-htcKoRhU-o)** · 15 min<br>English narration, captions and chapters. |

Click a preview to watch, or browse the [RhinoSceneFlow playlist](https://www.youtube.com/playlist?list=PLdXJS4Sb8Mno).

## Features

- **AI assets:** text/image references, existing-asset reuse, local shared libraries,
  categories and tags. The interface supports English and Chinese.
- **Materials and UV:** physical-scale checks before application, independent UV
  preparation, xatlas-based complex mesh unwrapping and emissive material settings.
- **Planting:** mixed-species groups, density, random seeds, surface attachment,
  seasonal variants and camera-dependent elevation/plan display.
- **PSD export:** Named Views, resolution, material textures/colors, shadows,
  plants, Arctic display mode, depth and emission channels with optional bloom.
- **Web studio:** PSD import, list/canvas views, traceable child images,
  annotations, references, PhotoCraft editing reference layers and HD processing.
  Choose GPT Image or Nano Banana 3 for each render. Nano Banana 3 can generate
  4K images and optional layered PSD, depth, normal and segmentation outputs.

## Installation

Run **`RhinoSceneFlow`** in Rhino to open the dockable tools.

**Windows x64:** Download the EXE for Rhino 8.34 or later. The installer targets standard Rhino for the current user and bundles the Python/image runtime and original McNeel MCP.

**Apple Silicon:** Download the Yak for Rhino 8.21 or later in the Rhino 8 series. Install it through Rhino Package Manager, then follow the [Mac setup guide](macOS/README.md#install-the-public-preview) for Python and MCP.
GPT Image uses the Codex CLI and your own supported sign-in. Nano Banana 3
uses a Gemini API key configured in SceneFlow settings.

Both builds are unsigned public previews and require manual installation. Read the [Windows installation and validation notes](docs/Getting-Started.md) or the [Mac requirements and limitations](macOS/README.md#install-the-public-preview).

## Documentation

- [Installation and first workflow](docs/Getting-Started.md)
- [Workspace](docs/Workspace.md) · [Materials and UV](docs/Materials.md)
- [Plant groups](docs/PlantGroups.md) · [PSD workbench](docs/Workbench.md)
- [Studio workflow](docs/Studio.md) · [MCP automation API](docs/MCP.md)
- [Installer architecture and remaining acceptance gates](docs/Release-Installer.md)
- [Third-party notices and licensing status](THIRD-PARTY-NOTICES.md) · [Security/privacy](SECURITY.md)
- [Development validation evidence](docs/Validation.md) · [Historical README](docs/README-History.md)

SceneFlow's original code is licensed under [MIT](LICENSE). Third-party components
retain their explicit licenses and notices. SceneFlow is independent of McNeel,
OpenAI, Microsoft and the PhotoCraft authors.

## Code signing policy

The published preview remains unsigned. An application for free foundation signing
has been submitted; no sponsorship or approval has been granted. See the [signing policy and application
readiness](docs/Code-Signing-Policy.md) and [privacy policy](docs/Privacy.md).

## Build

Requires .NET 8+ SDK, Rhino 8.34+, Node.js with the locked Web dependencies installed,
and the Windows C++ build tools for native workers / the installer. Use:

```powershell
cd web/postproduction
npm ci
cd ../..
./scripts/Build.ps1
./scripts/Build-Installer.ps1
./scripts/Test-Installer.ps1 -Version 0.23.2
```

The installer staging script fetches the hash-pinned embedded Python and pip
inputs when absent. Building the pyvips wrapper needs a development Python
interpreter; pass `-BuildPython <python.exe>` to Build-Installer.ps1 if the local
SceneFlow development venv is absent. See [Release-Installer.md](docs/Release-Installer.md).
The manually dispatched candidate-build workflow uses hash-pinned official Rhino
SDK references; it does not install Rhino, sign files or publish releases.
These are build artifacts, not user authentication or personal libraries.
A normal code build does not install into or restart a running Rhino session.
