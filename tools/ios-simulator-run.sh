#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Runs a built iOS demo in a booted simulator (macOS, Xcode): checks that the app bundle embeds the PDFium framework,
# installs and launches the app, waits for it to render, takes screenshots and keeps the app's log. Fails when the
# framework is missing or the app is no longer running.
#
#   tools/ios-simulator-run.sh <simulator udid> <path/to/App.app> <bundle id> <output folder>
set -euo pipefail
udid="$1" app="$2" bundle="$3" out="$4"
mkdir -p "$out"
echo "== app bundle"
find "$app" -maxdepth 3 | sed "s|$app|.|" | sort > "$out/bundle.txt"
grep -i -E "pdfium|Frameworks" "$out/bundle.txt" || true
if [ ! -f "$app/Frameworks/pdfium.framework/pdfium" ]; then
  echo "::error::$app/Frameworks/pdfium.framework/pdfium is missing: PDFium was not embedded"
  exit 1
fi
otool -L "$app/Frameworks/pdfium.framework/pdfium" | head -3 || true
echo "== install and launch"
xcrun simctl install "$udid" "$app"
xcrun simctl launch "$udid" "$bundle"
# The first launch compiles nothing (AOT at build), but loads WPF/WinForms and renders the first pages.
sleep 45
xcrun simctl io "$udid" screenshot "$out/1-launched.png"
sleep 30
xcrun simctl io "$udid" screenshot "$out/2-rendered.png"
xcrun simctl spawn "$udid" log show --last 5m --style compact --predicate "process == \"$(basename "$app" .app)\"" > "$out/app.log" 2>&1 || true
tail -40 "$out/app.log" || true
if ! xcrun simctl spawn "$udid" launchctl list | grep -q "$bundle"; then
  echo "::error::$bundle is not running any more (crashed?); see app.log"
  exit 1
fi
echo "== $bundle is running; screenshots in $out"
