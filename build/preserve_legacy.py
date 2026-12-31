"""Read-only snapshot of the legacy source; never builds or edits the original."""
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

root = Path(__file__).resolve().parents[1]
legacy = root.parent / 'StartWithEverything'
dest = root / 'reference' / 'ccs-2.0.3'
if dest.exists():
    raise SystemExit('Snapshot exists; refusing to overwrite.')
dest.mkdir(parents=True)
files = [legacy / 'jiangyu.json', legacy / 'AGENTS.md', legacy / 'PROGRESS.md', legacy / 'ROADMAP.md']
files += list((legacy / 'code').glob('*.cs')) + list((legacy / 'code').glob('*.csproj'))
files += list((legacy / 'config').glob('*.json')) + list((legacy / 'tests').glob('*.cs')) + list((legacy / 'tests').glob('*.csproj'))
hashes = {}
for source in files:
    relative = source.relative_to(legacy)
    target = dest / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, target)
    hashes[str(relative)] = hashlib.sha256(source.read_bytes()).hexdigest()
release = root / 'CustomCampaignStart-2.0.3.zip'
legacy_release = legacy / 'dist' / release.name
report = {'legacyRoot': str(legacy), 'sourceHashes': hashes,
          'suppliedZipSha256': hashlib.sha256(release.read_bytes()).hexdigest(),
          'legacyZipSha256': hashlib.sha256(legacy_release.read_bytes()).hexdigest()}
with zipfile.ZipFile(release) as z:
    report['zipCrcError'] = z.testzip()
    report['zipFiles'] = z.namelist()
    report['zipManifests'] = {n: json.loads(z.read(n)) for n in z.namelist() if n.endswith('jiangyu.json')}
    report['zipDllHashes'] = {n: hashlib.sha256(z.read(n)).hexdigest() for n in z.namelist() if n.endswith('.dll')}
report['compiledDllHashes'] = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in (legacy / 'compiled' / 'code').glob('*.dll')}
(dest / 'provenance.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({k: v for k, v in report.items() if k not in ('sourceHashes', 'zipFiles')}, ensure_ascii=False, indent=2))
print(f'Preserved {len(files)} source/config/document files.')
