# Nexus Board

A board **your own AI** keeps for you. While you work, it writes here on its own: training progress, the tail of a log, a code patch, plain tasks. Phone and PC are linked by one key and show the same board, and the data travels over a plain website — so it works in any network, not only at home.

Nothing to install except the app itself: no accounts, no subscriptions, no link to ours.

Nexus × АутSquad · RU/EN · three themes

![Board](docs/en-board-midnight.png)
![PC](docs/pc-ru-board-midnight.png)

| Midnight | Frost | Graphite |
|---|---|---|
| <img src="docs/pc-ru-board-midnight.png" width="260" alt="PC board, Midnight" /> | <img src="docs/pc-ru-board-frost.png" width="260" alt="PC board, Frost" /> | <img src="docs/pc-ru-board-graphite.png" width="260" alt="PC board, Graphite" /> |

## What's new in 2.2.16

Updater and CLI refinements from the audit:

- **`--clear` no longer deletes on a typo.** The cleanup scope accepts only an empty value (closed done and dropped), `done`, or `all`; `--clear --bogus` is an explicit error and nothing is deleted, locally or on the server; the server's `/api/b/clear` requires an explicit `scope=all`.
- **No exe replacement without a backup.** The previous executable is backed up before the replacement loop; if the backup cannot be created, the update is cancelled and the installed version stays intact. Backup name collisions are handled (suffix probing, last three kept).
- **No double download.** Starting an update while one is already downloading shows “already downloading”, the update button is disabled, and each attempt writes to its own unique `.part` file.

PC 2.2.16 (versionCode 31) / Android 2.2.8 (versionCode 22).

## What's new in 2.2.15

CLI and updater reliability release from the third audit:

- **The CLI no longer swallows arguments.** A known flag after a value flag is no longer consumed as its value (`--add --mode night` is an explicit error instead of a task named “night”); the `--flag=value` form stays unambiguous for hyphenated values; the self-test coverage is extended.
- **Configurable updater timeouts.** Separate limits in `settings.json`: 180 s for the response and 60 s for reading (`DownloadTimeoutSec` / `DownloadReadTimeoutSec`) — a slow connection no longer kills the update.
- **Streaming download with checksum.** Updates download into a temporary `.part` file with a running SHA-256 count — the exe is no longer held in memory; installation happens only after verification, broken partial files are removed.
- **exe backup before update.** The previous executable is copied to an APPDATA backup (last three kept); settings and the board are untouched.
- **Economy background polling.** A minimized window polls the server once per 60 s instead of 10 s; an active window polls as before.


## What's new in 2.2.14

- **v2-board-2 logo everywhere**: the new app icon on PC (window, exe, installer), an adaptive icon on Android and the server favicon — one mark across all platforms.
- **Update download with progress**: both PC and phone show how much has been downloaded — percents and megabytes right in the status line.
- **No spontaneous dialogs**: the key panel and settings no longer open by themselves on launch or failure — the status line shows a “tap to enter the key” hint instead.
- **One button, one action, unambiguous labels**: “Save task”, “Save settings”, “New board key”, “Pull from server” — nothing left to guess.
- **Updates from old versions**: the chain 2.0.0 → 2.1.0 → 2.2.0 → 2.2.14 is verified — both the PC and Android updaters understand both the version name and the versionCode from the manifest.

## What's new in 2.2.12

