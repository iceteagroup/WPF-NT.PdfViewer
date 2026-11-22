#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Builds the demo and runs it headless: it drives the viewer (sidebar panels, search, form filling, editing tools,
# redaction, saving, real mouse and keyboard input), writes PNGs to the folder (default artifacts/snapshots) and
# exits with 0 when every check passed.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
out="${1:-$root/artifacts/snapshots}"
dotnet build "$root/samples/PdfViewerDemo" -c Debug -v:q -nologo
dll="$(find "$root/samples/PdfViewerDemo/bin/Debug/net10.0" -name PdfViewerDemo.dll | head -1)"
dotnet "$dll" --snapshot "$out"
