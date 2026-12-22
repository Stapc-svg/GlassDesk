#!/bin/sh
# Builds GlassDesk together with the tests and runs them (needs mono and a screen; Xvfb is fine).
# Uses an empty home folder, so your own GlassDesk settings are never touched.
cd "$(dirname "$0")/.." || exit 1
RES=$(for f in marketplace/index.json marketplace/widgets/*.glasswidget; do printf -- "-resource:%s,GlassDesk.market.%s " "$f" "$(basename "$f")"; done)
T=$(mktemp -d)
mcs -nowarn:0169,0414,0649,0162,0219,0168,0618,0108,0114,0067 -langversion:5 -main:GlassDesk.ScriptTests -optimize+ -sdk:4.5 -r:System.Windows.Forms,System.Drawing,System.Core,System.Management,Microsoft.VisualBasic $RES -out:"$T/tests.exe" src/*.cs tests/*.cs 2>&1 | grep -v warning
HOME="$T" XDG_CONFIG_HOME="$T" mono "$T/tests.exe"; R=$?
rm -rf "$T"; exit $R
