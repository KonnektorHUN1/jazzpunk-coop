"""Static census of 'Activate' receivers in decompiled Assembly-CSharp.
Follows same-class method calls (and Invoke("X")) from Activate() transitively and flags what they touch.
usage: python -I classify_activate.py <decomp/Assembly-CSharp> <out.tsv>"""
import os, re, sys

src, out = sys.argv[1], sys.argv[2]
FLAGS = {
    "level": r"Application\.LoadLevel|\"LoadLevel\"|Trigger_Level|LoadLevelSelected",
    "item": r"ItemManager\.|MissionItem|\"Main Camera/|/Main Camera|PickUp|Pickup",
    "player": r"PlayerController|\"/Player\"|GameObject\.Find\(\"Player\"|FPSInputController|CharacterMotor|MouseLook|SetPlayerInteractivity|\"FreezePlayer|\"UnfreezePlayer|Camera\.main|\"/Main Camera\"",
    "save": r"PSSaveLoad|ES2\.|PlayerPrefs\.Set",
    "ui": r"OnGUI|GUITexture|guiTexture|ObjectivesMenu|DialogGen|Subtitle",
}
meth_re = re.compile(r"^\t(?:public |private |protected |internal )?(?:static )?(?:override |virtual )?[\w<>\[\],. ]+? (\w+)\(([^)]*)\)\s*$", re.M)

def methods(text):
    res = {}
    ms = list(meth_re.finditer(text))
    for i, m in enumerate(ms):
        start = m.end(); end = ms[i + 1].start() if i + 1 < len(ms) else len(text)
        res.setdefault(m.group(1), "")
        res[m.group(1)] += text[start:end]
    return res

rows = []
for f in sorted(os.listdir(src)):
    if not f.endswith(".cs"): continue
    t = open(os.path.join(src, f), encoding="utf-8", errors="replace").read()
    if not re.search(r"\bvoid Activate\(", t): continue
    ms = methods(t)
    seen, todo, body = set(), ["Activate"], ""
    while todo:
        n = todo.pop()
        if n in seen or n not in ms: continue
        seen.add(n); b = ms[n]; body += b
        for c in re.findall(r"\b(\w+)\(", b): 
            if c in ms: todo.append(c)
        for c in re.findall(r"(?:Invoke|InvokeRepeating|StartCoroutine|SendMessage)\(\"(\w+)\"", b):
            if c in ms: todo.append(c)
    flags = [k for k, rx in FLAGS.items() if re.search(rx, body)]
    cls = "level" if "level" in flags else "player" if ("item" in flags or "player" in flags) else "world"
    rows.append((f[:-3], cls, ",".join(flags), len(seen)))

with open(out, "w") as o:
    o.write("class\tpolicy\tflags\tmethods_followed\n")
    for r in rows: o.write("\t".join(map(str, r)) + "\n")
from collections import Counter
print(Counter(r[1] for r in rows), "total", len(rows))
