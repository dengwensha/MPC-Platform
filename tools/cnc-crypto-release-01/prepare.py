"""Download content-pinned measurement inputs; never installs product dependencies."""
import hashlib, io, json, pathlib, tarfile, urllib.request, zipfile
ROOT=pathlib.Path(__file__).resolve().parent
DEST=ROOT/'deps'
DEST.mkdir(exist_ok=True)
receipt=[]
for spec in json.loads((ROOT/'dependencies.lock.json').read_text()):
    data=urllib.request.urlopen(spec['url'],timeout=45).read(64*1024*1024+1)
    if len(data)>64*1024*1024 or hashlib.sha256(data).hexdigest()!=spec['sha256']:
        raise RuntimeError('Content pin mismatch: '+spec['name'])
    if spec['name'].startswith('@noble/'):
        target=DEST/'node_modules'/spec['name']
        with tarfile.open(fileobj=io.BytesIO(data)) as archive:
            for m in archive.getmembers():
                if not m.isfile(): continue
                rel=pathlib.PurePosixPath(m.name).relative_to('package')
                if '..' in rel.parts or rel.is_absolute(): raise RuntimeError('Unsafe archive')
                f=target/rel;f.parent.mkdir(parents=True,exist_ok=True)
                f.write_bytes(archive.extractfile(m).read())
    elif 'files' in spec:
        z=zipfile.ZipFile(io.BytesIO(data))
        for entry,pin in spec['files'].items():
            b=z.read(entry)
            if hashlib.sha256(b).hexdigest()!=pin: raise RuntimeError('Binary pin mismatch')
            (DEST/pathlib.PurePosixPath(entry).name).write_bytes(b)
    else:
        (DEST/(spec['name']+'.json')).write_bytes(data)
    receipt.append({k:spec[k] for k in ('name','version','sha256')})
(DEST/'receipt.json').write_text(json.dumps(receipt,indent=2)+'\n')
(DEST/'staged-hashes.json').write_text(json.dumps({str(f.relative_to(DEST)):hashlib.sha256(f.read_bytes()).hexdigest() for f in DEST.rglob('*') if f.is_file() and f.name!='staged-hashes.json'},indent=2)+'\n')
