#!/usr/bin/env python3
"""Build the plugin ZIP from this source plus the private files in vendor/.
Needs only .NET SDK 10 and Python 3.10+. Works on Windows, Linux and macOS."""
import argparse, shutil, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SDK = ROOT/'vendor/discord_social_sdk'
OTHER = ROOT/'vendor/other_dependencies'
RUNTIME = ROOT/'runtime'
FILES = ['lib/release/libdiscord_partner_sdk.so', 'lib/release/libdiscord_partner_sdk.dylib',
         'bin/release/discord_partner_sdk.dll']

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repo', default='PykeFeed/JellyStatus')
    args = parser.parse_args()
    needed = [SDK/f for f in FILES] + [SDK/'License-Notices.txt', OTHER/'linux-x64/load-order.txt']
    missing = [str(f.relative_to(ROOT)) for f in needed if not f.is_file()]
    if missing:
        raise SystemExit('Missing third-party files:\n  ' + '\n  '.join(missing))
    shutil.rmtree(RUNTIME, ignore_errors=True)
    target = RUNTIME/'dependencies/discord_sdk'
    target.mkdir(parents=True)
    for f in FILES:
        shutil.copyfile(SDK/f, target/Path(f).name)
    shutil.copyfile(SDK/'License-Notices.txt', RUNTIME/'License-Notices.txt')
    shutil.copytree(OTHER, RUNTIME/'dependencies/other_dependencies')
    subprocess.run(['dotnet', 'build', str(ROOT/'src'), '-c', 'Release'], check=True)
    subprocess.run([sys.executable, str(ROOT/'tools/catalog.py'), '--repo', args.repo,
                    '--runtime', str(RUNTIME)], check=True)

if __name__ == '__main__':
    main()
