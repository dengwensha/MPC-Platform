"""Offline dual key admission and cross-runtime measurement, not a product verifier."""
import argparse, csv, ctypes, hashlib, json, pathlib, platform, subprocess, sys
ROOT=pathlib.Path(__file__).resolve().parent
parser=argparse.ArgumentParser();parser.add_argument('--without-dotnet',action='store_true');args=parser.parse_args()
out=ROOT/'results';out.mkdir(exist_ok=True)
def read(p): return json.loads(pathlib.Path(p).read_text())
def write(p,v): pathlib.Path(p).write_text(json.dumps(v,indent=2)+'\n')
# Verify staged binaries even after preparation; no system-library fallback.
specs=read(ROOT/'dependencies.lock.json')
for rel,pin in read(ROOT/'deps/staged-hashes.json').items():
    if hashlib.sha256((ROOT/'deps'/rel).read_bytes()).hexdigest()!=pin:raise RuntimeError('Staged input changed: '+rel)
for s in specs:
    for entry,pin in s.get('files',{}).items():
        f=ROOT/'deps'/pathlib.PurePosixPath(entry).name
        if hashlib.sha256(f.read_bytes()).hexdigest()!=pin: raise RuntimeError('Staged binary changed: '+str(f))
native=ROOT/'deps'/('libsodium.dll' if sys.platform=='win32' else 'libsodium.so')
s=ctypes.CDLL(str(native));s.sodium_init.restype=ctypes.c_int
if s.sodium_init()<0:raise RuntimeError('sodium init failed')
s.sodium_version_string.restype=ctypes.c_char_p
if s.sodium_version_string()!=b'1.0.22':raise RuntimeError('Unexpected sodium version')
s.crypto_core_ed25519_is_valid_point.argtypes=[ctypes.c_void_p];s.crypto_core_ed25519_is_valid_point.restype=ctypes.c_int
s.crypto_sign_verify_detached.argtypes=[ctypes.c_void_p,ctypes.c_void_p,ctypes.c_ulonglong,ctypes.c_void_p];s.crypto_sign_verify_detached.restype=ctypes.c_int
vectors=read(ROOT/'vectors.json')['vectors'];nativeRows=[];cache={}
if len({v['id'] for v in vectors})!=len(vectors):raise RuntimeError('Duplicate vector ID')
# Validate vendored normalization against content-pinned upstream corpus.
wy=read(ROOT/'deps/wycheproof.json');ta=read(ROOT/'deps/taming.json')
source={}
for g in wy['testGroups']:
    for v in g['tests']:source['wycheproof-'+str(v['tcId'])]=(g['publicKey']['pk'],v['msg'],v['sig'],v['result']=='valid')
for i,v in enumerate(ta):source['taming-'+str(i)]=(v['pub_key'],v['message'],v['signature'],False)
for id,expected in source.items():
    matches=[v for v in vectors if v['id']==id]
    if len(matches)!=1 or tuple(matches[0][k] for k in ('key','message','signature','expected'))!=expected:raise RuntimeError('Vector normalization differs: '+id)
for v in vectors:
    k=bytes.fromhex(v['key']);m=bytes.fromhex(v['message']);sig=bytes.fromhex(v['signature'])
    if v['key'] not in cache:cache[v['key']]=len(k)==32 and s.crypto_core_ed25519_is_valid_point(ctypes.create_string_buffer(k))==1
    admitted=cache[v['key']]
    ok=admitted and len(sig)==64 and s.crypto_sign_verify_detached(ctypes.create_string_buffer(sig),ctypes.create_string_buffer(m),len(m),ctypes.create_string_buffer(k))==0
    nativeRows.append({'id':v['id'],'keyAdmitted':admitted,'verified':ok})
write(out/'native.json',nativeRows)
subprocess.run(['node',str(ROOT/'keys.mjs'),str(ROOT/'vectors.json'),str(out/'js.json')],check=True,timeout=120)
js=read(out/'js.json')
if any(a['id']!=b['id'] or a['keyAdmitted']!=b['keyAdmitted'] for a,b in zip(nativeRows,js)) or len(js)!=len(nativeRows):
    raise RuntimeError('Dual admission disagreement; trust store NOT emitted')
keys=sorted(k for k,ok in cache.items() if ok)
trust={'environment':'TEST-ONLY-NONPRODUCT','policy':'dual-admission-1','keys':keys}
write(out/'trust-store.json',trust)
dot=None
if not args.without_dotnet:
    subprocess.run(['dotnet','build',str(ROOT/'Verifier.csproj'),'-c','Release'],check=True,timeout=120)
    subprocess.run(['dotnet',str(ROOT/'bin/Release/net9.0/Verifier.dll'),str(ROOT/'vectors.json'),str(out/'trust-store.json'),str(out/'dotnet.json'),str(ROOT/'dependencies.lock.json')],check=True,timeout=120)
    dot=read(out/'dotnet.json')
    if len(dot)!=len(vectors):raise RuntimeError('Incomplete .NET output')
rows=[]
for i,v in enumerate(vectors):
    if js[i]['id']!=v['id'] or (dot is not None and dot[i]['id']!=v['id']):raise RuntimeError('Row identity mismatch')
    rows.append({'id':v['id'],'expected':v['expected'],'nativeAdmission':nativeRows[i]['keyAdmitted'],'jsAdmission':js[i]['keyAdmitted'],'native':nativeRows[i]['verified'],'dotnet':dot[i]['verified'] if dot is not None else 'NOT_RUN','js':js[i]['verified']})
write(out/'comparison.json',rows)
with (out/'comparison.csv').open('w',newline='') as f:
    w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
bad=[r for r in rows if r['native']!=r['expected'] or r['js']!=r['expected'] or (dot is not None and r['dotnet']!=r['expected'])]
versions={'python':sys.version,'node':subprocess.check_output(['node','--version'],text=True).strip(),'sodium':s.sodium_version_string().decode()}
if dot is not None:versions['dotnet']=subprocess.check_output(['dotnet','--info'],text=True)
write(out/'summary.json',{'platform':platform.platform(),'versions':versions,'vectors':len(rows),'mismatches':bad,'dotnet':'NOT_RUN' if dot is None else 'EXECUTED','status':'OBSERVATION_ONLY' if not bad else 'FAIL','contractConformance':False,'sourceGate':'BLOCKED: noble verify is cofactored; no strict-cofactorless acceptance claim','vectorsSha256':hashlib.sha256((ROOT/'vectors.json').read_bytes()).hexdigest(),'trustStoreSha256':hashlib.sha256((out/'trust-store.json').read_bytes()).hexdigest(),'dependencies':read(ROOT/'deps/receipt.json')})
print(json.dumps({'vectors':len(rows),'mismatches':len(bad),'dotnet':dot is not None,'details':bad[:8]}))
if bad:raise SystemExit(1)
