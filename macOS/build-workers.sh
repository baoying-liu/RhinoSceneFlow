#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
    echo "Usage: $0 <plugin-output-directory> [Debug|Release]" >&2
    exit 2
fi

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
configuration=${2:-Release}
case "$configuration" in
    Debug) compiler_options=(-O0 -g) ;;
    Release) compiler_options=(-O2 -DNDEBUG) ;;
    *) echo "Unknown build configuration: $configuration" >&2; exit 2 ;;
esac

mkdir -p "$1"
output=$(cd "$1" && pwd)
dotnet=${DOTNET:-dotnet}
export MACOSX_DEPLOYMENT_TARGET=${MACOSX_DEPLOYMENT_TARGET:-13.0}
xcrun --sdk macosx clang++ -arch arm64 -std=c++17 -pthread "${compiler_options[@]}" \
    -I"$root/third-party/xatlas" \
    "$root/src/RhinoSceneFlow.UvWorker/main.cpp" "$root/third-party/xatlas/xatlas.cpp" \
    -o "$output/SceneFlow.UvWorker"

"$dotnet" publish "$root/src/RhinoSceneFlow.TextureWorker/RhinoSceneFlow.TextureWorker.csproj" \
    -c "$configuration" -p:SceneFlowMacOS=true -r osx-arm64 --self-contained true \
    -o "$output/TextureWorker"

cp "$root/third-party/xatlas/LICENSE" "$output/xatlas-LICENSE.txt"
cp "$root/third-party/FastNoiseLite/LICENSE" "$output/FastNoiseLite-LICENSE.txt"
cp "$root/third-party/geometry3Sharp-LICENSE.txt" "$output/geometry3Sharp-LICENSE.txt"
mkdir -p "$output/Notices/dotnet"
cp "$root/third-party/dotnet/"*.txt "$output/Notices/dotnet/"
