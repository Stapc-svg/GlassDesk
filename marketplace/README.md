# GlassDesk widget marketplace

Everything in this folder shows up in the marketplace inside GlassDesk (**right-click a widget › Get more widgets**, or **Settings › Widgets**).

## Share your widget

GlassDesk doesn't upload widgets, and this folder doesn't take submissions. You share directly with people:

1. Make a widget with **Widget Studio** or the **code editor** ([how to write one](../docs/WIDGET-CODE.md)).
2. Choose **Share › Share this widget…** and press **Copy the share code** (or **Save as a file…**).
3. Paste it in a chat, a forum or anywhere you like. The other person opens the marketplace, picks **Add a share code…** and pastes it. They see a warning and what the widget can do before it's added.

Only share things you made or may share: everything in the widget goes with it, including its code and pictures.

## What a widget can and can't do

| It can | It can't |
| --- | --- |
| draw on its own card | see your files, or any other window |
| remember its own settings (about 60,000 letters) | start programs |
| get data from the sites in its list, over https | reach any other site, or anything on your home network |
| open a web page when you click, after asking you | open anything by itself |
| see your weather or the song that's playing, if it says so | run forever: a widget that takes too long is stopped |

GlassDesk shows what a widget wants **before** you add it, and asks again if an update wants more. Each file must match the checksum in `index.json`, so a file that was changed on the way isn't used.

## For the maintainer

Only you choose what's in the marketplace. To add a widget, save it as a file, put it in `marketplace/widgets/` and push. To remove one, delete its file. [A GitHub Action](../.github/workflows/marketplace.yml) then rebuilds `index.json`. If someone else made the widget, read its code and check each site in `Sites=` first.

The widgets made by GlassDesk are written in `source/`; `pack.sh` turns them into widget files.
