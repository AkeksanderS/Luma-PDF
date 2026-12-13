"""Generate a local WinGet singleton draft from the final installer, not the portable ZIP."""
import hashlib, json, sys
from pathlib import Path
import xml.etree.ElementTree as ET

version=ET.parse('src/LumaPdf.App/LumaPdf.App.csproj').findtext('./PropertyGroup/Version')
setup=Path(sys.argv[1])
if setup.name != f'LumaPdf-Setup-{version}-win-x64.exe' or not setup.stat().st_size:
    raise ValueError('Expected the final setup EXE for this version')
identifier='AkeksanderS.LumaPDF'
repo='https://github.com/AkeksanderS/Luma-PDF'
with setup.open('rb') as stream:
    digest=hashlib.file_digest(stream,'sha256').hexdigest().upper()
manifest=f'''# yaml-language-server: $schema=https://aka.ms/winget-manifest.singleton.1.9.0.schema.json
PackageIdentifier: {identifier}
PackageVersion: {version}
PackageLocale: en-US
Publisher: Luma PDF
PackageName: Luma PDF
PackageUrl: {repo}
License: {json.dumps(sys.argv[2] if len(sys.argv)>2 else 'REVIEW-LICENSE-BEFORE-SUBMISSION')}
ShortDescription: Local PDF viewer and organizer for Windows.
InstallerType: inno
Scope: user
InstallerSwitches:
  Custom: /CURRENTUSER
Installers:
  - Architecture: x64
    InstallerUrl: {repo}/releases/download/v{version}/{setup.name}
    InstallerSha256: {digest}
ManifestType: singleton
ManifestVersion: 1.9.0
'''
out=Path('artifacts/winget');out.mkdir(parents=True,exist_ok=True)
(out/f'{identifier}.yaml').write_text(manifest,encoding='utf-8')
