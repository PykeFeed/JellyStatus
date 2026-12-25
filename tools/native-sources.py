#!/usr/bin/env python3
"""Fetch the exact corresponding Debian source archives listed in the runtime
source manifest; checksums come from APT's verified repository metadata."""
import argparse, concurrent.futures, hashlib, json, subprocess, tempfile, zipfile
from pathlib import Path
from urllib.parse import urlparse

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('manifest',type=Path)
    p.add_argument('output',type=Path)
    a=p.parse_args(); records=json.loads(a.manifest.read_text())
    with tempfile.TemporaryDirectory() as temp:
        root=Path(temp)
        def download(record):
            url=record['url']
            if urlparse(url).scheme!='https' or urlparse(url).hostname not in ('deb.debian.org','snapshot.debian.org'):
                raise ValueError('Unexpected archive origin')
            name=record['filename']
            if Path(name).name!=name or name in ('.','..'):raise ValueError('Unsafe filename')
            dest=root/name
            subprocess.run(['curl','--fail','--silent','--show-error','--location','--retry','2','--output',str(dest),url],check=True)
            if dest.stat().st_size!=record['size'] or hashlib.sha256(dest.read_bytes()).hexdigest()!=record['sha256']:
                raise ValueError('Checksum mismatch '+name)
            return dest
        with concurrent.futures.ThreadPoolExecutor(max_workers=5) as pool:
            files=list(pool.map(download,records))
        with zipfile.ZipFile(a.output,'w',zipfile.ZIP_STORED) as z:
            z.write(a.manifest,'sources.json')
            for f in files:z.write(f,'debian-source/'+f.name)
        print(a.output,len(files),'verified source archives')
if __name__=='__main__':main()
