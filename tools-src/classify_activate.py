"""Static census of 'Activate' receivers in decompiled Assembly-CSharp.
Follows same-class method calls (and Invoke/SendMessage/iTween "oncomplete" names) from Activate()
transitively and flags what they touch. Also catches player references cached in fields (usually in Start).
usage: python -I classify_activate.py <decomp/Assembly-CSharp> <out.tsv> [--debug ClassName]"""
import os
import re
import sys
from collections import Counter

src, out = sys.argv[1], sys.argv[2]
debug = sys.argv[4] if len(sys.argv) > 4 and sys.argv[3] == "--debug" else None

PLAYER_GETTERS = r"JazzTool\.Get(?:Player|PlayerTrans|PlayerCamObj|PlayerCamTrans|CarryCamTrans|CarryCamObj|HighestCam|Item)\("
FLAGS = {
    "level": r"Application\.LoadLevel|\"LoadLevel\"|Trigger_Level|LoadLevelSelected",
    "item": r"ItemManager\.|MissionItem|\"Main Camera/|/Main Camera|PickUp|Pickup",
    "player": PLAYER_GETTERS + r"|PlayerController|\"/Player\"|GameObject\.Find\(\"Player\"|FPSInputController|CharacterMotor"
              r"|MouseLook|SetPlayerInteractivity|\"FreezePlayer|\"UnfreezePlayer|\"LockPlayer|\"UnlockPlayer|Camera\.main|\"/Main Camera\"",
    "save": r"PSSaveLoad|ES2\.|PlayerPrefs\.Set",
    "random": r"\bRandom\.",
    "ui": r"OnGUI|GUITexture|guiTexture|ObjectivesMenu|DialogGen|Subtitle",
}
CACHE_RX = re.compile(r"(\w+)\s*=\s*(?:" + PLAYER_GETTERS + r"|GameObject\.Find\(\"/?(?:Player|Main Camera)[\"/]|Camera\.main)")
METH_RX = re.compile(r"^\t(?:public |private |protected |internal )?(?:static )?(?:override |virtual )?[\w<>\[\],. ]+? (\w+)\(([^)]*)\)\s*$", re.M)
CALL_NAMES_RX = re.compile(r"(?:Invoke|InvokeRepeating|StartCoroutine|SendMessage|BroadcastMessage)\(\"(\w+)\"|\"(?:oncomplete|onupdate|onstart)\",\s*\"(\w+)\"")


def methods(text):
    res = {}
    ms = list(METH_RX.finditer(text))
    for i, m in enumerate(ms):
        end = ms[i + 1].start() if i + 1 < len(ms) else len(text)
        res[m.group(1)] = res.get(m.group(1), "") + text[m.end():end]
    return res


rows = []
for f in sorted(os.listdir(src)):
    if not f.endswith(".cs"):
        continue
    t = open(os.path.join(src, f), encoding="utf-8", errors="replace").read()
    if not re.search(r"\bvoid Activate\(", t):
        continue
    ms = methods(t)
    seen, todo, body = set(), ["Activate"], ""
    while todo:
        n = todo.pop()
        if n in seen or n not in ms:
            continue
        seen.add(n)
        b = ms[n]
        body += b
        todo += [c for c in re.findall(r"\b(\w+)\(", b) if c in ms]
        for a, c in CALL_NAMES_RX.findall(b):
            for x in (a, c):
                if x in ms:
                    todo.append(x)
    flags = [k for k, rx in FLAGS.items() if re.search(rx, body)]
    cached = set(CACHE_RX.findall(t))
    cached.discard("parent")  # "transform.parent = JazzTool..." is a use, not a cache
    if cached and "player" not in flags and any(re.search(r"\b" + re.escape(v) + r"\b", body) for v in cached):
        flags.append("player")
    # Cached player used by any other method (e.g. Update chasing the player after Activate set a state flag).
    if cached and "player" not in flags:
        other = "".join(b for n, b in ms.items() if n not in ("Start", "Awake", "OnEnable"))
        if any(re.search(r"\b" + re.escape(v) + r"\b", other) for v in cached - {"parent"}):
            flags.append("player-later")
    cls = "level" if "level" in flags else "player" if ("item" in flags or "player" in flags or "player-later" in flags) else "world"
    name = f[:-3]
    if name == debug:
        print("methods found:", sorted(ms)); print("followed:", sorted(seen)); print("cached player fields:", cached); print("flags:", flags)
    rows.append((name, cls, ",".join(flags), len(seen)))

with open(out, "w") as o:
    o.write("class\tpolicy\tflags\tmethods_followed\n")
    for r in rows:
        o.write("\t".join(map(str, r)) + "\n")
print(Counter(r[1] for r in rows), "total", len(rows))
