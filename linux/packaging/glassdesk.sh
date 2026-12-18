#!/bin/sh
# GlassDesk launcher (the .deb, the tar.gz and the AppImage all use it): finds the app files and a Python 3 that has GTK.
#
# Python is looked for in this order, and the first one that can load GTK and cairo is used:
#   1. $GLASSDESK_PYTHON, if you set it (for unusual setups)
#   2. python3 from your PATH (your default)
#   3. the system's own Python: /usr/bin/python3, /bin/python3, /usr/local/bin/python3
#   4. every python3.N in your PATH and in those folders, newest first
# So another Python that comes first in PATH (Homebrew/Linuxbrew, pyenv, Conda...) can't hide the system one (issue #58).
HERE="$(dirname "$(readlink -f "$0")")"
for d in "$GLASSDESK_HOME" "$HERE/../lib/glassdesk" "$HERE/../share/glassdesk" "$HERE"; do
  [ -n "$d" ] && [ -f "$d/glassdesk/app.py" ] && APPDIR="$(cd "$d" && pwd)" && break
done

# install.sh asks "is there a Python with GTK?" with --find-python (prints it, or exits 1 quietly)
FIND_ONLY=""
[ "$1" = "--find-python" ] && FIND_ONLY=1 && shift

GD_CHECK="import gi; gi.require_version('Gtk','3.0'); from gi.repository import Gtk; import cairo"
SEEN="|"
TRIED=""

# every python3.N we can find, newest first
versioned() {
  dirs="$PATH:/usr/bin:/bin:/usr/local/bin"
  old_ifs=$IFS
  IFS=:
  for d in $dirs; do
    [ -n "$d" ] || continue
    for f in "$d"/python3.[0-9] "$d"/python3.[0-9][0-9]; do
      [ -x "$f" ] && echo "$f"
    done
  done
  IFS=$old_ifs
}

try_python() {
  py="$1"
  shift
  [ -n "$py" ] || return 1
  case "$py" in
    */*) [ -x "$py" ] || return 1; full="$py" ;;
    *) full="$(command -v "$py" 2>/dev/null)" || return 1 ;;
  esac
  real="$(readlink -f "$full" 2>/dev/null || echo "$full")"
  case "$SEEN" in *"|$real|"*) return 1 ;; esac
  SEEN="$SEEN$real|"
  if "$full" -c "$GD_CHECK" >/dev/null 2>&1; then
    [ -n "$FIND_ONLY" ] && echo "$full" && exit 0
    [ -n "$GLASSDESK_DEBUG" ] && echo "GlassDesk: using $full" >&2
    exec env PYTHONPATH="$APPDIR${PYTHONPATH:+:$PYTHONPATH}" "$full" -m glassdesk "$@"
  fi
  TRIED="$TRIED
  $full ($("$full" --version 2>&1 | head -n 1))"
  return 1
}

for py in "$GLASSDESK_PYTHON" python3 /usr/bin/python3 /bin/python3 /usr/local/bin/python3; do
  try_python "$py" "$@"
done
for py in $(versioned | sed 's/.*python3\.\([0-9]*\)$/\1 &/' | sort -k1,1nr | cut -d' ' -f2-); do
  try_python "$py" "$@"
done

[ -n "$FIND_ONLY" ] && exit 1
MSG="GlassDesk needs Python 3 with GTK. Install it with one of these, then start GlassDesk again:

Ubuntu / Mint / Debian:  sudo apt install python3-gi python3-gi-cairo gir1.2-gtk-3.0
Fedora:                  sudo dnf install python3-gobject gtk3
Arch / Manjaro:          sudo pacman -S python-gobject gtk3
openSUSE:                sudo zypper install python3-gobject-Gdk typelib-1_0-Gtk-3_0"
if [ -n "$TRIED" ]; then
  MSG="$MSG

None of the Pythons found here could load GTK:$TRIED

If GTK works in another Python, start GlassDesk with GLASSDESK_PYTHON=/path/to/python3"
fi
echo "$MSG" >&2
if command -v zenity >/dev/null 2>&1; then zenity --error --title=GlassDesk --text="$MSG" 2>/dev/null
elif command -v kdialog >/dev/null 2>&1; then kdialog --title GlassDesk --error "$MSG"
elif command -v notify-send >/dev/null 2>&1; then notify-send GlassDesk "GlassDesk needs Python 3 with GTK (python3-gi). See the terminal."
fi
exit 1
