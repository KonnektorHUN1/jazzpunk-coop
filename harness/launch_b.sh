#!/bin/sh
# Launch client B and make sure it got past Unity startup. B sometimes exits silently right after
# "<RI> Input initialized." (no crash report, nothing in the Windows event log; cause unknown).
# If the B process disappeared without BepInEx starting, keep its Unity log and relaunch once.
# usage: . launch_b.sh <B dir> <outdir> <args...>   (sourced; B keeps running in the background)
BDIR=$1; BOUT=$2; shift 2
count() { tasklist 2>/dev/null | grep -ci '^jazzpunk.exe'; }
for attempt in 1 2; do
  before=$(count)
  ( cd "$BDIR" && rm -f BepInEx/LogOutput.log jazzpunk_Data/output_log.txt && ./jazzpunk.exe "$@" >/dev/null 2>&1 ) &
  w=0; started=0
  while [ $w -lt 60 ]; do
    sleep 2; w=$((w+2))
    if grep -q 'Chainloader startup complete' "$BDIR/BepInEx/LogOutput.log" 2>/dev/null; then started=1; break; fi
    [ $w -ge 6 ] && [ "$(count)" -le "$before" ] && break   # B process is gone
  done
  [ $started = 1 ] && break
  [ "$(count)" -gt "$before" ] && break                       # still running, just slow: don't start a second one
  echo "B exited during startup (attempt $attempt); Unity log kept"
  cp "$BDIR/jazzpunk_Data/output_log.txt" "$BOUT/B_failed_start_$attempt.log" 2>/dev/null
done
