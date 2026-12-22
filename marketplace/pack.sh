#!/bin/sh
# For GlassDesk's own widgets: turns marketplace/source/*.js into marketplace/widgets/*.glasswidget, then rebuilds the index.
cd "$(dirname "$0")/.." || exit 1
bad=0
for f in marketplace/source/*.js; do
  mono build/GlassDesk.exe --pack-widget "$f" "marketplace/widgets/$(basename "$f" .js).glasswidget" 2>/tmp/pack.err || { grep "\.js:" /tmp/pack.err; bad=1; }
done
[ $bad = 0 ] && python3 marketplace/build_index.py
