"""Re-discover a local Codex after installation, without accepting executables from HTTP."""
import os
import platform
import sys
from pathlib import Path


def find_codex(configured=''):
    name = 'codex.exe' if os.name == 'nt' else 'codex'
    candidates = [configured, os.environ.get('RHINOSCENEFLOW_CODEX', '')]
    candidates += [Path(p.strip('"'))/name for p in os.environ.get('PATH', '').split(os.pathsep) if p]
    candidates.append(Path.home()/'.codex/bin'/name)
    platforms = ('windows-x86_64',) if os.name == 'nt' else ()
    if sys.platform == 'darwin':
        candidates += [Path.home()/'.local/bin/codex', Path('/opt/homebrew/bin/codex'), Path('/usr/local/bin/codex'),
                       Path.home()/'Applications/Codex.app/Contents/Resources/codex', Path('/Applications/Codex.app/Contents/Resources/codex'),
                       Path.home()/'Applications/ChatGPT.app/Contents/Resources/codex-cli/bin/codex',
                       Path('/Applications/ChatGPT.app/Contents/Resources/codex-cli/bin/codex')]
        platforms = ('macos-aarch64', 'darwin-arm64') if platform.machine() == 'arm64' else ('macos-x86_64', 'darwin-x64')
    extensions = Path.home()/'.vscode/extensions'
    try:
        candidates += [p/'bin'/target/name for p in sorted(extensions.glob('openai.chatgpt-*'), key=lambda p:p.stat().st_mtime, reverse=True) for target in platforms]
    except OSError:
        pass
    for candidate in candidates:
        if candidate:
            path = Path(candidate)
            if path.is_absolute() and path.is_file() and (os.name == 'nt' or os.access(path, os.X_OK)):
                return str(path.resolve())
    return ''
