import hashlib,json,os,pathlib,shutil,subprocess,sys,tempfile
root=pathlib.Path.cwd()
app,profile_app,probe,corpus,out=map(lambda x:pathlib.Path(x).resolve(),sys.argv[1:])
out.mkdir(parents=True,exist_ok=True)
manifest=json.loads((root/"docs/reviews/Tooling/evidence/M2-Manifest-v1-T3/Validation.json").read_text(encoding="utf-8"))
rows={r["InputName"]:r for r in manifest["Rows"]}
names=["T103_MULTIPLE_ISLANDS.step","P01-R02-InternalBoundaries.STEP","P01-R03-CurvedSurfaces.STEP"]
phase_names=["RowConstruction","ReverseIndex","FieldValidation","ContextValidation","Binding","PresentationOwnership","TargetData"]
def digest(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest().upper()
def semantic(r):
    return {k:v for k,v in r.items() if k not in ("Measurement","ApplicationAssemblySha256","ReaderAssemblySha256","IndependentCapturedSha256","IndependentPrecheck","IndependentPrecheckReason")}
report={"Sha":os.environ.get("GITHUB_SHA"),"Scope":"disposable instrumented TargetProducer; phase allocation only, cumulative process peak; no production acceptance","Cases":[],"Outcome":"FAIL"}
ok=True
try:
    with tempfile.TemporaryDirectory(prefix="ms07-target-profile-") as folder:
        temp=pathlib.Path(folder)
        for name in names:
            case={"InputName":name,"Trials":[],"Outcome":"FAIL"}
            report["Cases"].append(case)
            try:
                d=temp/name;d.mkdir()
                source=d/name
                if name.startswith("T"):
                    source.write_bytes(subprocess.check_output(["git","show","HEAD:tests/MPC.Tests/TestData/Step/Golden/"+name]))
                else:
                    matches=list(corpus.rglob(name))
                    if len(matches)!=1:raise RuntimeError("input-count")
                    shutil.copyfile(matches[0],source)
                expected=rows[name]
                if digest(source)!=expected["InputSha256"]:raise RuntimeError("input-hash")
                historical=json.loads((root/"docs/reviews/Tooling/evidence/M2-Target-v1/run-1"/(name+".json")).read_text(encoding="utf-8"))
                def run(binary,i,mode):
                    dest=temp/(name+"-"+str(i)+"-"+mode);dest.mkdir()
                    p=subprocess.run(["dotnet",str(probe),str(binary),str(d),str(dest),"target"],capture_output=True,timeout=120)
                    if p.returncode:raise RuntimeError(mode+"-exit:"+str(p.returncode))
                    snap=json.loads((dest/(name+".json")).read_text(encoding="utf-8"))
                    phases=[json.loads(line[len("MS07_PHASE "):]) for line in p.stderr.decode("utf-8").splitlines() if line.startswith("MS07_PHASE ")]
                    if mode=="profile":
                        if [x["Name"] for x in phases]!=phase_names:raise RuntimeError("phase-order")
                        if any(x["AllocatedBytes"]<0 or x["ElapsedMs"]<0 or x["PeakWorkingSetBytes"]<=0 for x in phases):raise RuntimeError("invalid-phase")
                    elif phases:raise RuntimeError("control-instrumented")
                    return snap,phases
                for i in range(5):
                    control,_=run(app,i,"control")
                    profile,phases=run(profile_app,i,"profile")
                    c,p,h=semantic(control),semantic(profile),semantic(historical)
                    def differences(a,b):
                        return sorted(k for k in a.keys()|b.keys() if k not in a or k not in b or a[k]!=b[k])
                    checks={"ControlVsProfileFields":differences(c,p),"ControlVsHistoryFields":differences(c,h),
                        "ReaderBinaryEqual":control["ReaderAssemblySha256"]==profile["ReaderAssemblySha256"],
                        "ApplicationBinaryDifferent":control["ApplicationAssemblySha256"]!=profile["ApplicationAssemblySha256"],
                        "InputAndCountEqual":control["InputSha256"]==expected["InputSha256"] and control["RecordCount"]==expected["RecordCount"]}
                    equal=not checks["ControlVsProfileFields"] and not checks["ControlVsHistoryFields"] and all(checks[k] for k in ("ReaderBinaryEqual","ApplicationBinaryDifferent","InputAndCountEqual"))
                    if not equal:print("EQUIVALENCE",name,i+1,json.dumps(checks,sort_keys=True),flush=True)
                    case["Trials"].append({"Iteration":i+1,"Equivalent":equal,"Checks":checks,"Control":control["Measurement"],"Profile":profile["Measurement"],"Phases":phases,"TargetStatus":control["TargetStatus"]})
                case_ok=all(x["Equivalent"] for x in case["Trials"]) and digest(source)==expected["InputSha256"]
                case["Outcome"]="PASS" if case_ok else "FAIL"
                ok &= case_ok
            except Exception as e:
                case["ErrorType"]=type(e).__name__
                if isinstance(e,RuntimeError):case["ErrorCode"]=str(e)
                ok=False
            print(name,case["Outcome"],case.get("ErrorCode",""),flush=True)
    report["Outcome"]="SCOPED_PASS" if ok and len(report["Cases"])==3 else "FAIL"
finally:
    (out/"TargetProfile.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
print("MS07 target profile",report["Outcome"],flush=True)
sys.exit(0 if report["Outcome"]=="SCOPED_PASS" else 1)
