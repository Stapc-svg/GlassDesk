# GlassDesk widget marketplace

**Browse it on the web:** https://glassdesk-community.glassdeskmarketplace.workers.dev

Everything in this folder shows up in the marketplace inside GlassDesk (**right-click a widget › Get more widgets**, or **Settings › Marketplace**).

## Share your widget

1. Make a widget with **Widget Studio** or the **code editor** ([how to write one](../docs/WIDGET-CODE.md)).
2. Choose **Share › Share this widget…**, and fill in your name, what it does and a category.
3. Press **Publish**. No account needed. Once it's been checked, everyone finds it in the marketplace under **Community**.

To share privately instead, press **Copy the share code** and paste it in a chat. The other person picks **Add a share code…** in the marketplace.

Only share things you made or may share: the widget's code, its pictures and the name you type become public.

**What the server keeps:** the widget, and a scrambled form of your internet address until the next day, to limit how many widgets one person can send. To have a widget taken down, press **Report this widget** or open an issue.

## What a widget can and can't do

| It can | It can't |
| --- | --- |
| draw on its own card, move, and react to your mouse while it's there | see your files, any other window, or what you copied |
| remember its own settings (about 60,000 letters) | start programs, or make a sound without a click |
| get data and pictures from the sites in its list, over https | reach any other site, or anything on your home network |
| open a web page when you click, after asking you | open anything by itself |
| see your weather or the song that's playing, or show a message from Windows, if it says so | run forever: a widget that takes too long is stopped |

GlassDesk shows what a widget wants **before** you add it, and asks again if an update wants more. Each file must match the checksum in `index.json`, so a file that was changed on the way isn't used.

## For the maintainer

- **Community widgets** wait on the server's `/admin` page ([`server/worker.js`](../server/worker.js), a Cloudflare Worker with a D1 database). Read the code and the sites it uses, try it with **Download to try it**, then approve or reject it. Reported widgets are at the top of **Approved**. **Give the V** marks a widget as verified; our own widgets in this folder always have it. **Overview** shows visitors, downloads and likes per day.
- **GlassDesk's own widgets** are in this folder. The ones in `live/` move and need GlassDesk 3.8, so `index.json` lists them apart and older versions don't see them. The program that makes them: `glassdesk --pack live/dice.js live/dice.glasswidget`. For the others, put a file in `widgets/` and push; [a GitHub Action](../.github/workflows/marketplace.yml) rebuilds `index.json`. The ones we wrote are in `source/`; `pack.sh` turns them into widget files. After that, `GlassDesk.exe --widget-pictures marketplace/previews` draws their pictures for the website.
- **The website** is `server/site.html`, the admin page is `server/admin.html`. Run `server/build.py`, then paste `server/worker.js` into the Cloudflare Worker and press Deploy.
