#!/usr/bin/env python3
import argparse, hashlib, json, zipfile, xml.etree.ElementTree as ET
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('zip',type=Path);p.add_argument('version');a=p.parse_args()
name=f'HuyVo.Captovix-{a.version}-full.nupkg';required=[name,'HuyVo.Captovix-win-Setup.exe','RELEASES','assets.win.json','releases.win.json']
with zipfile.ZipFile(a.zip) as z:
    assert len(z.namelist())==len(set(z.namelist())), 'Duplicate ZIP entries'
    assert all(n in z.namelist() and z.getinfo(n).file_size>0 for n in required),'Missing/empty asset'
    assert z.testzip() is None,'Outer ZIP CRC failure'
    feed=json.loads(z.read('releases.win.json').decode('utf-8-sig'));full=next(x for x in feed['Assets'] if x['FileName']==name and x['Version']==a.version and x['Type']=='Full')
    h=hashlib.sha256();sha1=hashlib.sha1()
    with z.open(name) as f:
        for b in iter(lambda:f.read(1024*1024),b''):h.update(b);sha1.update(b)
    assert h.hexdigest().lower()==full['SHA256'].lower() and sha1.hexdigest().lower()==full['SHA1'].lower() and full['Size']==z.getinfo(name).file_size,'Feed hash/size mismatch'
    rows=[x.split() for x in z.read('RELEASES').decode('utf-8-sig').splitlines() if x.strip()];assert any(len(x)==3 and x[0].lower()==sha1.hexdigest() and x[1]==name and int(x[2])==full['Size'] for x in rows),'Legacy feed mismatch'
    assets=json.loads(z.read('assets.win.json').decode('utf-8-sig'));assert {name,'HuyVo.Captovix-win-Setup.exe'}<={x['RelativeFileName'] for x in assets},'Assets mismatch'
    with z.open('HuyVo.Captovix-win-Setup.exe') as f:assert f.read(2)==b'MZ','Installer not PE'
    # Validate embedded package independently without keeping hundreds of MB in memory.
    import tempfile, shutil
    with tempfile.TemporaryFile() as tmp:
        with z.open(name) as f:shutil.copyfileobj(f,tmp)
        tmp.seek(0)
        with zipfile.ZipFile(tmp) as pkg:
            assert pkg.testzip() is None,'Nupkg CRC failure'
            spec=ET.fromstring(pkg.read(next(n for n in pkg.namelist() if n.endswith('.nuspec'))));fields={x.tag.rsplit('}',1)[-1]:x.text for x in spec.iter()};assert fields['id']=='HuyVo.Captovix' and fields['version']==a.version,'Package identity mismatch'
print('PASS: update assets, SHA256/SHA1, manifests, ZIP CRC and package identity')
