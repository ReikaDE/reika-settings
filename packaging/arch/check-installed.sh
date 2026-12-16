#!/bin/sh
# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Checks the installed package: its files and desktop entry, that the
# program and Skia's and HarfBuzz's libraries find every library they link
# to, and that the app starts and shows its first page on a headless
# reika-comp. CI runs it after installing the package; ROOT checks a
# package unpacked elsewhere, and REIKA_COMP names a compositor that is not
# installed.
#
# Without a compositor (reika-comp is not installed while its repository
# is private), the app is started without one and must get as far as
# connecting: that runs the program, but not Skia.
set -eu
root=${ROOT:-}
lib="$root/usr/lib/reika-settings"

for file in usr/bin/reika-settings usr/lib/reika-settings/reika-settings \
    usr/lib/reika-settings/libSkiaSharp.so usr/lib/reika-settings/libHarfBuzzSharp.so \
    usr/share/applications/org.reika.Settings.desktop \
    usr/share/licenses/reika-settings/GPL-3.0-or-later.txt; do
    [ -e "$root/$file" ] || { echo "missing: /$file" >&2; exit 1; }
done
# OnlyShowIn=Reika is not on freedesktop.org's list of desktops, which the
# validator reports; XDG_CURRENT_DESKTOP is Reika throughout, so it stays.
if command -v desktop-file-validate > /dev/null; then
    said=$(desktop-file-validate "$root/usr/share/applications/org.reika.Settings.desktop" \
        | grep -v 'key "OnlyShowIn" in group "Desktop Entry" contains an unregistered value "Reika"' || true)
    [ -z "$said" ] || { echo "$said" >&2; exit 1; }
fi
for file in "$lib"/reika-settings "$lib"/*.so; do
    if ldd "$file" | grep -q "not found"; then
        ldd "$file" >&2
        echo "$file: a library is missing" >&2
        exit 1
    fi
done

dir=$(mktemp -d)
pids=
trap 'for pid in $pids; do kill "$pid" 2>/dev/null || true; done; wait; rm -rf "$dir"' EXIT
mkdir -m 700 "$dir/run"
set -- env -i HOME="$dir" PATH=/usr/bin XDG_RUNTIME_DIR="$dir/run" XDG_CONFIG_HOME="$dir/config" \
    XDG_STATE_HOME="$dir/state" XDG_CURRENT_DESKTOP=Reika LANG=C.UTF-8 \
    DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent
comp=${REIKA_COMP:-/usr/bin/reika-comp}

if [ ! -x "$comp" ]; then
    # It ends with an exception (SIGABRT); its own sh keeps "Aborted" quiet.
    "$@" sh -c '"$@" > "$0" 2>&1; exit 0' "$dir/log" timeout 60 "$lib/reika-settings" 2>/dev/null
    grep -q "Unable to connect to Wayland display" "$dir/log" \
        || { cat "$dir/log" >&2; echo "reika-settings did not get as far as connecting" >&2; exit 1; }
    echo "reika-settings: the files and libraries are there; it runs as far as connecting"
    echo "skipped: the start on a compositor ($comp is not installed)"
    exit 0
fi

printf 'wait 60000\nquit\n' > "$dir/script"
"$@" "$comp" --backend headless --socket reika-package-check --no-xwayland --output 1280x720 \
    --script "$dir/script" > "$dir/comp.log" 2>&1 &
pids="$!"
for _ in $(seq 100); do [ -S "$dir/run/reika-package-check" ] && break; sleep 0.1; done
"$@" WAYLAND_DISPLAY=reika-package-check "$lib/reika-settings" --power-bus unix:path=/nonexistent \
    > "$dir/log" 2>&1 &
pids="$pids $!"
for _ in $(seq 600); do
    grep -q 'window mapped app_id="org.reika.Settings"' "$dir/state/reika/comp.log" 2>/dev/null && break
    sleep 0.1
done
grep -q 'window mapped app_id="org.reika.Settings"' "$dir/state/reika/comp.log" \
    || { cat "$dir/log" >&2; echo "reika-settings showed no window" >&2; exit 1; }
echo "reika-settings: the files and libraries are there; its window opens on reika-comp"
