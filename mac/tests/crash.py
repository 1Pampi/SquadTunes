"""Says where the app crashed, if it did."""
import glob
import json
import os
import subprocess
import time

def reports():
    return [p for d in ("~/Library", "/Library") for p in glob.glob(os.path.expanduser(d + "/Logs/DiagnosticReports/**/SquadTunes*.ips"), recursive=True)]


for _ in range(20):
    if reports():
        break
    time.sleep(1)
else:
    print("crash: no report")
time.sleep(1)
for path in reports():
    with open(path, errors="replace") as f:
        report = json.loads(f.read().split("\n", 1)[1])
    print("crash:", report.get("exception"), report.get("termination", {}).get("indicator"), str(report.get("asi"))[:300])
    frames = report.get("lastExceptionBacktrace") or report["threads"][report.get("faultingThread", 0)]["frames"]
    for f in frames[:14]:
        print("crash at:", f.get("symbol", "?")[:140], f.get("sourceFile", ""), f.get("sourceLine", ""))
    subprocess.run(["sudo", "rm", path])
