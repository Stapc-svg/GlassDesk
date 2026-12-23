#!/bin/sh
# Makes the installer from a finished exe: build.sh EXE OUT.msi. Needs wixl (msitools).
cd "$(dirname "$0")" || exit 1
V=$(sed -n 's/^version = "\(.*\)"/\1/p' ../Cargo.toml | head -1)
exec wixl -a x64 -D Version="$V" -D Exe="$1" -D Icon="$(pwd)/../assets/GlassDesk.ico" -o "$2" GlassDeskRust.wxs
