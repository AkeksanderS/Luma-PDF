"""Generate a CycloneDX inventory of NuGet dependencies, not a binary audit."""
from pathlib import Path
import xml.etree.ElementTree as ET
import json, sys, shutil, os
out=Path(sys.argv[1]); out.mkdir(exist_ok=True,parents=True)
assets=json.loads(Path('src/LumaPdf.App/obj/project.assets.json').read_text(encoding='utf-8-sig'))
root=Path(next(iter(assets['packageFolders'])))
components=[]
lines=['Luma PDF | NuGet inventory (including platform-specific dependencies)',
       'This list does not cover every bundled native subcomponent. See notices/ and upstream packages.']
for key,info in sorted(assets['libraries'].items()):
    if info['type']!='package': continue
    name,version=key.split('/')
    folder=root/info['path']
    meta=ET.parse(next(folder.glob('*.nuspec'))).find('{*}metadata')
    license=meta.findtext('{*}license') or meta.findtext('{*}licenseUrl') or 'See package'
    url=f'https://www.nuget.org/packages/{key}'
    lines.append(f'{key} | {license} | {url}')
    components.append({'type':'library','name':name,'version':version,'purl':f'pkg:nuget/{name}@{version}'})
    for item in folder.rglob('*'):
        if item.is_file() and any(word in item.name.lower() for word in ('notice','license','copying')):
            dest=out/'notices'/name/item.relative_to(folder)
            dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(item,dest)
(out/'THIRD-PARTY-NOTICES.txt').write_text('\n'.join(lines)+'\n',encoding='utf-8')
(out/'SBOM.json').write_text(json.dumps({'bomFormat':'CycloneDX','specVersion':'1.5','version':1,'components':components},indent=2),encoding='utf-8')
