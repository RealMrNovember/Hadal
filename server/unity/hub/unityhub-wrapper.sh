#!/bin/sh
# Hub re-registers itself as the unityhub:// handler with `Exec=unityhub %U`. This wrapper sits earlier in PATH than
# /usr/bin/unityhub and logs deep links.
# - Hub 3 (Electron) aborts as root without --no-sandbox, so the sign-in deep link silently died.
# - Hub 4 (gpui, since 2026-12) rejects --no-sandbox (prints its help, exits 255) and, in this container, also exits
#   255 straight away unless --debugMode is on; --debugMode only echoes diagnostics to the terminal.
case "$1" in unityhub://*) echo "$1" >> /tmp/hub-links.log ;; esac
case "$(/usr/bin/unityhub --version 2>/dev/null)" in
  "Unity Hub "[0-3].*) exec /usr/bin/unityhub --no-sandbox "$@" ;;
  *) exec /usr/bin/unityhub --debugMode "$@" ;;
esac
