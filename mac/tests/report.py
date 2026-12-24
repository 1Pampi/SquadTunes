"""Shows a report or a picture on the public page of the run, where it can be read without signing in. Each note there has room for 4096 letters."""
import base64
import re
import sys

name, path = sys.argv[1:3]
first = int(sys.argv[3]) if len(sys.argv) > 3 else 0  # one step may write only ten notes
if path.endswith(".txt"):
    with open(path, errors="replace") as f:
        lines = [l[:300] for l in f if re.search("shape|PASS|FAIL|started|tap was|COST|error|^==|buttons|picture|Trace|rash|cut:", l)]
    text = "".join(lines)[:15000].replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
    start = ""
else:
    with open(path, "rb") as f:
        text = base64.b64encode(f.read()).decode()
    start = "PIC:%s:%d:"
for i in range(first * 3900, min(len(text), (first + 10) * 3900), 3900):
    print("::notice title=%s-%d::%s%s" % (name, i // 3900, start % (name, i // 3900) if start else "", text[i:i + 3900]))
