#!/bin/bash
set -euo pipefail

package_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
payload="$package_dir"
if [[ ! -f "$payload/ChatKit/requirements.txt" ]]; then
    payload="$package_dir/../src/RhinoSceneFlow.Plugin"
fi
runtime="${1:-$HOME/Library/Application Support/RhinoSceneFlow/chatkit-runtime}"

supported_python() {
    "$1" -I -c 'import platform, sys; sys.exit(platform.python_implementation() != "CPython" or not (3, 11) <= sys.version_info[:2] <= (3, 13))'
}

if [[ ! -x "$runtime/bin/python" ]]; then
    interpreter="${RHINOSCENEFLOW_SETUP_PYTHON:-}"
    if [[ -z "$interpreter" ]]; then
        for candidate in python3.12 python3.13 python3.11 python3; do
            if command -v "$candidate" >/dev/null && supported_python "$candidate"; then
                interpreter="$candidate"
                break
            fi
        done
    fi
    if [[ -z "$interpreter" ]] && command -v uv >/dev/null; then
        interpreter="$(uv python find --no-python-downloads '>=3.11,<3.14' 2>/dev/null || true)"
    fi
    if [[ -z "$interpreter" ]] || ! supported_python "$interpreter"; then
        echo "Install CPython 3.11, 3.12, or 3.13, or set RHINOSCENEFLOW_SETUP_PYTHON to its executable." >&2
        exit 1
    fi
    "$interpreter" -I -m venv "$runtime"
fi

python="$runtime/bin/python"
if ! supported_python "$python"; then
    echo "The existing runtime uses an unsupported Python. Move it aside or pass a new runtime directory." >&2
    exit 1
fi
"$python" -I -m pip install -r "$payload/ChatKit/requirements.txt" -r "$payload/PostProduction/requirements.txt"
"$python" -I -m pip check
"$python" -I -X utf8 -c 'import chatkit, fastapi, uvicorn, psd_tools, PIL, numpy, cv2, pyvips'
echo "SceneFlow Python runtime is ready at $runtime"
