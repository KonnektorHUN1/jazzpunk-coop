"""Show what differs between A's and B's final fingerprint for each mismatched object.
usage: python -I diff_sigs.py <outdir>"""
import os, sys
out = sys.argv[1]
def sigs(f):
    d = {}
    for ln in open(os.path.join(out, f)).read().splitlines():
        if ln.startswith("SIG "):
            p = ln[4:].split("\t")
            if len(p) == 3: d[p[0]] = (p[1], p[2])
    return d
a, b = sigs("A.txt"), sigs("B.txt")
for oid, (ab, aa) in a.items():
    if oid not in b or ab == aa: continue
    bb, ba = b[oid]
    if aa == ba: continue
    print("==", oid)
    A, B = aa.split(";"), ba.split(";")
    if len(A) != len(B): print("   node count A=%d B=%d" % (len(A), len(B)))
    for x, y in zip(A, B):
        if x != y: print("   A:", x[:110]); print("   B:", y[:110])
