#!/bin/sh
# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

set -eu
cd "$(dirname "$0")/.."
umask 077
action=${1:-build}
out="dist/linux/JAM Codex Pacer"
runtime="$out/app/Linux"
if [ -d "$out" ] && find "$out" -maxdepth 1 -iname app ! -name app | grep -q .; then
    echo "Move the legacy output aside before rebuilding into a fresh directory." >&2
    exit 1
fi
mkdir -p build
tmp=$(mktemp -d "build/linux.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
set -- -warnaserror -define:LINUX -r:System.Web.Extensions -r:System.Drawing \
    src/AssemblyInfo.cs src/AllowanceTime.cs src/AppearanceChoice.cs src/Budget.cs src/CodexReader.cs \
    src/ModeChoice.cs src/OneTimeReset.cs src/PacingDisplay.cs src/Reading.cs src/RefreshPolicy.cs src/ResetInput.cs \
    src/ThemeCatalog.cs src/ThemeJson.cs src/ThemeLibrary.cs src/TrayHint.cs src/WeeklyPace.cs
mcs "$@" -out:"$tmp/Pacer.Engine.dll" src/Linux/Engine.cs
mkdir -p "$out/app/assets" "$runtime" "$out/app/docs/screenshots"
for module in allowance appearance integration license_view pacer placement style views; do
    cp "src/Linux/$module.py" "$runtime/"
done
# Only a fresh installation gets the packaged defaults. Preserve local edits.
themes="$out/app/assets/JAM Themes.json"
if [ ! -e "$out/jam-codex-pacer" ] && [ ! -e "$themes" ] && [ ! -L "$themes" ]; then
    cp "assets/JAM Themes.json" "$themes"
fi
cp LICENSE "$out/app/LICENSE"
sed 's/\*\*App\>/**app/g' README.md > "$out/app/README.md"
# Git archive expands the commit ID only for a committed snapshot.
source_url=$(cat tools/source-url.txt)
if printf '%s\n' "$source_url" | grep -Eq '/[0-9a-f]{40}\.zip$'; then
    printf '\n[Download the source code for this build](%s)\n' "$source_url" >> "$out/app/README.md"
fi
images=$(grep -oE 'docs/screenshots/[A-Za-z0-9_-]+\.png' README.md)
for image in $images; do
    cp "$image" "$out/app/docs/screenshots/"
done
cp jam-codex-pacer "$out/"
chmod 755 "$out/jam-codex-pacer"
mv "$tmp/Pacer.Engine.dll" "$runtime/Pacer.Engine.dll"
printf '%s\n' "$out/jam-codex-pacer"
if [ "$action" = test ]; then
    cmp "assets/JAM Themes.json" "$out/app/assets/JAM Themes.json"
    mcs "$@" -define:TEST -out:"$tmp/Checks.exe" tests/linux/Checks.cs tests/ThemeCatalogTests.cs tests/BudgetTests.cs \
        tests/WeeklyPaceTests.cs tests/ForecastTests.cs tests/ReaderTests.cs
    mono "$tmp/Checks.exe" "$runtime/Pacer.Engine.dll"
    python3 -B tests/linux/check.py
fi