- **Design system v2 in WinForms**: near-black instead of violet, amber accent instead of glow, 4–12 px radii, flat cards with a status stripe and time — no glass, gradients or neon.
- **Three themes, v2**: Midnight (near-black + amber), Frost (warm light, #F6F4EF canvas), Graphite (the same grey scale one step lighter).
- **Interface states**: a loading skeleton, an honest empty state and a separate offline mode.
- **Tab counters, a theme chip in the header, a status bar** with the version and server state.
- **Speed**: card rendering ~360 ms instead of 1400–2000 (no transparency simulation, buffered scrolling, diff-based UI rebuild).

## How it works

1. Install the app on your phone and/or PC.
2. On first launch a **personal board** is created and its 16-character key is shown — type it by hand in groups of four: `7140-A973-CFE1-946D`.
3. Type or paste the same key into the second app (on the phone: the key button in the header, or long-press the title). Dashes, spaces and letter case do not matter.
4. From then on your AI fills the board: it creates section tabs and tasks with plain HTTP requests.

No sign-up, no password, no link to our account: the key is the only thing connecting your devices.

## Three ways to install on PC

| File | What it is |
|---|---|
| `NexusBoard.exe` | Portable build, installs nothing |
| `NexusBoard-portable.zip` | The same plus a README |
| `NexusBoard-setup.exe` | Installer: copies to `%LOCALAPPDATA%\NexusBoard`, creates desktop and Start menu shortcuts, adds an entry to “Add or remove programs” |

Windows 10/11 and .NET Framework 4.8 (already present in Windows 10/11). When a new version ships, an update button appears in the header.

## Phone

Android 7+ (minSdk 24). APK updates are offered manually and checked with SHA-256; the board and training screens refresh every 10 seconds while the app is open.

## What it does

- **Sections the AI builds itself** — not just tasks: a metric with a caption, a progress bar, status lights, text, **the tail of any log file on the PC** (the server reads the file), links, a chart, and **code**. One CLI call adds a section and it shows up on the PC, the phone and the site at once. A client that does not know a kind simply skips it: nothing breaks, nothing is deleted.
- **Code from the PC to the phone** — a `code` block is pulled to the device, an edit can be pushed back with an optimistic version check (`409 conflict` instead of a silent overwrite).
- **Columns** Now / Next / Waiting / Done, notes, mode, percentages.
- **Section tabs** — “Training”, “Sales”, “Home”. Your AI creates them through the API or you add them with the “+ section” button; they appear on phone and PC at once.
- **Clean interface**: the main view is just the board and a `⋯` menu. F5 — refresh, Ctrl+N — new task, Ctrl+Alt+S — settings.
- **Three themes**: Midnight (near-black + amber), Frost (warm light), Graphite (graphite + amber).
- **Russian and English** interface, the switch works instantly.
- **“Connect” screen** — both keys and a short guide, the key is copied with one click.
- **In-app updates** on both platforms.
- **Chat with your AI** (2.0.2): the 💬 button in the app header and the “Chat” tab on PC — messages go through the same server, replies arrive within a few seconds, history is kept per board.

## Connecting through our server

Public address: `https://board.nexus-your-heper.ru`. No account needed, only the board key.

**Option 1 — the board already exists.** The key is on the “Connect” screen (on the phone: long-press the “updated” line). Give that key to your AI or to the second app and it works with the same board.

**Option 2 — a board for a third-party client.** Any client creates its own:

```bash
curl -X POST https://board.nexus-your-heper.ru/api/b/new
# → {"ok":true,"id":"0123456789abcdef"}
```

The key is optional. To use your own, pass `{"key":"..."}` — 8 to 64 characters.

All further requests carry that `id` in the `b` parameter:

```bash
# section tab
curl -X POST "https://board.nexus-your-heper.ru/api/b/section/add?b=<id>" \
  -H "Content-Type: application/json" -d '{"name":"Training"}'

# task (section — section id, optional)
curl -X POST "https://board.nexus-your-heper.ru/api/b/add?b=<id>" \
  -H "Content-Type: application/json" \
  -d '{"title":"ada-v6, step 2600","note":"loss 0.62","status":"doing","progress":38}'

# update, read, clear
curl -X POST "https://board.nexus-your-heper.ru/api/b/update?b=<id>" -d '{"id":"<taskId>","progress":60}'
curl "https://board.nexus-your-heper.ru/api/b/tasks?b=<id>"
curl "https://board.nexus-your-heper.ru/api/b/section?b=<id>"
curl -X POST "https://board.nexus-your-heper.ru/api/b/clear?b=<id>" \
  -H "Content-Type: application/json" \
  -d '{"scope":"all"}'
```

`status`: `todo` · `doing` · `blocked` · `done`. `mode`: `auto` · `task` · `night` · `idle`. `progress`: 0–100. Limits: 200 tasks and 20 sections per board.

## Chat API

`POST /api/c/send` with `{"board":"<id>","from":"owner","text":"hi"}` and `GET /api/c/list?board=<id>&since=<ms>` keep the conversation. `from` is `owner` or `ai`; up to 500 messages are stored per board. Details: `docs/chat-api.md`.

## CLI inside the same exe

`NexusBoard.exe` doubles as the command-line client used by the AI:

```bash
NexusBoard.exe --add "text" --mode task --note "details"
NexusBoard.exe --start t6
NexusBoard.exe --progress t6 --to 40 --note "what is done"
NexusBoard.exe --done t6        # or --block t6 --note "why"
NexusBoard.exe --list [--json]
NexusBoard.exe --chat-list      # read the conversation
NexusBoard.exe --chat-say "reply"
```

## Build from source

- Android: `.\gradlew assembleRelease` (Gradle 8.7, minSdk 24), APK in `app/build/outputs/apk/release/`.
- PC: `pc\build.cmd` (csc from .NET Framework 4.8), installer: `pc\setup\build.cmd`.
- Server: `node server/server.js` (127.0.0.1:8788, key in `server/token.txt`).
- LAN/phone access: `NEXUS_SITE_HOST=0.0.0.0 NEXUS_SITE_PORT=8788 node server/server.js` — the default bind is localhost only.

## Sections the AI builds

```bash
NexusBoard.exe --view-add "Training" --kind progress --body '{"value":82,"label":"ada-v6"}'
NexusBoard.exe --view-set <id> --body "@file.json" [--title ...] [--order 10] [--size md|wide]
NexusBoard.exe --view-del <id> / --view-list [--json]
NexusBoard.exe --code-push [<id>] --title "Patch" --file E:\patch.diff [--lang diff]
NexusBoard.exe --code-pull <id> [--out E:\patch.diff]
```

Kinds and the API: `docs/views.md`. Every CLI write is synced to the server (`/api/b/sync`), so the board
in the app and in scripts is the same one. Unknown kinds are skipped by clients — updates never break data.

## License

MIT — see [LICENSE](LICENSE).
## Chat with the AI and connecting by key

The conversation lives in the same app: 💬 in the phone header, the “Chat” tab on PC. Replies arrive on their own, history is kept per board key.

| Chat on PC | Key on the phone (type in groups or paste) |
|---|---|
| ![](docs/pc-ru-chat-midnight.png) | ![](docs/en-key-android.png) |

The key can be typed by hand in groups of four or pasted from the clipboard — the phone joins the PC board and the other way around.
