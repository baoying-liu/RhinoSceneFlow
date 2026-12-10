# RhinoSceneFlow for macOS

This directory contains the Apple Silicon build, runtime setup and acceptance plan. The plug-in and Web Studio share source with the Windows edition. The local workers run as arm64 processes. AI Studio supports GPT Image through the existing Codex workflow and Nano Banana 3 through the Gemini API.

## Install the public preview

Use an Apple Silicon Mac and Rhino 8.21 or later in the Rhino 8 series with .NET 8. Preview.6 was tested on Apple M5 with Rhino 8.21. Intel Macs are outside this preview's support.

1. Download the `.yak` and `SHA256SUMS.txt` from the [Mac release](https://github.com/baoying-liu/RhinoSceneFlow/releases/tag/v0.23.5-mac.preview.6). In the downloads folder, run `shasum -a 256 -c SHA256SUMS.txt`.
2. In Rhino, run `_-PackageManager _Install "/absolute/path/to/the-downloaded.yak"`. Restart Rhino after Package Manager reports success. [McNeel's local Yak installation instructions](https://discourse.mcneel.com/t/rhino-for-mac-drag-drop-install-for-yak-files/164505/5).
3. For Asset Chat and AI Studio, install arm64 CPython 3.11, 3.12, or 3.13, then run the packaged setup script in Terminal. On the tested Rhino 8 Mac installation, the command was:

   ```sh
   bash "$HOME/Library/Application Support/McNeel/Rhinoceros/packages/8.0/RhinoSceneFlow/0.23.5-mac.preview.6/setup-python.sh"
   ```

   If that path does not exist, locate `setup-python.sh` in Rhino's installed SceneFlow package folder and run it with Bash. You can set `RHINOSCENEFLOW_SETUP_PYTHON` to the full path of a supported Python executable.
4. Run `RhinoSceneFlow` in Rhino. Under **Settings → Connections and updates**, check the environment and sign in to Codex for GPT Image, or save your Gemini API key for Nano Banana 3. If macOS prompts for access to the saved key while rendering, choose **Allow** to continue.
5. For external Rhino automation, install the original **Rhino-MCP-Platform** through Rhino Package Manager and follow McNeel's setup guide. [Rhino MCP Platform](https://mcneel.github.io/RhinoAI/docs/getting-started/connector/).

The Mac preview uses manual updates. Before opening a Windows project, download its cloud-only assets and connect the matching local SceneFlow library. See the [Mac acceptance results](../docs/Validation.md#2026-12-10--mac-0235-preview6).

## Build a local preview

Use an Apple Silicon Mac, macOS 13 or newer, a Rhino 8 app with .NET 8, the arm64 .NET 8 SDK, and Xcode Command Line Tools. The first build was compiled against Rhino 8.21. Set `RHINO_APP` if the application is elsewhere and `DOTNET` if the SDK is outside PATH.

```sh
./macOS/build.sh
```

The script prints an output directory under `artifacts/macos` containing the verified Mac-only Yak package and its staged files. Set `MAC_PREVIEW` to choose a different preview suffix. It invokes Rhino's bundled Yak tool. See [McNeel's package guide](https://developer.rhino3d.com/en/guides/yak/creating-a-rhino-plugin-package/).

## Set up an isolated Rhino test environment

Run `./macOS/setup-python.sh` in the test account to prepare ChatKit and Studio dependencies. Use `RHINOSCENEFLOW_CHATKIT_PYTHON` to point Rhino at a separate runtime, if needed. The setup script uses CPython 3.11 through 3.13. The user must separately have Codex signed in with ChatGPT for GPT Image requests.

Install the generated `.yak` from the Rhino Package Manager command in the isolated test account, restart Rhino, then run `RhinoSceneFlow`. The Assets panel embeds the authenticated ChatKit page in Rhino. Use the browser option for reference-image uploads on Rhino 8 builds with the WebKit file-picker issue. Web Studio runs locally. The existing Rhino MCP API requires McNeel's separate [Rhino MCP Platform](https://mcneel.github.io/RhinoAI/docs/getting-started/connector/).

For Nano Banana 3, save your Gemini API key in **Rhino Settings → Connections and updates**. If macOS asks for Keychain access during a render, approve the prompt to continue. When opening a Windows model, connect the matching local SceneFlow library. Plants and cutouts can recover moved images by asset ID and checksum. Download cloud-only library files before opening the model.

Check [the acceptance plan](PLAN.md) for validation status before distributing this build. Windows Installer maintenance actions are specific to Windows; the Mac preview uses Yak.
