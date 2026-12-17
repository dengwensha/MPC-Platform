import hashlib, json, os, pathlib, subprocess, sys, tempfile, shutil
root = pathlib.Path.cwd()
probe, corpus, output = [pathlib.Path(x).resolve() for x in sys.argv[1:]]
output.mkdir(parents=True, exist_ok=True)
manifest = json.loads((root / "docs/reviews/Tooling/evidence/M2-Manifest-v1-T3/Validation.json").read_text(encoding="utf-8"))
rows = {r["InputName"]: r for r in manifest["Rows"]}
names = ["T103_MULTIPLE_ISLANDS.step", "P01-R02-InternalBoundaries.STEP", "P01-R03-CurvedSurfaces.STEP"]
def digest(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest().upper()
report = {"Sha":os.environ.get("GITHUB_SHA"),"ProbeSha256":digest(probe),"Scope":"tooling reconstruction of reader phases; process peak is cumulative, not phase-local; no product decision","Cases":[],"Outcome":"FAIL"}
ok = True
try:
    with tempfile.TemporaryDirectory(prefix="ms07-profile-") as folder:
        temp=pathlib.Path(folder)
        for name in names:
            case={"InputName":name,"Trials":[],"Outcome":"FAIL"}
            report["Cases"].append(case)
            try:
                dest=temp/name
                if name.startswith("T"):
                    dest.write_bytes(subprocess.check_output(["git","show","HEAD:tests/MPC.Tests/TestData/Step/Golden/"+name]))
                else:
                    matches=list(corpus.rglob(name))
                    if len(matches)!=1: raise RuntimeError("input-count")
                    shutil.copyfile(matches[0],dest)
                expected=rows[name]
                if digest(dest)!=expected["InputSha256"]: raise RuntimeError("input-hash")
                def run(mode):
                    p=subprocess.run(["dotnet",str(probe),str(dest),mode],capture_output=True,timeout=120)
                    if p.returncode: raise RuntimeError("probe-exit:"+str(p.returncode))
                    result=json.loads(p.stdout)
                    if result["InputSha256"]!=expected["InputSha256"] or result["RecordCount"]!=expected["RecordCount"]: raise RuntimeError("identity-or-count")
                    if any(x["AllocatedBytes"]<0 or x["PeakWorkingSetBytes"]<=0 or x["ElapsedMs"]<0 for x in result["Phases"]): raise RuntimeError("invalid-measurement")
                    return result
                for i in range(5):
                    control=run("control")
                    profile=run("phases")
                    equal=all(control[k]==profile[k] for k in ("Fingerprint","RecordCount","DiagnosticCount","ReaderAssemblySha256","Runtime"))
                    case["Trials"].append({"Iteration":i+1,"Control":control,"Profile":profile,"Equivalent":equal})
                case_ok=all(t["Equivalent"] for t in case["Trials"]) and len({t["Profile"]["Fingerprint"] for t in case["Trials"]})==1 and digest(dest)==expected["InputSha256"]
                case["Outcome"]="PASS" if case_ok else "FAIL"
                ok &= case_ok
            except Exception as e:
                case["ErrorType"]=type(e).__name__
                if isinstance(e,RuntimeError): case["ErrorCode"]=str(e)
                ok=False
            print(name,case["Outcome"],case.get("ErrorCode",""),flush=True)
    report["Outcome"]="SCOPED_PASS" if ok and len(report["Cases"])==3 else "FAIL"
finally:
    (output/"Profile.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
print("MS07 profile",report["Outcome"])
sys.exit(0 if report["Outcome"]=="SCOPED_PASS" else 1)
