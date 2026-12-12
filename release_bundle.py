"""Build the small versioned config package and public update manifest."""
from pathlib import Path
import argparse
import hashlib
import json
import re
import shutil
import zipfile

base = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument('--version', required=True)
parser.add_argument('--tag', required=True)
args = parser.parse_args()
assert re.fullmatch(r'[0-9]+(?:\.[0-9]+){1,3}(?:[+._-][A-Za-z0-9._-]+)?', args.version)
assert re.fullmatch(r'[A-Za-z0-9._-]+', args.tag)
out = base / 'dist' / 'release'
out.mkdir(parents=True, exist_ok=True)
package = out / 'GameAndFeelCS2Configs.zip'
files = sorted((base / 'payload' / 'cfg').glob('*.cfg'))
assert files and len(files) <= 64
manifest_files = []
with zipfile.ZipFile(package, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
    for path in files:
        data = path.read_bytes()
        assert len(data) < 8192
        assert re.fullmatch(r'fenix[A-Za-z0-9_.-]*\.cfg', path.name)
        entry = zipfile.ZipInfo('cfg/' + path.name, date_time=(2026, 1, 1, 0, 0, 0))
        entry.compress_type = zipfile.ZIP_DEFLATED
        archive.writestr(entry, data)
        manifest_files.append(dict(name=path.name, size=len(data), sha256=hashlib.sha256(data).hexdigest()))
manifest = dict(schema=1, version=args.version,
    package_url=f'https://github.com/PhoenixBodrov/CSGO/releases/download/{args.tag}/{package.name}',
    sha256=hashlib.sha256(package.read_bytes()).hexdigest(), files=manifest_files)
(out / 'release.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
shutil.copy2(base / 'dist' / 'GameAndFeelCS2Setup.exe', out / 'GameAndFeelCS2Setup.exe')
names = ['GameAndFeelCS2Setup.exe', 'GameAndFeelCS2Configs.zip', 'release.json']
(out / 'SHA256SUMS.txt').write_text(''.join(hashlib.sha256((out / name).read_bytes()).hexdigest() + '  ' + name + '\n' for name in names), encoding='ascii')
with zipfile.ZipFile(package) as archive:
    assert archive.testzip() is None
    assert len(archive.namelist()) == len(files)
print(json.dumps({'version': args.version, 'files': len(files), 'package_bytes': package.stat().st_size, 'output': str(out)}))
