#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf '%s\n' "$1" >&2
    exit 1
}

if [[ $# -lt 1 || $# -gt 2 || ! -f "$1" ]]; then
    echo "Usage: $0 path/to/SceneFlow-mac.yak [expected-package-version]" >&2
    exit 2
fi

package="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
source_dir="$root/src/RhinoSceneFlow.Plugin"
version="$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' "$root/Directory.Build.props")"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] ||
    fail "Expected a three-part Version in Directory.Build.props."

mkdir -p "$root/artifacts/macos"
stage="$(mktemp -d "$root/artifacts/macos/verify.XXXXXXXX")"
unzip -q "$package" -d "$stage"
for required in manifest.yml RhinoSceneFlow.Plugin.rhp RhinoSceneFlow.Plugin.deps.json \
    RhinoSceneFlow.rui RhinoSceneFlow.Core.dll StbImageSharp.dll StbImageWriteSharp.dll \
    geometry3Sharp.dll ChatKit/server.py PostProduction/board.js PostProduction/version.txt \
    PostProduction/server.py PostProduction/render_provider.py PostProduction/nano_render.py \
    TextureWorker/libcoreclr.dylib TextureWorker/SceneFlow.TextureWorker.runtimeconfig.json \
    LICENSE THIRD-PARTY-NOTICES.md; do
    [[ -s "$stage/$required" ]] || fail "Missing or empty package file: $required"
done

manifest="$stage/manifest.yml"
[[ "$(sed -n 's/^name: //p' "$manifest")" == RhinoSceneFlow ]] || fail "Unexpected Yak package name."
[[ "$(sed -n 's/^platform: //p' "$manifest")" == mac ]] || fail "Expected a Mac-only Yak package."
package_version="$(sed -n 's/^version: //p' "$manifest")"
preview="${package_version#"$version-mac.preview."}"
[[ "$preview" != "$package_version" && "$preview" =~ ^[1-9][0-9]*$ ]] ||
    fail "Expected a macOS preview of project version $version."
[[ $# -eq 1 || "$package_version" == "$2" ]] || fail "Expected Yak version $2, found $package_version."
strings -a "$stage/RhinoSceneFlow.Plugin.rhp" | grep -Fx "$package_version" >/dev/null ||
    fail "Plug-in assembly version differs from Yak version $package_version."

service_version="$(LC_ALL=C sed $'1s/^\xef\xbb\xbf//' "$stage/PostProduction/version.txt")"
[[ "$service_version" == "$version" ]] || fail "Studio service version differs from project version $version."
grep -Fq "\"$version\"" "$stage/PostProduction/board.js" ||
    fail "Studio browser bundle does not contain project version $version."
grep -Fq 'Nano Banana 3' "$stage/PostProduction/board.js" ||
    fail "Studio browser bundle is missing Nano Banana 3."

for directory in ChatKit PostProduction; do
    for source_file in "$source_dir/$directory/"*.{py,html,js,css,txt}; do
        [[ -f "$source_file" ]] || continue
        name="${source_file##*/}"
        [[ "$name" == version.txt ]] && continue
        cmp -s "$source_file" "$stage/$directory/$name" ||
            fail "Packaged $directory/$name differs from this checkout."
    done
done
diff -qr "$source_dir/PostProduction/vendor" "$stage/PostProduction/vendor" ||
    fail "Packaged Studio vendor files differ from this checkout."

for executable in SceneFlow.UvWorker TextureWorker/SceneFlow.TextureWorker setup-python.sh; do
    [[ -f "$stage/$executable" && -x "$stage/$executable" ]] ||
        fail "Missing executable package file: $executable"
done
for binary in "$stage/SceneFlow.UvWorker" "$stage/TextureWorker/SceneFlow.TextureWorker" "$stage/TextureWorker/"*.dylib; do
    [[ "$(lipo -archs "$binary")" == arm64 ]] || fail "Expected arm64 binary: ${binary#"$stage/"}"
done
unexpected="$(find "$stage" -type f \( -iname 'Microsoft.Web.WebView2*' -o -iname 'WebView2Loader.dll' \
    -o -iname '*.exe' -o -iname 'RhinoCommon.dll' -o -iname 'System.Drawing.Common.dll' \
    -o -iname 'System.Windows.Forms*.dll' \) -print -quit)"
[[ -z "$unexpected" ]] || fail "Unexpected platform dependency: ${unexpected#"$stage/"}"
credentials="$(find "$stage" \( -iname 'credentials' -o -iname '.codex' -o -iname 'auth.json' \
    -o -iname '.env' -o -iname '.env.*' -o -iname 'gemini-api-key.*' -o -iname '*.keychain*' \) -print -quit)"
[[ -z "$credentials" ]] || fail "Package includes a local credential or environment file."

shasum -a 256 -- "$1"
printf 'Verified Yak %s, Studio %s with Nano Banana 3, and arm64 workers: %s\n' \
    "$package_version" "$version" "$stage"
