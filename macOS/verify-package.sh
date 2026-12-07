#!/usr/bin/env bash
set -euo pipefail
if [[ $# -ne 1 || ! -f "$1" ]]; then
    echo "Usage: $0 path/to/SceneFlow-mac.yak" >&2
    exit 2
fi

package="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
mkdir -p "$root/artifacts/macos"
stage="$(mktemp -d "$root/artifacts/macos/verify.XXXXXXXX")"
unzip -q "$package" -d "$stage"
for worker in SceneFlow.UvWorker TextureWorker/SceneFlow.TextureWorker; do
    [[ -x "$stage/$worker" ]]
    [[ "$(lipo -archs "$stage/$worker")" == arm64 ]]
done
for required in RhinoSceneFlow.Plugin.rhp RhinoSceneFlow.Core.dll StbImageSharp.dll \
    StbImageWriteSharp.dll ChatKit/server.py PostProduction/board.js \
    PostProduction/server.py setup-python.sh; do
    [[ -f "$stage/$required" ]]
done
[[ ! -e "$stage/RhinoCommon.dll" && ! -e "$stage/System.Drawing.Common.dll" ]]
if find "$stage" -type f \( -name 'WebView2Loader.dll' -o -name '*.exe' \) | grep -q .; then
    echo "Unexpected Windows binary in macOS package." >&2
    exit 1
fi
shasum -a 256 "$package"
printf 'Verified Yak content and arm64 workers: %s\n' "$stage"
