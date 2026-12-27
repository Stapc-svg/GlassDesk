#!/bin/bash
# Installs GlassDesk from the Snap Store on a real Ubuntu, updates it to the test ("edge") version or to the file in $2, and takes pictures.
bad=0; say() { echo "RESULT $*"; }
pic() { import -window root /tmp/$1.png; convert /tmp/$1.png -resize 1280x -quality 80 /tmp/$1.jpg; echo "::group::$1"; base64 -w 6000 /tmp/$1.jpg | sed "s/^/PIC $1 /"; echo "::endgroup::"; }
export DISPLAY=:77 XDG_RUNTIME_DIR=/run/user/$(id -u) XDG_SESSION_TYPE=x11 XDG_CURRENT_DESKTOP=GNOME LANG=C.UTF-8
sudo loginctl enable-linger "$USER"; sleep 3; export DBUS_SESSION_BUS_ADDRESS=unix:path=$XDG_RUNTIME_DIR/bus
mkdir -p ~/Desktop ~/Pictures; cd ~/Desktop; echo hi > "Trip plan.pdf"; echo hi > Ideas.txt; echo hi > "Packing list.txt"; mkdir -p Projects Travel; for n in Hills Sunset; do convert "$OLDPWD/docs/tools/wallpaper.jpg" -resize 640x $n.png; done; cd - >/dev/null; cp ~/Desktop/*.png ~/Pictures
Xvfb :77 -screen 0 1920x1080x24 >/dev/null 2>&1 & sleep 3; openbox >/dev/null 2>&1 & sleep 1; feh --no-fehbg --bg-fill docs/tools/wallpaper.jpg; echo "wallpaper: $?"; picom --backend xrender --no-use-damage >/dev/null 2>&1 & sleep 2
start() { timeout 900 snap run glassdesk "$@" >> /tmp/out.txt 2>&1 & }
count() { pgrep -fc "python3 -m glassdesk"; }
sudo snap install glassdesk --channel="${1:-stable}"; snap info glassdesk | sed -n '/channels/,$p'; say "stable $(snap run glassdesk --version 2>/dev/null)"
start; sleep 25; say "stable running $(count)"; pic s1-stable
S=$(ls -d ~/snap/glassdesk/*/.config/glassdesk/settings.json 2>/dev/null | head -1); echo "settings: $S"
snap run glassdesk --quit; sleep 3; pkill -f "python3 -m glassdesk"; sleep 2
python3 - "$S" <<'P'
import json,sys
d=json.load(open(sys.argv[1])); d["note_text"]="Keep me"; json.dump(d,open(sys.argv[1],"w"))
P
if [ -n "$2" ]; then sudo snap install --dangerous "$2"; else sudo snap refresh glassdesk --edge; fi
V=$(snap run glassdesk --version 2>/dev/null); say "new $V"; [ "$V" = "GlassDesk $(sed -n 's/^VERSION = "\(.*\)"/\1/p' linux/glassdesk/core.py)" ] || bad=1
start; sleep 25; N=$(count); say "new running $N"; [ "$N" -ge 1 ] || bad=1; pic s2-updated
S=~/snap/glassdesk/current/.config/glassdesk/settings.json; [ -f $S ] || say "WRONG no settings file"; ! ls ~/snap/glassdesk/*/.config/glassdesk/settings.json | grep -q . || grep -q "Keep me" $S && say "settings kept" || say "no settings from before (the old version did not start)"
snap run glassdesk --settings; sleep 4; N=$(count); say "second start leaves $N"; [ "$N" -eq 1 ] || bad=1
snap run glassdesk --quit; sleep 4; say "after --quit $(count)"; pkill -f "python3 -m glassdesk"; sleep 2
python3 - $S <<'P'
import json,sys
d=json.load(open(sys.argv[1])); d.update(dock_on=True,topbar_on=True,mac_asked=True,last_version="3.3.1",show_clip=False,show_quote=False,show_github=False,show_quick=False,show_network=False,glass_style="liquid",look="glassdesk",theme="dark"); json.dump(d,open(sys.argv[1],"w"))
P
start; sleep 25; pic s3-dock; snap run glassdesk --settings; sleep 6; pic s4-settings
snap run glassdesk --spotlight; sleep 4; pic s5-spotlight; N=$(count); say "still running $N"; [ "$N" -ge 1 ] || bad=1
snap run glassdesk --quit; sleep 4; (timeout 60 snap userd --autostart >/tmp/auto.txt 2>&1 &); sleep 15; N=$(count); say "started at login $N"; [ "$N" -eq 1 ] || bad=1; cat /tmp/auto.txt
echo "--- output"; sort /tmp/out.txt | uniq -c | sort -rn | head -40; echo "--- log"; find ~/snap/glassdesk -name "*.log" | xargs -r tail -n 40
echo "--- refused by the sandbox"; sudo journalctl -k --no-pager | grep -a 'apparmor="DENIED"' | grep glassdesk | sed 's/.*operation=/operation=/; s/pid=[0-9]* //' | sort | uniq -c | sort -rn | head -30
ls -la ~/snap/glassdesk/current/.config/autostart; cat ~/snap/glassdesk/current/.config/autostart/*; snap connections glassdesk; [ -f $S ] || bad=1; exit $bad
