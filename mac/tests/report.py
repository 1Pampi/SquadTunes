"""Shows a report or a picture on the public page of the run, where it can be read without signing in. Each note there has room for 4096 letters."""
import base64
import re
import sys

name, path = sys.argv[1:]
if path.endswith(".txt"):
    with open(path, errors="replace") as f:
        lines = [l[:300] for l in f if re.search("PASS|FAIL|started|tap was|COST|error|^==|buttons|picture|Trace|rash|skips|shape", l)]
    text = "".join(lines)[:15000].replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
    start = ""
else:
    with open(path, "rb") as f:
        text = base64.b64encode(f.read()).decode()
    start = "PIC:%s:%d:"
for i in range(0, len(text), 3900):
    print("::notice title=%s-%d::%s%s" % (name, i // 3900, start % (name, i // 3900) if start else "", text[i:i + 3900]))
