"""Offline synthetic R4 coverage QA. All generated files stay in this evidence directory."""
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess

qa = Path(__file__).resolve().parent
source = qa.parents[2] / "source" / "R4"
out = qa / "build"
out.mkdir(exist_ok=True)
unity_data = Path(os.environ.get("UNITY_EDITOR_DATA", "D:/unity_hub/6000.3.10f1/Editor/Data"))
env = {**os.environ, "TMP": str(out), "TEMP": str(out), "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
inputs = [source / "RgbTrialCoverage.cs", source / "RgbSessionCapture.cs",
          source / "SealCalibrationSession.cs", source / "FrameWriter" / "SealRgbFrameWriter.cs"]
contents = [p.read_bytes() for p in inputs]
hashes = {p.name:hashlib.sha256(data).hexdigest() for p,data in zip(inputs,contents)}
texts = [data.decode("utf-8-sig") for data in contents]
coverage, rgb, session, writer = texts

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()

def method(text, pattern):
    start = re.search(pattern, text)
    assert start, "missing " + pattern
    left = text.index("{", start.end())
    depth = 1
    for j in range(left+1, len(text)):
        depth += int(text[j]=="{") - int(text[j]=="}")
        if depth == 0:
            return text[left+1:j]
    raise RuntimeError(pattern)

stamp_dcl = re.search(r"\[Serializable\]\s*public struct SealFrameStamp\s*\{[^}]+\}", writer)
assert stamp_dcl, "no production stamp"
stamp_file = out / "SealFrameStamp.cs"
stamp_file.write_text("using System;\n" + stamp_dcl.group() + "\n", encoding="utf-8")
dotnet = str(unity_data/"NetCoreRuntime/dotnet.exe")
compiler = str(unity_data/"DotNetSdkRoslyn/csc.dll")
refs = unity_data/"MonoBleedingEdge/lib/mono/4.8-api"
exe = out/"CoverageFixture.exe"
subprocess.run([dotnet,compiler,"/nologo","/target:exe","/nostdlib+","/langversion:latest",
                "/reference:"+str(refs/"mscorlib.dll"),"/reference:"+str(refs/"System.dll"),
                "/out:"+str(exe),str(stamp_file),str(inputs[0]),str(qa/"CoverageFixture.cs")],
               check=True,cwd=qa,env=env)
result = subprocess.run([dotnet,"exec","--runtimeconfig",
                         str(unity_data/"DotNetSdkRoslyn/csc.runtimeconfig.json"),str(exe)],
                        cwd=qa,env=env,check=True,capture_output=True,text=True)
print(result.stdout.strip())
with (qa/"cases.tsv").open(encoding="utf-8-sig") as fd:
    cases = list(csv.DictReader(fd, delimiter="\t"))
assert len(cases)>=19

def ordered(text,*expressions):
    i = 0
    for pattern in expressions:
        match = re.search(pattern, text[i:], re.S)
        if not match: return False
        i += match.end()
    return True

finish=method(session,r"void FinishCurrentTrial\(double now\)")
begin=method(session,r"void BeginTrial\(double now\)")
endtrial=method(session,r"void EndTrial\(string reason\)")
record=method(session,r"void Record\(")
tick=method(rgb,r"public void Tick\(")
endrgb=method(rgb,r"public int FinishTrial\(")
loop=method(writer,r"void WriteLoop\(")
commit=method(writer,r"void Commit\(")
phase=method(session,r"void StartPhase\(")
frame=method(session,r"void LateUpdate\(")
checks = {
    "exit_dispatches_validation_before_advancing":ordered(frame,r"phase\s*==\s*Phase.Exit",r"validateEnd\s*=\s*now",r"FinishCurrentTrial\(now\)",r"return;"),
    "drain_updates_do_not_advance_or_write_more_rows":ordered(frame,r"if\s*\(validateEnd>=0\)",r"FinishCurrentTrial\(now\)",r"return;",r"rgb.Tick"),
    "failure_path_returns_before_only_index_increment":ordered(finish,r"rgb.FinishTrial\(validateEnd,now\)",r"if\s*\(result==0\)\s*return;",r"if\s*\(result<0\)\s*\{",r'EndTrial\("aborted-rgb-coverage"\)',r"return;\s*\}",r'EndTrial\("trial-complete"\)',r"\+\+index|index\+\+",r'Event\("session-complete"\)') and len(re.findall(r"\+\+index|index\+\+",session))==1,
    "separate_physical_attempt_and_raw_file":ordered(begin,r"attempt\+\+",r"recorder.Start\(folder\)",r"rgb.BeginTrial\(index\+1,attempt,now\)",r'Event\("trial-start"\)'),
    "phase_times_follow_real_cue_transitions":ordered(phase,r"rgb.Phase\(now\)",r"phaseStart\s*=\s*now",r'Event\("cue"\)'),
    "hand_clock_only_after_real_raw_and_feature_write":ordered(record,r"recorder.Write\(sample\)",r"features.WriteLine",r"rgb.JointRecorded\(frame.time\)"),
    "partial_attempt_files_preserved_on_abort":ordered(endtrial,r"recorder.Dispose\(\)",r"features\?\.Dispose\(\)",r"Event\(reason\)",r"active\s*=\s*false") and not re.search(r"File.Delete|Directory.Delete",endtrial),
    "accepted_after_TrySubmit_true": bool(re.search(r"if\s*\(writer.TrySubmit\([^;]+?\)\)\s*\{[^{}]*trialCoverage.Accepted\(stamp\)",tick)),
    "committed_source_is_writer_callback":bool(re.search(r"writer.FrameWritten\s*\+=\s*trialCoverage.Committed",tick)) and not re.search(r"trialCoverage.Committed\(stamp\)",tick),
    "callback_after_two_file_commit": ordered(commit,r'(?:WriteBytes|writeFrameBytes)\([^\n]*"frame.jpg"',r'(?:WriteBytes|writeFrameBytes)\([^\n]*"index.json"',r"Directory.Move\(stage,dest\)") and ordered(loop,r"Commit\(slot,jpg\)",r"committed\s*=\s*true",r"if\s*\(committed\)\s*NotifyWritten\(slot.stamp\)"),
    "headset_error_and_draining_propagate": ordered(endrgb,r"if\(!onHeadset\) return 1",r"trialCoverage.Check",r"writer\?\.LastError",r'draining"\) return 0',r'trialReports.WriteLine',r'passed"\s*\?\s*1\s*:\s*-1'),
}
assert all(sha(p)==hashes[p.name] for p in inputs),"production source changed during run; rerun"
report = dict(scope="offline host C# fixture, synthetic inputs; read-only call-order checks of actual Unity integration",
              runtime=result.stdout.strip(), stampSource=inputs[-1].name, files=hashes, callOrder=checks,
              syntheticHandEvidence="synthetic-hands.tsv", cases=cases)
(qa/"report.json").write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
assert all(checks.values()),[k for k,v in checks.items() if not v]
print("PASS",len(checks),"production source call-order checks")

