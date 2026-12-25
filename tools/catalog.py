"""Create a Jellyfin catalog archive or index a pre-built, integrated release."""
import argparse, datetime, hashlib, json, re, xml.etree.ElementTree as ET, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ET.parse(ROOT/'src/JellyStatus.csproj')
VERSION = PROJECT.findtext('.//Version')
ABI = PROJECT.findtext('.//JFVersion')
GUID = 'f4640e53-b2d1-43b8-ac44-597e00b75046'
ASSET = f'JellyStatus-{VERSION}.zip'
BANNER = 'JellyStatus_banner.png'
BUNDLE = 'dependencies/other_dependencies/linux-x64/'
SDK_DIR = 'dependencies/discord_sdk/'
LIBS = ['libdiscord_partner_sdk.so','libdiscord_partner_sdk.dylib','discord_partner_sdk.dll']

def meta(date):
    # Jellyfin loads every *.dll below a plugin folder unless meta.json lists the
    # managed assemblies. The Windows SDK is a native DLL, so this list is required.
    return {'category':'General','changelog':f'JellyStatus {VERSION}.',
        'description':'Server-side Discord activity for movies, episodes, music and Live TV.',
        'guid':GUID,'name':'JellyStatus','overview':'Discord Rich Presence for Jellyfin profiles.',
        'owner':'PykeFeed','targetAbi':ABI+'.0','timestamp':date,'version':VERSION+'.0',
        'status':'Active','autoUpdate':True,'assemblies':['JellyStatus.dll'],'imagePath':BANNER}

def build(runtime, destination, date):
    dll=ROOT/'src/bin/Release/net10.0/JellyStatus.dll'
    files={'JellyStatus.dll':dll, 'License-Notices.txt':runtime/'License-Notices.txt','README.md':ROOT/'README.md','LICENSE':ROOT/'LICENSE','LICENSE-EXCEPTION':ROOT/'LICENSE-EXCEPTION',BANNER:ROOT/BANNER}
    for lib in LIBS:
        f=runtime/SDK_DIR/lib
        if f.is_file(): files[SDK_DIR+lib]=f
    if SDK_DIR+LIBS[0] not in files: raise SystemExit('Linux x64 SDK required for this release.')
    bundle=runtime/BUNDLE
    for f in bundle.rglob('*'):
        if f.is_file():files[BUNDLE+f.relative_to(bundle).as_posix()]=f
    for f in files.values():
        if not f.is_file():raise SystemExit(f'Missing {f}')
    destination.parent.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(destination,'w',zipfile.ZIP_DEFLATED) as z:
        for name,path in files.items():z.write(path,name)
        z.writestr('meta.json',json.dumps(meta(date),indent=2)+'\n')

def catalog(repo,file,manifest,date):
    if not re.fullmatch(r'[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+',repo):raise SystemExit('Expected OWNER/REPO')
    if file.name!=ASSET:raise SystemExit(f'Expected {ASSET}')
    with zipfile.ZipFile(file) as z:
        names=set(z.namelist())
        required={'JellyStatus.dll','meta.json','License-Notices.txt',SDK_DIR+LIBS[0]}
        allowed=required|{'README.md','LICENSE','LICENSE-EXCEPTION',BANNER}|{SDK_DIR+name for name in LIBS}
        required|={BUNDLE+'load-order.txt',BUNDLE+'packages.json',BUNDLE+'sources.json'}
        allowed|=required
        if not required<=names:raise SystemExit('Missing bundled native runtime')
        local=json.loads(z.read('meta.json'))
        if (local.get('assemblies')!=['JellyStatus.dll'] or local.get('guid')!=GUID or
            local.get('version')!=VERSION+'.0'):raise SystemExit('Invalid meta.json')
        order=z.read(BUNDLE+'load-order.txt').decode().splitlines()
        packages=json.loads(z.read(BUNDLE+'packages.json'))
        if (not order or len(order)!=len(set(order)) or set(order)!={p['library'] for p in packages} or
            not {'libatomic.so.1','libasound.so.2','libpulse.so.0','libX11.so.6'}<=set(order)):
            raise SystemExit('Invalid bundled native dependency index')
        source_packages={(p['package'],p['version']) for p in json.loads(z.read(BUNDLE+'sources.json'))}
        if source_packages!={(p['source'],p['source_version']) for p in packages}:
            raise SystemExit('Source inventory does not match runtime')
        for lib in order:
            if not re.fullmatch(r'[A-Za-z0-9_+.-]+\.so(?:\.[A-Za-z0-9_.-]+)?',lib) or '..' in lib:
                raise SystemExit('Unsafe library name')
        for p in packages:
            if not re.fullmatch(r'[a-z0-9][a-z0-9+.-]+',p['package']) or '..' in p['package']:
                raise SystemExit('Invalid binary package name')
            lib=BUNDLE+p['library']
            required.add(lib)
            required.add(BUNDLE+'licenses/'+p['package']+'.txt')
            if hashlib.sha256(z.read(lib)).hexdigest()!=p['sha256']:
                raise SystemExit('Bundled library checksum mismatch: '+lib)
        allowed|=required
        allowed|={n for n in names if re.fullmatch(BUNDLE+r'licenses/[A-Za-z0-9_.+-]+\.txt',n) and '..' not in n}
        if (not required<=names or not names<=allowed or len(names)!=len(z.namelist()) or
            any(x.file_size==0 for x in z.infolist()) or z.testzip()):raise SystemExit('Invalid archive layout or checksum')
    old=json.loads(manifest.read_text()) if manifest.exists() else []
    entry=next((x for x in old if x['guid']==GUID),{})
    release={'version':VERSION+'.0','targetAbi':ABI+'.0','timestamp':date,
        'sourceUrl':f'https://github.com/{repo}/releases/download/v{VERSION}/{ASSET}',
        'checksum':hashlib.md5(file.read_bytes(),usedforsecurity=False).hexdigest(),
        'changelog':f'JellyStatus {VERSION}. See release notes for supported server platforms and configuration.'}
    versions=[v for v in entry.get('versions',[]) if v['version']!=release['version']]
    versions.append(release)
    versions.sort(key=lambda v:tuple(map(int,v['version'].split('.'))),reverse=True)
    entry={'guid':GUID,'name':'JellyStatus','owner':repo.split('/')[0],'category':'General',
        'overview':'Discord Rich Presence for Jellyfin profiles.',
        'description':'Server-side Discord activity for movies, episodes, music and Live TV. Requires a compatible native Discord Social SDK runtime.',
        'imageUrl':f'https://raw.githubusercontent.com/{repo}/main/{BANNER}',
        'versions':versions}
    manifest.write_text(json.dumps([entry],indent=2)+'\n')
    print(file,release['checksum'],release['sourceUrl'])

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--repo',required=True)
    parser.add_argument('--runtime',type=Path)
    parser.add_argument('--zip',type=Path,default=ROOT/'dist'/ASSET)
    parser.add_argument('--manifest',type=Path,default=ROOT/'manifest.json')
    parser.add_argument('--date',default=datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'))
    parser.add_argument('--tag',default='v'+VERSION)
    args=parser.parse_args()
    if args.tag!='v'+VERSION:raise SystemExit('Release tag must match project version')
    if args.runtime:build(args.runtime,args.zip,args.date)
    catalog(args.repo,args.zip,args.manifest,args.date)
