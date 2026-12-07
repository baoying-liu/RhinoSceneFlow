# RhinoSceneFlow for macOS

This directory contains the Apple Silicon build, runtime setup and acceptance plan. The plug-in and Web Studio share source with the Windows edition. The local workers run as arm64 processes. Image generation still uses GPT Image through the existing Codex workflow.

## Build a local preview

Use an Apple Silicon Mac, macOS 13 or newer, a Rhino 8 app with .NET 8, the arm64 .NET 8 SDK, and Xcode Command Line Tools. The first build was compiled against Rhino 8.21. Set `RHINO_APP` if the application is elsewhere and `DOTNET` if the SDK is outside PATH.

```sh
./macOS/build.sh
```

The script prints an output directory under `artifacts/macos` containing the Mac-only Yak package and its staged files. It invokes Rhino's bundled Yak tool. See [McNeel's package guide](https://developer.rhino3d.com/en/guides/yak/creating-a-rhino-plugin-package/).

## Set up an isolated Rhino test environment

Run `./macOS/setup-python.sh` in the test account to prepare ChatKit and Studio dependencies. Use `RHINOSCENEFLOW_CHATKIT_PYTHON` to point Rhino at a separate runtime, if needed. The setup script uses CPython 3.11 through 3.13. The user must separately have Codex signed in with ChatGPT for GPT Image requests.

Install the generated `.yak` through Rhino's bundled Yak CLI in the isolated test account, restart Rhino, then run `RhinoSceneFlow`. The Assets panel embeds the authenticated ChatKit page in Rhino. Use the browser option for reference-image uploads on Rhino 8 builds with the WebKit file-picker issue. Web Studio runs locally. The existing Rhino MCP API requires McNeel's separate [Rhino MCP Platform](https://mcneel.github.io/RhinoAI/docs/getting-started/connector/).

Check [the acceptance plan](PLAN.md) for validation status before distributing this build. Windows Installer maintenance actions are specific to Windows; the Mac preview uses Yak.
