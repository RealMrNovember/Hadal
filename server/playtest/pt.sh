#!/usr/bin/env bash
# Headless playtest of the Linux development player (unity.sh linux) on the test box (DL380 CT 160).
# The game runs on a virtual X display with software rendering and talks to the test gateway on this box.
#
#   pt.sh start [profile] [fresh]   start Xvfb + the game (profile = separate stored login; fresh=1 new guest)
#   pt.sh stop                      stop the game and the display
#   pt.sh shot [file]               screenshot (PNG) to stdout, or to a file
#   pt.sh tap X Y                   click at window pixel X,Y (540x1200 frame)
#   pt.sh drag X1 Y1 X2 Y2 [ms]     press, move, release (camera pans, sliders)
#   pt.sh key KEY                   send a key (xdotool name, e.g. Escape, Return)
#   pt.sh type TEXT                 type text into the focused field
#   pt.sh press X Y                 slow tap (base buildings need a held press)
#   pt.sh log [n]                   last lines of the player log
#
# PT_SLOT=2 runs a second, independent game on its own display (:98) and run directory, so two accounts can
# play against each other at once (PvP, reinforcements, alliance chat). Slot 1 is the default.
set -euo pipefail

SLOT="${PT_SLOT:-1}"
[[ "${SLOT}" =~ ^[1-4]$ ]] || { echo "PT_SLOT must be 1-4" >&2; exit 1; }
export DISPLAY=":$((100 - SLOT))"
PLAYER="${PLAYTEST_PLAYER:-/opt/playtest/linux/hadal.x86_64}"
RUN=/tmp/playtest
# Every slot needs its own PlayerPrefs file: two players sharing one overwrite each other's single-use refresh token
# on save, and the profile then falls back to a new guest account.
[[ "${SLOT}" == 1 ]] || { RUN="/tmp/playtest${SLOT}"; export HOME="/var/lib/playtest/slot${SLOT}" XDG_CONFIG_HOME="/var/lib/playtest/slot${SLOT}/.config"; mkdir -p "${XDG_CONFIG_HOME}"; }
LOG="${RUN}/player.log"
W=540 H=1200
mkdir -p "${RUN}"

window() { xdotool search --sync --onlyvisible --class hadal 2>/dev/null | head -1; }

case "${1:-}" in
  start)
    PROFILE="${2:-pt1}" FRESH="${3:-0}"
    "$0" stop >/dev/null 2>&1 || true
    Xvfb "${DISPLAY}" -screen 0 ${W}x${H}x24 -nolisten tcp >"${RUN}/xvfb.log" 2>&1 &
    echo $! >"${RUN}/xvfb.pid"
    sleep 1
    # Software OpenGL (llvmpipe): the box has no GPU.
    HADAL_GATEWAY_URL="${HADAL_GATEWAY_URL:-ws://127.0.0.1:19001/gateway}" \
    HADAL_AUTH_PROFILE="${PROFILE}" HADAL_FRESH_ACCOUNT="${FRESH}" \
    LIBGL_ALWAYS_SOFTWARE=1 \
      "${PLAYER}" -force-glcore -screen-fullscreen 0 -screen-width ${W} -screen-height ${H} -logFile "${LOG}" \
      >/dev/null 2>&1 &
    echo $! >"${RUN}/game.pid"
    for _ in $(seq 1 60); do [[ -n "$(window)" ]] && break; sleep 1; done
    wid="$(window)"; [[ -n "${wid}" ]] || { echo "no game window; see ${LOG}" >&2; exit 1; }
    xdotool windowmove "${wid}" 0 0 windowsize "${wid}" ${W} ${H}
    echo "started (window ${wid}, profile ${PROFILE}, fresh ${FRESH})"
    ;;
  stop)
    for p in game xvfb; do
      [[ -f "${RUN}/${p}.pid" ]] && kill "$(cat "${RUN}/${p}.pid")" 2>/dev/null || true
      rm -f "${RUN}/${p}.pid"
    done
    echo stopped
    ;;
  shot)
    if [[ -n "${2:-}" ]]; then import -window root "png:$2"; else import -window root png:-; fi
    ;;
  tap)
    # Unity only takes input while its window has the X focus.
    xdotool windowfocus "$(window)" mousemove "$2" "$3" click 1
    ;;
  press)
    xdotool windowfocus "$(window)" mousemove "$2" "$3" mousedown 1 sleep 0.15 mouseup 1
    ;;
  drag)
    ms="${6:-400}" steps=12
    xdotool windowfocus "$(window)" mousemove "$2" "$3" mousedown 1
    for i in $(seq 1 ${steps}); do
      xdotool mousemove $(( $2 + ($4 - $2) * i / steps )) $(( $3 + ($5 - $3) * i / steps )) sleep "$(awk "BEGIN{print ${ms}/1000/${steps}}")"
    done
    xdotool mouseup 1
    ;;
  key) xdotool key "$2" ;;
  type) xdotool type --delay 40 "$2" ;;
  log) tail -n "${2:-40}" "${LOG}" ;;
  *) sed -n '2,17p' "$0"; exit 1 ;;
esac
