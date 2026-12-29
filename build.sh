#!/usr/bin/env bash
# Construit l'installateur et l'archive portable dans dist/. Nécessite : SDK .NET 10, nsis, zip.
set -euo pipefail
cd "$(dirname "$0")"

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
name="PilotePlus-$version"
rm -rf dist && mkdir -p "dist/$name"

dotnet publish src/PilotePlus -c Release -o "dist/$name"
cp NOTICES.txt "dist/$name/"
(cd dist && zip -qr9 "$name-portable.zip" "$name")
makensis -V2 -DVERSION="$version" -DSOURCE="$PWD/dist/$name" -DOUTPUT="$PWD/dist/$name-Setup.exe" installer/PilotePlus.nsi
rm -rf "dist/$name"
(cd dist && sha256sum "$name"* > "$name-SHA256.txt")
ls -lh dist
