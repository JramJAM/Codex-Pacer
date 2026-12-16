#!/bin/sh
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
    -resource:src/modern-color-schemes.json,modern-color-schemes.json \
    src/AppearanceChoice.cs src/AwakeWindow.cs src/Budget.cs src/CodexReader.cs \
    src/ModeChoice.cs src/PacingDisplay.cs src/Reading.cs src/RefreshPolicy.cs \
    src/SleepChoice.cs src/ThemeCatalog.cs src/WeeklyPace.cs
mcs "$@" -out:"$tmp/Pacer.Engine.dll" src/Linux/Engine.cs
mkdir -p "$runtime" "$out/app/docs/screenshots"
for module in appearance integration pacer placement style views; do
    cp "src/Linux/$module.py" "$runtime/"
done
sed 's/\*\*App\>/**app/g' README.md > "$out/app/README.md"
images=$(grep -oE 'docs/screenshots/[A-Za-z0-9_-]+\.png' README.md)
for image in $images; do
    cp "$image" "$out/app/docs/screenshots/"
done
cp jam-codex-pacer "$out/"
chmod 755 "$out/jam-codex-pacer"
mv "$tmp/Pacer.Engine.dll" "$runtime/Pacer.Engine.dll"
printf '%s\n' "$out/jam-codex-pacer"
if [ "$action" = test ]; then
    mcs "$@" -out:"$tmp/Checks.exe" tests/linux/Checks.cs tests/BudgetTests.cs \
        tests/WeeklyPaceTests.cs tests/ForecastTests.cs tests/AwakeWindowTests.cs tests/ReaderTests.cs
    mono "$tmp/Checks.exe" "$runtime/Pacer.Engine.dll"
    python3 -B tests/linux/check.py
fi
