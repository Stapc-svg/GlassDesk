# GlassDesk widget marketplace

Everything in this folder shows up in the marketplace inside GlassDesk (**right-click a widget › Get more widgets**, or **Settings › Widgets**).

## Share your widget

1. Make a widget in GlassDesk, with **Widget Studio** (drag and drop) or the **code editor** ([how to write one](../docs/WIDGET-CODE.md)).
2. Choose **Share › Share in the marketplace…**, and fill in your name, what the widget does and a category.
3. GlassDesk saves a `.glasswidget` file and opens GitHub's upload page. Sign in (it's free), drop the file there and press **Propose changes**, then **Create pull request**.
4. A check runs by itself. Once the pull request is merged, everyone can add your widget.

To update a widget, upload the new version with the same file name.

**Please share only things you made or may share.** Everything in the file becomes public, including the code and pictures, under this project's [MIT license](../LICENSE). No logos, characters or photos that belong to someone else, and no personal information.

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

Before you merge a pull request:

- Only files in `marketplace/widgets/` should change. Look closely at anything else.
- The green check means the file is well formed. It doesn't mean the widget is good, so read the code. In GlassDesk: **Import**, then **Edit the code**.
- Look at `Sites=` and make sure each site fits what the widget does.
- To take a widget out, delete its file.

`index.json` is made by `build_index.py`, and [a GitHub Action](../.github/workflows/marketplace.yml) runs it after every merge. The widgets made by GlassDesk are written in `source/`; `pack.sh` turns them into widget files.
