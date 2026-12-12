#!/usr/bin/env bash
# Robustness soak (IMPLEMENTATION_PLAN P7). Plays one long run on the Quest against the console bridge's virtual
# bomb console, and every cycle breaks something, then checks the game paused, froze its timer and recovered:
#   1. the bomb console's USB is pulled out for 8 s          -> pause "BombConsoleLost", then carries on
#   2. the laptop bridge dies for 12 s (as the Wi-Fi dropping) -> pause "LaptopLost", reconnects, carries on
#   3. the Quest app is killed and started again              -> lobby offers the saved run; "resume" carries on
# Between breaks it solves the current puzzle, so the run goes through all five and starts again after the finale.
# The headset isn't touched (it stays awake, and isn't taken off: that pause cause needs a person).
#
# Usage (Git Bash, from anywhere; Bomboo Control must be closed, it holds the same ports):
#   ADB=/path/to/adb tools/robustness/soak.sh [minutes=60]
# Results: logs/soak/report.txt (one line per check), the bridge log in logs/soak/logs.
set -u
REPO=$(cd "$(dirname "$0")/../.." && pwd)
MINUTES=${1:-60}
ADB=${ADB:-adb}
OUT=$REPO/logs/soak
BRIDGE=$REPO/bridge/BombooBridge/bin/Debug/net8.0/BombooBridge.exe
APP=com.bomboo.game/com.unity3d.player.UnityPlayerGameActivity
CMDS=$OUT/cmds.txt
LOGDIR=$OUT/logs
REPORT=$OUT/report.txt
mkdir -p "$LOGDIR"; : > "$REPORT"; : > "$OUT/bridge-console.txt"; : > "$CMDS"
[ -x "$BRIDGE" ] || { echo "Build the bridge first: dotnet build bridge/BombooBridge"; exit 1; }

PASS=0; FAIL=0; BPID=""
say() { echo "$(date +%T) $*" | tee -a "$REPORT"; }
ok()  { PASS=$((PASS + 1)); say "  ok    $*"; }
bad() { FAIL=$((FAIL + 1)); say "  FAIL  $*"; }
cmd() { echo "$*" >> "$CMDS"; }
log() { ls -t "$LOGDIR"/bridge-*.log 2>/dev/null | head -1; }
# The latest STATE line, with its time: "HH:MM:SS.mmm STATE,…"
last() { grep "Q> STATE" "$(log)" 2>/dev/null | tail -1 | sed 's/ Q> / /'; }
# Fields of "time STATE,phase,exhibit,id,exstate,secs,difficulty,pause,errors,seed,saved"
f() { echo "$1" | cut -d' ' -f2 | cut -d, -f"$2"; }
secs_of() { f "$1" 6; }
at_of() { date -d "$(echo "$1" | cut -d' ' -f1 | cut -d. -f1)" +%s; }
# Waits up to $2 s for a STATE line matching the regex $1 (after the time); prints it.
wait_state() {
  local re=$1 t=$2 l="" i
  for ((i = 0; i < t * 2; i++)); do
    l=$(last); [[ $(echo "$l" | cut -d' ' -f2) =~ $re ]] && { echo "$l"; return 0; }
    sleep 0.5
  done
  echo "$l"; return 1
}
awake() { "$ADB" shell svc power stayon true >/dev/null 2>&1; "$ADB" shell am broadcast -a com.oculus.vrpowermanager.prox_close >/dev/null 2>&1; }

start_bridge() {
  touch "$CMDS"
  tail -n 0 -f "$CMDS" | "$BRIDGE" --virtual --logs "$LOGDIR" >> "$OUT/bridge-console.txt" 2>&1 &
  sleep 2
  BPID=$(powershell -NoProfile -Command "(Get-Process BombooBridge | Sort-Object StartTime | Select-Object -Last 1).Id")
}
stop_bridge() { [ -n "$BPID" ] && powershell -NoProfile -Command "Stop-Process -Id $BPID -Force" >/dev/null 2>&1; BPID=""; }
connected() { grep -c "Quest connected" "$(log)" 2>/dev/null || echo 0; }

begin_run() {
  cmd "goto 1"; sleep 2; cmd enter
  if wait_state '^STATE,Exhibit,1,Safe,Engaged' 20 >/dev/null; then ok "a new run at puzzle 1"; else bad "couldn't start a run: $(last)"; fi
}

# ---------- The breaks ----------

