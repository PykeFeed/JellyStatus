#!/usr/bin/env python3
"""Build a private Linux x64 shared-library closure from verified Debian amd64
.deb inputs. Never installs anything on the build host or Jellyfin server."""
import argparse, hashlib, json, re, shutil, subprocess, tempfile
from pathlib import Path

# These are part of the normal .NET/Jellyfin glibc host. Do not redistribute
# glibc or override the dynamic loader inside a running .NET process.
CORE={'libc.so.6','libm.so.6','libdl.so.2','libpthread.so.0','librt.so.1',
      'ld-linux-x86-64.so.2','libgcc_s.so.1','libstdc++.so.6','libresolv.so.2',
      'libutil.so.1','libanl.so.1'}
ROOTS={'libatomic.so.1','libasound.so.2','libpulse.so.0','libX11.so.6'}

def run(*args): return subprocess.check_output(args,text=True).strip()
def needed(file):
    return re.findall(r'\(NEEDED\).*?\[([^\]]+)\]',run('readelf','-d',str(file)))
def sha(file): return hashlib.sha256(file.read_bytes()).hexdigest()
def build(debs, runtime, output):
    sdk=runtime/'dependencies/discord_sdk/libdiscord_partner_sdk.so'
    with tempfile.TemporaryDirectory() as d:
        temp=Path(d); candidates={}; meta={}; notices={}
        docroot=temp/'merged-docs'
        for deb in sorted(debs.glob('*.deb')):
            name=run('dpkg-deb','-f',str(deb),'Package')
            ver=run('dpkg-deb','-f',str(deb),'Version')
            arch=run('dpkg-deb','-f',str(deb),'Architecture')
            if arch not in ('amd64','all'):continue
            source=run('dpkg-deb','-f',str(deb),'Source') or name
            src,_,srcver=source.partition(' (')
            srcver=srcver.rstrip(')') or ver
            if name in meta:raise ValueError('Duplicate package '+name)
            base=temp/name
            run('dpkg-deb','-x',str(deb),str(base))
            run('dpkg-deb','-x',str(deb),str(docroot))
            meta[name]={'package':name,'version':ver,'source':src,'source_version':srcver,
                        'deb_sha256':sha(deb),'deb_filename':deb.name}
            notice=base/'usr/share/doc'/name/'copyright'
            # Debian may symlink copyright to another package's doc directory.
            notices[name]=docroot/'usr/share/doc'/name/'copyright'
            for libdir in (base/'lib/x86_64-linux-gnu',base/'usr/lib/x86_64-linux-gnu'):
                if not libdir.is_dir():continue
                for lib in libdir.rglob('*.so*'):
                    if not lib.is_file():continue
                    if lib.name in candidates:raise ValueError('Ambiguous '+lib.name)
                    if lib.resolve().is_relative_to(base):candidates[lib.name]=(lib,name)
        visited=set(CORE); active=set(); order=[]; records=[]
        bundle=output/'dependencies/other_dependencies/linux-x64'; bundle.mkdir(parents=True,exist_ok=True)
        license_dir=bundle/'licenses'; license_dir.mkdir(exist_ok=True)
        def visit(name):
            if name in visited:return
            if name in active:raise ValueError('Dependency cycle: '+name)
            if name not in candidates:raise ValueError('Missing package file: '+name)
            active.add(name)
            file,pkg=candidates[name]
            for dependency in needed(file):visit(dependency)
            header=run('readelf','-h',str(file))
            assert 'Advanced Micro Devices X86-64' in header
            versions=re.findall(r'\bGLIBC_(\d+\.\d+)\b',run('readelf','-V',str(file)))
            if any(tuple(map(int,v.split('.')))>(2,36) for v in versions):
                raise ValueError('Requires glibc newer than Debian 12: '+name)
            active.remove(name); visited.add(name); order.append(name)
            shutil.copyfile(file,bundle/name)
            if not notices[pkg].is_file():raise ValueError('Missing copyright notice: '+pkg)
            shutil.copyfile(notices[pkg],license_dir/(pkg+'.txt'))
            records.append({'library':name,'sha256':sha(bundle/name),**meta[pkg]})
        for name in needed(sdk):visit(name)
        if not ROOTS<=set(order):raise ValueError('Incomplete SDK dependency graph')
        (bundle/'load-order.txt').write_text('\n'.join(order)+'\n')
        for license in ('GPL-2','GPL-3','LGPL-2','LGPL-2.1','LGPL-3','BSD','Apache-2.0','GFDL-1.2','GFDL-1.3','MPL-1.1','MPL-2.0'):
            file=Path('/usr/share/common-licenses')/license
            if file.is_file():shutil.copyfile(file,license_dir/(license+'.txt'))
        (bundle/'packages.json').write_text(json.dumps(records,indent=2)+'\n')
        print('Bundled',len(order),'libraries:',', '.join(order))

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--debs',type=Path,required=True)
    p.add_argument('--runtime',type=Path,required=True)
    a=p.parse_args();build(a.debs,a.runtime,a.runtime)
