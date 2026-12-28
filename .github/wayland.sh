#!/bin/bash
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
set -euo pipefail
# Xvfb gives Weston a virtual pointer and keyboard. GTK sees only Wayland.
export XDG_RUNTIME_DIR
XDG_RUNTIME_DIR=$(mktemp -d)
export WAYLAND_DISPLAY=pacer-test
weston --backend=x11-backend.so --width=1920 --height=1080 \
    --socket="$WAYLAND_DISPLAY" --idle-time=0 --no-config &
compositor=$!
trap 'kill "$compositor" 2>/dev/null || true; wait "$compositor" || true; rmdir "$XDG_RUNTIME_DIR"' EXIT
for _ in {1..100}; do
    if [[ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ]]; then
        env -u DISPLAY PATH="/usr/bin:$PATH" GDK_BACKEND=wayland /usr/bin/python3 -B tests/linux/check.py
        exit 0
    fi
    kill -0 "$compositor"
    sleep 0.1
done
echo "Wayland compositor failed to start" >&2
exit 1