unplug_test() {
  say "Break: bomb console unplugged for 8 s"
  cmd unplug
  local a b
  if a=$(wait_state 'BombConsoleLost' 15); then ok "paused for the console ($(f "$a" 8))"; else bad "no console pause: $a"; return; fi
  sleep 8
  cmd plug
  if b=$(wait_state '^STATE,Exhibit,[1-5],[A-Za-z]+,[A-Za-z]+,[0-9]+,[A-Za-z]+,None,' 20); then
    ok "carried on after the replug"
    local d=$(( $(secs_of "$a") - $(secs_of "$b") ))
    if (( d >= -1 && d <= 2 )); then ok "the timer stood still (${d} s over 8 s)"; else bad "the timer moved ${d} s while paused"; fi
  else bad "still paused after the replug: $b"; fi
}

laptop_test() {
  say "Break: laptop bridge gone for 12 s"
  local a=$(last) killed b
  killed=$(date +%s)
  stop_bridge
  sleep 12
  local before=$(connected)
  start_bridge
  if b=$(wait_state '^STATE,Exhibit,[1-5],[A-Za-z]+,[A-Za-z]+,[0-9]+,[A-Za-z]+,None,' 40); then
    ok "the Quest reconnected and carried on (puzzle $(f "$b" 3))"
    # Before the break the timer ran; during it, it must not have (the Quest paused for LaptopLost).
    local ran=$(( killed - $(at_of "$a") ))
    local expect=$(( $(secs_of "$a") - ran ))
    local d=$(( expect - $(secs_of "$b") ))
    if (( d >= -3 && d <= 6 )); then ok "the timer stood still while the laptop was gone (off by ${d} s)"; else bad "the timer moved ${d} s more than expected over the outage"; fi
    grep -q "LaptopLost" <(tail -n 40 "$(log)") && ok "the Quest reported LaptopLost on reconnect" || say "  note  LaptopLost wasn't seen (it may have cleared before the first report)"
  else bad "no recovery after the bridge came back: $b"; fi
}

crash_test() {
  say "Break: the Quest app killed and started again"
  local a=$(last) ex b
  ex=$(f "$a" 3)
  "$ADB" shell am force-stop com.bomboo.game
  sleep 2
  "$ADB" shell am start -n $APP >/dev/null
  awake
  if b=$(wait_state "^STATE,Lobby,0,-,-,[0-9]+,[A-Za-z]+,[A-Za-z+]+,[0-9]+,[0-9]+,$ex\$" 60); then
    ok "the lobby offers the saved run at puzzle $ex"
    cmd resume
    if b=$(wait_state "^STATE,Exhibit,$ex," 15); then ok "resumed at puzzle $ex with $(secs_of "$b") s left"; cmd enter; sleep 2
    else bad "resume didn't carry on: $b"; fi
  else bad "no saved run offered after the crash: $b"; fi
}

# ---------- The run ----------

say "Soak for $MINUTES min"
start_bridge
"$ADB" logcat -c
"$ADB" shell am force-stop com.bomboo.game
"$ADB" shell am start -n $APP >/dev/null
awake
if wait_state '^STATE,Lobby' 60 >/dev/null; then ok "the Quest connected"; else bad "the Quest didn't connect"; stop_bridge; exit 1; fi
cmd "volume 0"; cmd "diff easy"; sleep 1
# A saved run from before would come back on the first crash: start clean.
begin_run

end=$(( $(date +%s) + MINUTES * 60 )); i=0; worst_fps=90
while (( $(date +%s) < end )); do
  i=$((i + 1)); awake
  s=$(last)
  [ "$(f "$s" 2)" = "Exhibit" ] || begin_run
  case $((i % 3)) in
    1) unplug_test ;;
    2) laptop_test ;;
    0) crash_test ;;
  esac
  cmd solve; sleep 3; cmd enter; sleep 3
  # The lowest frame rate of the last 20 s (not after a restart: its loading frames would count).
  fps="-"
  if (( i % 3 != 0 )); then
    fps=$("$ADB" logcat -d -s VrApi | grep -o "FPS=[0-9]*" | tail -20 | cut -d= -f2 | sort -n | head -1)
    [ -n "$fps" ] && (( fps < worst_fps )) && worst_fps=$fps
  fi
  say "cycle $i: $(f "$(last)" 2) $(f "$(last)" 3) $(f "$(last)" 4), $(secs_of "$(last)") s left, lowest fps of the last 20 s: ${fps:-?}"
done

exceptions=$("$ADB" logcat -d -s Unity | grep -ci "exception")
say "Done: $PASS checks passed, $FAIL failed, $i cycles; Unity exceptions: $exceptions; lowest fps seen: $worst_fps"
stop_bridge
kill $(jobs -p) 2>/dev/null
exit $(( FAIL > 0 ))
