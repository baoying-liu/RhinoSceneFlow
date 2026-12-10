# Install the public preview

Watch [Tutorial 1: installation to 4K rendering](https://youtu.be/-htcKoRhU-o)
for a 15-minute walkthrough with English narration, captions and chapters.
For a quick overview, see the [feature introduction](https://youtu.be/jZdimsuU_Iw).
Both are in the [RhinoSceneFlow playlist](https://www.youtube.com/playlist?list=PLdXJS4Sb8Mno).

## Requirements

- Windows x64, licensed Rhino **8.34 or later in the Rhino 8 series**, .NET 8 host.
- Save your work and close standard Rhino before install, repair, upgrade or uninstall.
- AI features require Internet. GPT Image uses a supported Codex CLI and your own
  ChatGPT sign-in. Nano Banana 3 uses your own Gemini API project, key and billing.
- No global Python installation is required. Private Python and image dependencies
  are included. Original McNeel Rhino MCP Platform 0.3.0 is bundled; compatible
  installed versions are reused. If WebView2 is missing, its bootstrapper needs Internet.

## Install

1. Download `SceneFlow-Setup-0.23.5-win-x64.exe` and `SHA256SUMS.txt` from
   [Releases](https://github.com/baoying-liu/RhinoSceneFlow/releases).
   Verify the downloaded file with PowerShell `Get-FileHash -Algorithm SHA256`.
   This preview is unsigned; its publisher is not yet verified by Windows.
2. If a previous ZIP/manual/Yak SceneFlow copy is installed, remove that old
   SceneFlow registration/package first. Keep your materials, plants and boards.
   The installer detects conflicting ownership and stops rather than overwriting it.
3. Run the EXE for your current Windows user. It targets standard Rhino 8, not a
   RhinoDevSandbox channel. Do not install by copying individual DLLs from the source.
4. Start Rhino and run **`RhinoSceneFlow`** to open the dockable workspace.
   If Rhino is using another .NET runtime, consult Rhino's `_SetDotNetRuntime`
   command and select .NET 8, then restart; the installer does not change it silently.
5. The initial environment/sign-in check runs automatically. If verification fails,
   choose **Go to settings**, then **Connections and updates**.
   Install Codex from the official guide linked there if missing, use browser/device
   sign-in, then run **Check environment and sign-in** again.
   A successful check confirms local prerequisites and sign-in, not image quota.

For Nano Banana 3, open **Settings → Connections and updates**. Under
**Nano Banana 3 · Gemini API Key**, use **Get a key in Google AI Studio**, then
paste the key in the masked field and select **Save API key securely**.
The default renderer is shared with AI Studio. Each image draft can inherit that
default or choose a renderer for its own generation.

## First workflow

1. **AI assets:** select a Rhino object, describe a material or plant and optionally
   add reference images. Existing suitable library assets are searched first.
2. **Materials / UV:** apply to the selected object or its layer. SceneFlow checks
   physical-scale UV before application. Test a copy of your model first.
3. **Plants:** select library plants, build a composition and place/scatter onto
   supported surfaces. Plants List manages groups and isolated editing.
4. **PSD:** run `RhinoSceneFlowPanel`, create/select Named Views, set resolution,
   seasons and layer channels, then export. Begin at 1K before large output.
5. **Web:** run `RhinoSceneFlowPostProduction`, send/select a PSD, create a child
   draft, add a brief and update it. Review a whole-image result before HD refinement.
   List and canvas share the same images, versions and ancestry.

## Repair, uninstall and data

Run the same EXE again for Repair or Uninstall, or use Windows Installed apps.
Save and close standard Rhino and active SceneFlow jobs first. Application files
live under `%LOCALAPPDATA%/Programs/RhinoSceneFlow`. Libraries, boards and account
authorization are not installer-owned files and are retained. Shared McNeel MCP
and WebView2 are retained too. Back up your models and user library before testing.

The public preview has not completed clean-machine install/repair/uninstall/upgrade
acceptance. Its current validation includes sandbox B functionality, read-only MSI
table inspection, payload extraction and private-runtime regressions. These do not
constitute a real installation lifecycle test. Automatic installation of updates
is disabled in this unsigned preview; install subsequent previews manually.

## Feedback

Use [Issues](https://github.com/baoying-liu/RhinoSceneFlow/issues). Include SceneFlow
version, Rhino version, UI language, the command/tool, reproduction steps and a
sanitized screenshot. Do not attach private models, authentication or bearer URLs.
