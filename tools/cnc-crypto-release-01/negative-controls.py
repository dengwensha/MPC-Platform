import json,pathlib,subprocess,sys
root=pathlib.Path(__file__).resolve().parent
checks=[]
for name in ['libsodium.dll','NSec.Cryptography.dll','node_modules/@noble/curves/ed25519.js']:
    p=root/'deps'/name;old=p.read_bytes()
    try:
        p.write_bytes(old+b'changed')
        r=subprocess.run([sys.executable,str(root/'run.py'),'--without-dotnet'],capture_output=True,text=True,timeout=30)
        if r.returncode==0 or 'Staged input changed' not in r.stderr:raise RuntimeError('Pin control failed: '+name)
        checks.append({'name':name,'result':'EXPECTED_REJECTION'})
    finally:p.write_bytes(old)
(root/'results/negative-controls.json').write_text(json.dumps(checks,indent=2)+'\n')
print('3/3 content-pin negative controls rejected as expected')
