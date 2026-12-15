#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
action=${1:-build}
out=bin/linux
mkdir -p "$out"
tmp=$(mktemp -d "$out/build.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
set -- -warnaserror -define:LINUX -r:System.Web.Extensions -r:System.Drawing \
    -resource:App/modern-color-schemes.json,modern-color-schemes.json \
    App/AppearanceChoice.cs App/AwakeWindow.cs App/Budget.cs App/CodexReader.cs \
    App/ModeChoice.cs App/PacingDisplay.cs App/Reading.cs App/RefreshPolicy.cs \
    App/SleepChoice.cs App/ThemeCatalog.cs App/WeeklyPace.cs
mcs "$@" -out:"$tmp/Pacer.Engine.dll" App/Linux/Engine.cs
mv "$tmp/Pacer.Engine.dll" "$out/Pacer.Engine.dll"
if [ "$action" = test ]; then
    mcs "$@" -out:"$tmp/Checks.exe" tests/linux/Checks.cs tests/BudgetTests.cs \
        tests/WeeklyPaceTests.cs tests/ForecastTests.cs tests/AwakeWindowTests.cs tests/ReaderTests.cs
    mono "$tmp/Checks.exe"
    python3 -B tests/linux/check.py
fi
