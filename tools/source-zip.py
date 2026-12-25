#!/usr/bin/env python3
"""Package only JellyStatus's own source. Uses an allowlist, so vendor/, dist/,
build output and any binary stay out even if .gitignore is bypassed."""
import xml.etree.ElementTree as ET, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FOLDERS = ['.github', 'src', 'check', 'tools']
ROOT_FILES = ['.gitignore', 'LICENSE', 'LICENSE-EXCEPTION', 'README.md', 'RELEASE.md', 'CLAUDE.md', 'manifest.json']
TYPES = {'.cs', '.csproj', '.html', '.js', '.cjs', '.py', '.json', '.yml', '.md'}
SKIP = {'bin', 'obj', '__pycache__'}

def main():
    version = ET.parse(ROOT/'src/JellyStatus.csproj').findtext('.//Version')
    files = [ROOT/name for name in ROOT_FILES if (ROOT/name).is_file()]
    for folder in FOLDERS:
        files += sorted(f for f in (ROOT/folder).rglob('*')
                        if f.is_file() and f.suffix in TYPES
                        and not SKIP & set(f.relative_to(ROOT).parts))
    for f in files:
        if f.is_symlink() or b'\0' in f.read_bytes():
            raise SystemExit(f'Refusing non-source file: {f}')
    output = ROOT/'dist'/f'JellyStatus-{version}-source.zip'
    output.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(output, 'w', zipfile.ZIP_DEFLATED) as z:
        for f in files:
            z.write(f, f.relative_to(ROOT).as_posix())
    print(output, len(files), 'source files')

if __name__ == '__main__':
    main()
