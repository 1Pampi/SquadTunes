"""Says where the app crashed, if it did."""
import glob
import json
import os
import time

time.sleep(3)
for path in glob.glob(os.path.expanduser("~/Library/Logs/DiagnosticReports/SquadTunes*.ips")):
    with open(path, errors="replace") as f:
        report = json.loads(f.read().split("\n", 1)[1])
    print("crash:", report.get("exception"), report.get("termination", {}).get("indicator"), str(report.get("asi"))[:300])
    frames = report.get("lastExceptionBacktrace") or report["threads"][report.get("faultingThread", 0)]["frames"]
    for f in frames[:14]:
        print("crash at:", f.get("symbol", "?")[:140], f.get("sourceFile", ""), f.get("sourceLine", ""))
    os.remove(path)
