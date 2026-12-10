#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
preview="${MAC_PREVIEW-6}"
[[ "$preview" =~ ^[1-9][0-9]*$ ]] ||
    { echo "Set MAC_PREVIEW to a positive integer without leading zeros." >&2; exit 2; }
version="$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' Directory.Build.props)"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] ||
    { echo "Expected a three-part Version in Directory.Build.props." >&2; exit 1; }
package_version="$version-mac.preview.$preview"

[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]] ||
    { echo "Run the macOS build from a native Apple Silicon terminal." >&2; exit 1; }

rhino_app="${RHINO_APP:-/Applications/Rhino 8.app}"
rhino_sdk="$rhino_app/Contents/Frameworks/RhCore.framework/Versions/A/Resources"
yak="$rhino_app/Contents/Resources/bin/yak"
[[ -f "$rhino_sdk/RhinoCommon.dll" && -x "$yak" ]] ||
    { echo "Set RHINO_APP to a Rhino 8 application bundle." >&2; exit 1; }

if [[ -z "${DOTNET:-}" ]]; then
    DOTNET="$(command -v dotnet || true)"
    [[ -n "$DOTNET" ]] || DOTNET="$root/artifacts/macos-tools/dotnet/dotnet"
fi
[[ -x "$DOTNET" ]] || { echo "Install the arm64 .NET 8 SDK or set DOTNET." >&2; exit 1; }
export DOTNET

mkdir -p "$root/artifacts/macos"
output="$(mktemp -d "$root/artifacts/macos/build.XXXXXXXX")"
stage="$output/package"
"$DOTNET" build src/RhinoSceneFlow.Plugin -c Release \
    -p:SceneFlowMacOS=true "-p:RhinoSystem=$rhino_sdk" "-p:InformationalVersion=$package_version" -p:IncludeSourceRevisionInInformationalVersion=false -o "$stage"
"$root/macOS/build-workers.sh" "$stage" Release

cp LICENSE THIRD-PARTY-NOTICES.md macOS/setup-python.sh "$stage/"
cat > "$stage/manifest.yml" <<MANIFEST
name: RhinoSceneFlow
version: $package_version
authors:
  - baoying-liu
description: Material, planting and layered PSD tools for Rhino 8 on Apple Silicon.
url: https://github.com/baoying-liu/RhinoSceneFlow
MANIFEST
(cd "$stage" && "$yak" build --platform mac)
packages=("$stage"/rhinosceneflow-"$package_version"-*-mac.yak)
[[ ${#packages[@]} -eq 1 && -f "${packages[0]}" ]] ||
    { echo "Expected one macOS Yak package for $package_version." >&2; exit 1; }
(cd "$stage" && "$root/macOS/verify-package.sh" "${packages[0]##*/}" "$package_version")
mv "${packages[0]}" "$output/"
printf 'macOS build output: %s\n' "$output"
