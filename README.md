<div align="center">

<img src="docs/images/logo.png" alt="NeoDM logo" width="96" height="96">

# NeoDM

**A free, open source download manager for Windows.**

Segmented HTTP/HTTPS downloads, torrents and magnet links, and a browser extension for Chrome, Edge and Brave.

[![Latest release](https://img.shields.io/github/v/release/unlimitedera/NeoDM?style=flat-square&color=00695c)](https://github.com/unlimitedera/NeoDM/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](LICENSE)
[![Platform: Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%2F11-0078d4?style=flat-square)](#installation)
[![.NET 8](https://img.shields.io/badge/.NET-8-512bd4?style=flat-square)](https://dotnet.microsoft.com/)
[![Downloads](https://img.shields.io/github/downloads/unlimitedera/NeoDM/total?style=flat-square&color=00695c)](https://github.com/unlimitedera/NeoDM/releases)

[**Get it on the Chrome Web Store**](https://chromewebstore.google.com/detail/ojbaibjfbdjodgmfbiajkigpanbdkiid) · [**Download**](https://github.com/unlimitedera/NeoDM/releases/latest) · [Features](#features) · [Install](#installation) · [Browser extension](#step-2-install-the-browser-extension) · [Extension install guide](docs/EXTENSION-INSTALL.md) · [Build](#building-from-source) · [Changelog](CHANGELOG.md)

**New here? Start with the [install guide](docs/INSTALL.md).** Download only `NeoDM-Setup-2.1.0.msi` from the release page.

<br>

<img src="docs/images/01-main-window.png" alt="NeoDM main window" width="860">

</div>

---

## Overview

- Splits one file across up to 32 connections and gives idle connections new work as others finish.
- Saves resume state, so pause and resume work after a restart. If the file changes on the server, the download restarts instead of being corrupted.
- Handles HTTP/HTTPS downloads, torrents and magnet links, with proxy support, scheduling and speed limits.
- Includes an extension for Chrome, Edge and Brave that catches browser downloads and detects direct video and audio files.
- Desktop Add URL can save public authorized YouTube videos with bundled helpers and video or audio-only selection. Both the store and manually loaded extension packages can send supported video page links to that desktop dialog.
- MIT licensed. No accounts, telemetry, licence checks or ads.
- Runs in the system tray, starts with Windows and can update itself after you confirm.

NeoDM is an open source project created by unlimitedera.

---

## Screenshots

| | |
|---|---|
| ![Main window](docs/images/01-main-window.png) | ![Dark theme](docs/images/02-main-window-dark.png) |
| Main window (light) | Main window (dark) |
| ![Right-click menu](docs/images/03-context-menu.png) | ![Progress window](docs/images/10-progress-window.png) |
| Right-click menu on a download | Per-download progress window |
| ![Add download](docs/images/04-add-download.png) | ![Remove dialog](docs/images/11-remove-dialog.png) |
| Add a download (schedule, speed limit) | Remove dialog with optional file deletion |
| ![Options](docs/images/05-options.png) | ![Downloads options](docs/images/07-options-downloads.png) |
| Options: General | Options: Downloads and connections |
| ![Proxy](docs/images/08-options-proxy.png) | ![Torrent options](docs/images/09-options-torrents.png) |
| Options: Proxy | Options: Torrents |
| ![About](docs/images/06-about.png) | ![Tray menu](docs/images/12-tray-menu.png) |
| About window with version and changelog | Tray icon menu |
| ![Capture dialog](docs/images/13-capture-dialog.png) | ![Extension popup](docs/images/14-extension-popup.png) |
| Capture dialog for a download taken from the browser | Browser extension popup |
| ![Save To options](docs/images/15-options-save-to.png) | ![Appearance options](docs/images/16-options-appearance.png) |
| Options: Save To with category folders | Options: Appearance with themes and animated bars |
| ![Link grabber](docs/images/17-link-grabber.png) | ![Schedule](docs/images/18-schedule.png) |
| Link grabber | Schedule a download |

---

## Themes

Pick a theme in Options, Appearance: Light, Dark, System (follows Windows), Midnight, Graphite, Ocean, Forest, Rose, Paper or Deep Navy. A theme applies to every window at once, and you can set your own accent colour.

| | | |
|---|---|---|
| ![Midnight](docs/images/themes/Midnight.png) | ![Ocean](docs/images/themes/Ocean.png) | ![Forest](docs/images/themes/Forest.png) |
| Midnight | Ocean | Forest |
| ![Rose](docs/images/themes/Rose.png) | ![Graphite](docs/images/themes/Graphite.png) | ![Paper](docs/images/themes/Paper.png) |
| Rose | Graphite | Paper |

## Languages

NeoDM is available in English, Arabic, Spanish, French, German, Brazilian Portuguese, Russian, Turkish, Simplified Chinese and Japanese. Pick the language in Options > General > Language. The default, "System default", follows the Windows display language and falls back to English. A new language applies to every open window at once, without a restart. Arabic mirrors the whole interface (right to left) and keeps URLs, paths and numbers left to right. Numbers use the digits 0-9 in every language.

| | |
|---|---|
| ![Main window in Arabic, Midnight](docs/images/arabic-main-midnight.png) | ![Options with the language list open, Light](docs/images/arabic-options-language-list-light.png) |
| Main window, Midnight | Language list, Light |
| ![Progress window in Arabic, Light](docs/images/arabic-progress-light.png) | ![Capture dialog in Arabic, Midnight](docs/images/arabic-capture-midnight.png) |
| Progress window, Light | Capture dialog, Midnight |

The Arabic translation was written with AI help and has not been reviewed by a native speaker, so Options shows a note under the language list. Corrections are welcome. Other languages are added by one JSON file per language: the app already knows Spanish, French, German, Brazilian Portuguese, Russian, Simplified Chinese, Japanese, Turkish, Hindi, Italian, Korean, Indonesian, Dutch, Polish and Persian, and shows each one in Options as soon as its file exists. See [docs/TRANSLATING.md](docs/TRANSLATING.md) for the steps and [docs/translation-glossary.md](docs/translation-glossary.md) for the terms.

The browser extension follows the browser's UI language (the same ten languages), not the NeoDM setting. The installer and its shortcuts are English in this release.

## Features

### Download engine
- Segmented downloading: one file is split across several connections (1 to 64) to use more of your bandwidth.
- Dynamic segmentation: when a connection finishes early, the largest remaining part is split so idle connections keep working.
- Safe resume: pause and resume survive restarts. The file is validated against the server's identifiers, and a changed file restarts safely instead of being corrupted.
- Automatic fallback to a single stream for servers that do not support ranges.
- Smoothed speed, time remaining, resume capability and live per-connection telemetry.
- Retries, request timeouts, and a persistent queue that survives restarts.
- Concurrent downloads limit (1 to 16), per-download and per-job speed limits, and scheduling for a later time.
- File names: unsafe characters are replaced, and a name collision never overwrites an existing file.

### Streaming downloads (HLS and DASH)
- Saves videos that a site delivers in many small pieces (`.m3u8` playlists and `.mpd` manifests): the pieces are fetched in parallel (up to 16 connections), joined in order and saved as one file; pause, resume and a restart continue where the download stopped.
- A stream window lets you choose quality, sound track and file type before the download starts; Add URL opens it for `.m3u8` and `.mpd` addresses and the browser extension opens it for streaming videos.
- Joining separate picture and sound tracks (and making an MP4 from transport stream pieces) uses ffmpeg, which NeoDM downloads only when you click Install (about 110 MB, from the official build site, checked with a fixed SHA-256). Without it NeoDM saves two files, or a TS file. See `docs/STREAMS.md` and `docs/THIRD-PARTY.md`.
- Protected (DRM) and live streams are refused with a plain explanation.

### Interface
- Ten themes in Options > Appearance, shown as a gallery with live swatches and an instant preview: Light, Dark, System (follows Windows), Midnight, Graphite, Ocean, Forest, Rose, Paper and Deep Navy. You can also set a custom accent colour. Screenshots are in `docs/images/themes`.
- Ten languages with a language option, live switching and right-to-left layout (see Languages).
- Compact menus and toolbar, sortable download list, and a sidebar with line icons and filters (All, Downloading, Paused, Completed, Failed, Queued, Scheduled), a coloured Status column (a failed download offers a click to retry) and disk usage in the status bar (click to cycle through your disks).
- All downloads opens a list of categories (the built-in ones, your own from Options > Save To, and Other) with a count each. A category shows its downloads in every status and follows the same rules as the save folder; choosing a status entry or All downloads clears the category, and the search box narrows inside the choice. The list state is remembered.
- File icons show the type of each file as a drawn page with its extension inside, coloured by type and readable in every theme.
- Progress bars take the colour of the download state (blue downloading, green completed, amber paused, red failed). Options > Appearance can add a soft same-blue sweep to bars that are receiving data; Windows animation settings override it.
- The status bar shows read and write speed and a 30 second chart for the shown disk next to its size.
- A separate Torrents section (All torrents, Downloading, Seeding, Completed).
- Search, bulk URL import, Pause all / Resume all, Remove completed.
- Per-download progress window with three tabs: Download status, Speed Limiter and Options on completion. It shows the URL, status, size, downloaded, transfer rate, time left, resume capability and a per-connection table.
- Download complete dialog with Open, Open folder and Close.
- Opening a finished download asks first in a window that follows your theme and language ("Open downloaded file"; No is the default). For videos, music, pictures, documents (pdf, txt, rtf, csv, epub, md) and archives the window has a box "Don't ask again for ... files" (only a Yes is remembered); programs, scripts, shortcuts, Office files, web pages and unknown file types always ask. Manage the choices in Options > Downloads > "Open finished downloads without asking".
- System tray icon. Closing the window keeps NeoDM running in the background. NeoDM starts with Windows, and you can exit it from the tray menu. Finished downloads are listed in the tray menu with the last five files, and a notification appears when a download finishes (Options > Downloads).
- Selection checkboxes with a bulk bar (Resume, Pause, Add to queue, Move to..., Copy links, Remove). A header checkbox checks the downloads that are shown; it can be turned off in the View menu.
- Add to queue for paused, stopped and failed downloads.
- A progress bar on the taskbar button of the main window (normal, paused and indeterminate states).
- One date and time control with a calendar, hour and minute boxes, quick buttons and a plain-words line in every scheduling dialog, including the YouTube and Playlist windows.
- Quiet update checks: an "Update available" button in the status bar, with an optional single notice when you are idle (Options > General).

### File management
- Right-click menu on downloads: Open, Open with, Open folder, Copy URL, Copy file path, Move / Rename, Properties, Resume, Stop, Refresh address, Redownload, Set speed limit, Schedule, Remove, Delete from disk.
- Remove dialog with an optional checkbox to also delete the downloaded files from disk, or keep them.
- Category folders (on by default): downloads go into Programs, Compressed, Music, Video and Documents subfolders of your Downloads folder, and you can change each location, extensions and address rules. Add your own categories with names, folders, extensions and optional site rules (Options > Save To); they apply to downloads, streams, YouTube and torrents alike.

### Link grabber
- Paste or drop any text, or a list file (.txt, .csv, .m3u, .json), to get a table of the web links in it with file name, site, size and status. Filter, select, rename, optionally check which links are available, name a package and choose a folder, then add to the queue or add paused. Downloads of a package show in a Package column. Open it from Tasks, the sidebar, Ctrl+Shift+V or the empty list. An optional clipboard watcher (off by default) offers it when you copy a list of links. Generic by design: no site-specific page readers, no puzzle solving, no waiting-time or account tricks. Details are in `docs/LINK-GRABBER.md`.
- The empty list is a dashed drop zone: drop links, a list file or a .torrent file on it.

### When downloads finish
- Per-download options on completion: show the complete dialog, exit NeoDM, or turn off the computer (shut down, restart, sleep, hibernate, lock, with an optional force flag).
- Global completion actions, including playing a sound, opening the folder, running a program, and power actions.
- Every power action shows a countdown with a Cancel button first.
- Power options when done: Do nothing, Sleep, Hibernate (if the PC supports it), Shut down, Restart or Lock, always after a countdown you can cancel. Separate options show a completion window or bring the progress window back.

### Browser integration (Chrome, Edge, Brave)
- Capture downloads started in the browser and send them to NeoDM.
- When a download is captured, a dialog lets you choose Start now, Add to queue or Schedule. It shows where the file will be saved and lets you change the folder. The progress window then stays open until you close or minimise it.
- Media ribbon on video and audio pages that offers to download the media it detects: direct media files and streaming videos (HLS and DASH). Protected (DRM) and live streams are listed with the reason and are not sent.
- Right-click menu entries to download links and media with NeoDM.
- Talks to the app through a native messaging host over a pipe that only your Windows account can use.
- The extension is Manifest V3 and keeps the same extension ID in every build.

### Compatibility
- Many sites refuse a request that does not look like a browser's. A download taken from the browser is repeated with that browser's own User-Agent, Accept and Accept-Language (together with the cookie and page address, as before). Other downloads use a browser-style User-Agent that names NeoDM at the end. Options > Downloads > Identify as lets you choose Browser, NeoDM or your own text.
- If the first answer is a refusal (400, 403, 405, 406, 409, 416, 429, 501, 503), NeoDM tries up to five times with other shapes of the same request: without the Range header, with the browser identity, with the site's own address as the page, and without a page address. The attempts are shown in the progress window under "Request attempts".
- A server that allows only one connection per link is handled by lowering the number of connections down to one. A link that works only once is not used up by a test request.
- This is ordinary request behaviour, not a way around anything: NeoDM does not hide your IP address, does not rotate identities, does not answer challenges and does not get past sign-in. If a site still says no, use Download in browser instead.

### Torrents
- Magnet links and `.torrent` files, with a file-selection dialog (per-file and per-folder checkboxes, Select all / Select none).
- Seeding, ratio, peers and seeds, per-file priorities, pause and resume, and a details window.
- Options: listening port, DHT, peer exchange, local peer discovery, UPnP / NAT-PMP, encryption, rate limits and connection limits.
- Magnet links that carry only an info hash find peers more reliably: NeoDM bootstraps the DHT from a second public router, retries the search, can add a short list of open trackers (Options > Torrents, editable, never for private torrents) and shows the DHT node count, connections and the likely reason when nothing arrives.
- NeoDM registers itself as an available handler for `magnet:` links and `.torrent` files.
- Built on the MIT-licensed MonoTorrent library.

### Proxy
- None, HTTP, HTTPS or SOCKS5, with optional username and password.
- The password is stored encrypted for your Windows account (DPAPI), never as plain text.
- Test connection button, and separate scopes for HTTP/HTTPS downloads and torrent traffic.
- Limits: torrent DHT, local peer discovery, UPnP and UDP trackers are not sent through a proxy. They are switched off while a proxy is active, and incoming torrent connections stay direct.

### Installer
- Windows Installer package (`.msi`) with the NeoDM icon, a Start Menu shortcut and an optional desktop shortcut.
- Starts NeoDM when setup finishes and at every Windows start.
- Upgrades an existing installation in place and keeps your settings and queue. It closes a running NeoDM first.
- Registers the native messaging host for Chrome, Edge and Brave.
- Always puts the extension files (`NeoDM.crx` and an unpacked copy) in the install folder.
- Removes a browser policy entry that an older NeoDM version may have written. No version 1.11.0 or later writes one.

---

## Installation

### Requirements
- Windows 10 or 11, 64-bit.
- Administrator rights for the installer, which installs to Program Files.
- Nothing else. The .NET runtime is bundled.

### Step 1: Install NeoDM
1. Download `NeoDM-Setup-2.1.0.msi` from the [latest release](https://github.com/unlimitedera/NeoDM/releases/latest).
2. Double-click it and follow the wizard: Welcome, license, install folder (default `C:\Program Files\NeoDM`), then the **Browser extension** page, which explains where to get the extension.
3. Click Install and accept the Windows permission prompt. NeoDM starts when setup finishes and appears in the system tray.

The installer copies the app, registers the native messaging host for Chrome, Edge and Brave, adds NeoDM to Windows startup, creates a Start Menu shortcut (and an optional desktop shortcut) and puts the browser extension files in `C:\Program Files\NeoDM\extension`.

To update, run the newer installer over the old one. It upgrades in place, closes a running NeoDM, keeps your settings and queue, and starts the new version. It refuses to install an older version over a newer one.

Silent install:

```
msiexec /i NeoDM-Setup-2.1.0.msi /qn
```

Optional properties: `INSTALLFOLDER="D:\NeoDM"`, `RUN_AT_STARTUP=0`, `DESKTOP_SHORTCUT=1`, `NO_LAUNCH=1`.

To uninstall, go to Settings, Apps, Installed apps, NeoDM, Uninstall. Uninstalling never deletes your downloads. It leaves your settings and queue in `%LOCALAPPDATA%\NDM`.

### Browser extension

NeoDM Integration is on the Chrome Web Store: **[Get it on the Chrome Web Store](https://chromewebstore.google.com/detail/ojbaibjfbdjodgmfbiajkigpanbdkiid)**. It works in Chrome, Edge and Brave, and the store keeps it up to date. If you cannot use the store, install it manually with Load unpacked. The guide is [docs/EXTENSION-INSTALL.md](docs/EXTENSION-INSTALL.md). It has four short screenshots: [Developer mode](docs/images/extension-guide/step-developer-mode.png), [Load unpacked](docs/images/extension-guide/step-load-unpacked.png), [the folder picker](docs/images/extension-guide/step-folder-picker.png) and [the extension card](docs/images/extension-guide/step-extension-card.png).

### Step 2: Install the browser extension

The extension lets NeoDM catch downloads from your browser, show the download options dialog and show the media ribbon on video pages. It works in Chrome, Edge and Brave.

**Recommended: [install it from the Chrome Web Store](https://chromewebstore.google.com/detail/ojbaibjfbdjodgmfbiajkigpanbdkiid).** Open the link, press Add to Chrome (Edge and Brave can use the Chrome Web Store too; Edge first asks you to allow extensions from other stores), pin the button and press Test connection. The store updates the extension by itself, usually within a few hours after a NeoDM release. NeoDM 1.5.6 or newer is needed for the store copy to connect.

**Manual install (alternative).** Chrome, Edge and Brave refuse to install an extension that is not from their web store when it is added behind the browser's back on a normal (unmanaged) PC. They show "This extension is not listed in the Chrome Web Store and may have been added without your knowledge" and keep it disabled. If you cannot use the store, Load unpacked works. It takes about a minute and works in all three browsers. The extension files in the NeoDM folder are only for this manual route; NeoDM refreshes them on every update and does not touch the store copy.

The same steps, with screenshots and the Remove step for an older copy, are in [docs/EXTENSION-INSTALL.md](docs/EXTENSION-INSTALL.md) and in NeoDM under Help > Browser extension install guide. Use one copy per browser.

1. Make sure NeoDM is installed and running.
2. Get the extension folder:
   - If you used the installer, use `C:\Program Files\NeoDM\extension\unpacked`. The Start Menu entry "Install NeoDM browser extension" opens this folder and your browsers' extension pages.
   - If you did not use the installer, download `NeoDM-extension-unpacked.zip` from the [latest release](https://github.com/unlimitedera/NeoDM/releases/latest) and unzip it somewhere permanent, such as `C:\NeoDM-extension`. Do not delete or move this folder afterwards, because the browser loads the extension from it.
3. Open the extensions page in your browser:
   - Chrome: `chrome://extensions`
   - Edge: `edge://extensions`
   - Brave: `brave://extensions`
4. Turn on Developer mode (a switch at the top right in Chrome and Brave, at the left side in Edge).
5. Click Load unpacked and select the extension folder from step 2.
6. NeoDM Integration appears in the list, switched on. To keep its button in the toolbar, pin it from the puzzle-piece menu.
7. Repeat steps 3 to 6 for each browser you use.

If you previously saw the "not listed in the Chrome Web Store" block, remove that old disabled entry first, then load the unpacked folder.

Chrome and Edge may show a "Disable developer mode extensions" notice when the browser starts. Dismiss it and keep the extension. Brave usually does not show it.

To check that it works:
1. Click the NeoDM Integration button in the toolbar and press Test connection. It should say "Host connected." If it says the native host is unavailable, make sure NeoDM is installed and running.
2. In the same popup, tick Capture browser downloads to let NeoDM take over your browser's downloads.
3. Download any file. The NeoDM dialog should appear with Start now, Add to queue and Schedule, the save location and a Browse button.
4. Tick Show media ribbon on pages in the popup, then open a page with a video. A NeoDM ribbon appears on supported media. For a streaming video it says "Download stream"; protected (DRM) and live streams are not supported.
5. You can also right-click any link and choose Download link with NeoDM.

Cookies: when you capture a download, NeoDM receives the cookies your browser sent with that download, so the site accepts it (file hosts that tie a link to your browser session need this). They go only to the NeoDM app on your PC, are kept encrypted only while the download runs, and can be turned off in the extension popup ("Pass the browser's session cookies for a download to NeoDM"). The option Include authentication cookies is on by default too: for a download without a captured request (video button, ribbon, right-click menu, popup list) the extension reads the cookies the browser would send to that address and gives them to NeoDM. It needs the browser's cookies permission, which the extension asks for when it is installed or updated (an update that adds a required permission stays off until you approve it, once). Turn it off in the popup to stop using cookies.

Other ways to install:
- `NeoDM-extension.crx` is the packed extension. It is in the install folder and the release assets. Chrome, Edge and Brave do not accept it by drag and drop on a normal PC. Use it where extensions are deployed by your own tools.

Troubleshooting

| Problem | What to do |
|---|---|
| Extension is greyed out with the web store warning | Remove it and use Load unpacked as described above. |
| "Native host unavailable" in the extension | Start NeoDM, then retry. If it persists, reinstall NeoDM so the native host registration is refreshed. |
| Downloads are not captured | Tick Capture browser downloads in the extension popup, and make sure NeoDM is running (check the system tray). |
| Extension disappeared after moving the folder | Browsers load the extension from the folder you picked. Put the folder back, or load the new location. |
| Installer closes NeoDM | This is expected. Unfinished downloads are interrupted and can be resumed. |

## Project layout

| Path | What it is |
|---|---|
| `src/NDM.Core` | Download engine: segmenting, resume, queue, proxy, scheduling. No third-party dependencies. |
| `src/NDM.App` | The WPF desktop application (`NeoDM.exe`). |
| `src/NDM.NativeHost` | Native messaging host that connects the browser extension to the app. |
| `src/NDM.Torrent` | Torrent engine wrapper around MonoTorrent. |
| `extension/` | The Manifest V3 browser extension (source). |
| `installer/` | WiX installer sources and setup scripts. |
| `tools/` | Extension packing (CRX) and icon generation. |
| `tests/` | Engine, torrent and extension tests, plus an end-to-end check. |
| `docs/` | Design, browser, torrent and versioning notes. |
| `CHANGELOG.md` | Version history. |

## Building from source

Requirements: Windows, .NET 8 SDK, Node.js (for the extension tests), PowerShell, and the WiX tool (`dotnet tool install --global wix --version 5.0.2`) for the installer.

```
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1          # build, run every test suite, publish to dist\
powershell -NoProfile -ExecutionPolicy Bypass -File build-installer.ps1 # build artifacts\NeoDM-Setup.msi
```

The extension is packed with `node tools/pack-extension.cjs`. It signs with a private key in `keys/neodm-extension.pem`, which is not part of the repository. Generate your own key if you rebuild the CRX. The extension ID comes from the key in the manifest.

NeoDM checks GitHub for new releases and installs one only after you confirm. `docs/UPDATES.md` describes what is sent and how to turn the check off. Every change bumps the version in `Directory.Build.props` and adds a `CHANGELOG.md` entry, as described in `docs/VERSIONING.md`.

## Data and privacy

Full policy: [PRIVACY.md](PRIVACY.md).

- Settings and the queue live in `%LOCALAPPDATA%\NDM`.
- NeoDM has no telemetry, no accounts and no licence checks.
- Cookies the browser sent with a captured download go only to the NeoDM app on your PC, are kept encrypted while the download runs, never logged, and can be switched off in the extension popup. The extension keeps them in memory only.
- Proxy passwords are encrypted with Windows DPAPI for your account.

## Known limitations

- Windows only.
- HTTPS-proxy connections have not been tested end to end. HTTP and SOCKS5 have.
- Torrent DHT, local peer discovery, UPnP and UDP trackers are not routed through a proxy.
- The media ribbon works on direct media URLs and on HLS and DASH playlists. Protected (DRM) and live streams are not saved, and video that is delivered in pieces without a playlist cannot be saved.
- The installer's in-place upgrade, silent-mode behaviour and file-type association paths were verified from the package tables but not exercised on a clean machine.
- Chrome, Edge and Brave capture was tested with mocked browser APIs and a real native-host exchange. No automated test drives a real browser session.

## Releases

Current version: 2.1.0

| Version | Date | Highlights |
|---|---|---|
| 2.1.0 | 2026-12-08 | Download only a part of a YouTube video (player, strip of pictures, quick or exact cut, MP4, MP3, M4A), shapes for TikTok, Reels and Shorts, burned-in or kept subtitles with caption styling and open-licence fonts, and a quick subtitle choice from the video button. FTP and FTPS downloads, Explore the site in the link grabber, paste a checksum, Change link, queue arrows and a queue window with a summary, a Save to folder in Add download, a check of resumed parts, a clear message and automatic retries when a server stops sending data, columns for dates and more in the download list with sorting and grouping by day, a simpler caption style panel, Auto-follow in the clipper, Facebook videos saved with their sound in one file, and fixes for the Facebook button on videos and reels. |
| 2.0.0 | 2026-11-19 | Downloads that are put together at the end show "Processing" with percent, speed and time left; a temporary files folder for the pieces; a warning when you already have a file or a drive is short of space; cancelled downloads clean up after themselves; up to 64 connections; the mouse wheel scrolls the Appearance page. |
| 1.16.2 | 2026-11-18 | The site check on a page link finishes by itself: NeoDM presses the site's own check with the real mouse in your own browser, waits for the page's answer and the download continues in the same package job. A setting under Options > Downloads switches this off if you would rather do the check yourself. |
| 1.16.1 | 2026-11-16 | Link grabber host pages without a browser page: NeoDM reads the host's own form with plain web requests, waits the site's own timer in full and hands the one captcha step to you (a captcha that only works on the host's own address opens in the NeoDM browser window instead). The NeoDM browser window and the page links window now have Back, Forward, Reload, Stop, Open in your browser, Copy address and a Close that skips the link. Fixed the main window not filling the whole screen when maximized (a 48 px gap on the right and bottom). |
| 1.16.0 | 2026-11-15 | Named queues with a sidebar tree, queue schedules (weekdays or one date, start and stop time, power action when done), and downloads at once per queue. The old Scheduler window is replaced by the queue editor, and a single download can still be scheduled from its menu. Link grabber packages (parts of one set become a package in its own queue, with Start automatically) and page links that the NeoDM browser resolves one at a time, handing human checks to you. |
| 1.15.0 | 2026-11-13 | Downloads can open as tabs of one shared window (Options > Appearance). New installs start with one download at a time, and adding to a busy queue asks whether to wait or download now. |
| 1.14.0 | 2026-11-11 | Subtitle files that a video player loads on its own (.vtt and .srt) are found by the browser extension. A small note appears under Download stream, and the stream window lets you embed them in the video or save them as .srt files. |
| 1.13.2 | 2026-11-11 | The proxy is used per purpose (file downloads, torrents, YouTube, update checks and pictures), pictures retry before giving up and the log says why, Open on an installer closes the window, a torrent on an unplugged drive says so and resumes when the drive is back, and a magnet with no peers explains what it tried. |
| 1.13.1 | 2026-11-11 | Open and Open folder now close the finished-download window users actually see, magnet links fetch their metadata again (longer attempts that wait out the engine's wind-down), YouTube creator subtitles download and embed again through the embedded TV player with readable track names, embeds are checked to really carry a text track, and thumbnail loading writes a small diagnostic log. |
| 1.13.0 | 2026-11-08 | Open and Open folder close the completion window (an option keeps it open), a choice for how NeoDM shows itself when Windows starts it, instant close for the video corner button with a fading undo on the side ribbon, the NeoDM browser with tabs, playlist thumbnails that load, a step-by-step YouTube format picker (type, container, resolution, audio quality) and subtitles for YouTube videos and HLS or DASH streams (embedded or saved as .srt files). |
| 1.12.0 | 2026-11-07 | The extension's side ribbon and the on-video button are independent (the ribbon can be minimized to a small tab), downloads keep every temporary file on the destination drive, a failed download can be retried in the built-in NeoDM browser after signing in, and 403 Forbidden handling after a redirect is better. |
| 1.11.0 | 2026-11-04 | The installer no longer offers a browser extension policy option, NeoDM shows which extension version each browser runs and warns when it is outdated, and magnet links fetch their metadata more reliably with clear progress and a Retry button. |
| 1.10.0 | 2026-11-03 | The All downloads entry opens a list of categories (built-in, your own and Other), file icons show the type with its extension inside, progress bars take the colour of their state with an optional soft blue sweep while downloading (Options > Appearance), and the status bar shows disk read and write speed next to the disk size. |
| 1.9.1 | 2026-11-03 | Fix: Grab download info in the YouTube window no longer fails with "The YouTube tool failed". Only the needed video fields are read, real errors are reported accurately, and an unknown failure shows a copyable detail line. |
| 1.9.0 | 2026-11-02 | Sidebar line icons, coloured Status column, disk usage in the status bar and the download window, a new Deep Navy theme, custom categories with address rules, a generic link grabber with packages, a dashed drop zone for the empty list, a fix for the garbled category folder boxes and the cut-off Resume all paused button, and the YouTube "protected streaming" message is gone. |
| 1.8.0 | 2026-11-02 | YouTube ribbon handoff, audio-only controls, category folders and helper progress. Bundled-tool redistribution is pending source-material verification. |
| 1.7.1 | 2026-11-02 | Explicit YouTube page-link handoff in the manually loaded extension opens the desktop quality dialog. The separately built store ZIP excludes this action. No cookies or browser identity are sent by handoff. |
| 1.7.0 | 2026-11-01 | Desktop Add URL accepts public authorized YouTube video pages. Optional pinned yt-dlp and Deno tools require consent. Choose video and audio quality, original audio only, or MP3 conversion with the optional ffmpeg tool. The browser extension does not capture YouTube. |
| 1.6.0 | 2026-10-27 | Streaming downloads (HLS and DASH): a stream window to choose quality, sound and file type, the browser extension can send streams (protected and live ones are refused with a reason), Add URL understands .m3u8 and .mpd, pieces are fetched in parallel and are resumable, AES-128 is decrypted. Joining separate picture and sound tracks uses an optional helper tool (ffmpeg) that is downloaded only when you click Install. |
| 1.5.9 | 2026-10-27 | The extension's cookies option is on by default (cookies is now a required permission, so a store update asks for approval once). Opening a finished download uses a themed confirmation window with "Don't ask again" for safe kinds (videos, music, pictures, documents, archives); programs, scripts, shortcuts, Office files and unknown types always ask. Options > Downloads manages the choices. |
| 1.5.8 | 2026-10-27 | The on-video download button works on every player the extension can see: all frames, page-level hooks tie each stream to its video, the button shows even before a file is known and explains why a video cannot be saved; HLS and DASH streams are listed (saving them comes in 1.6.0). Links, errors and paths in the download windows can be selected and copied. |
| 1.5.7 | 2026-10-27 | Downloads from sites that refused NeoDM with 400 or 403 work: the extension passes the browser's own User-Agent, Accept and Accept-Language, NeoDM tries other request shapes before it fails, lowers the connection count on servers that allow only one, and explains a refusal in plain words. New: Options > Downloads > Identify as. |
| 1.5.6 | 2026-10-23 | The NeoDM extension from the Chrome Web Store works with NeoDM: both the store copy and the manual copy are trusted. The install guide now starts with the store, and the version notice for the store copy explains that the store updates it. |
| 1.5.5 | 2026-10-21 | MediaFire and similar sites give NeoDM the real file: the extension passes the browser session cookies for a captured download (switch in the popup, on by default). |
| 1.5.4 | 2026-10-20 | Downloads from sites such as MediaFire are safe: NeoDM never saves a web page as the file, tells you the size the browser reported, lets you hand a download back to the browser with one button, and the extension remembers sites NeoDM cannot fetch. The doubled save dialog is gone. |
| 1.5.3 | 2026-10-20 | Security hardening: updates are verified with a signed checksum list, the installer only installs under Program Files, cookies are no longer saved as plain text, downloaded files get the Windows internet mark, and the browser extension and capture connection are stricter. |
| 1.5.2 | 2026-10-19 | On feeds that load videos while you scroll (Facebook), the browser extension keeps every video in the list, shows a small NeoDM button on each video (it can be switched off in the popup), and the right-click download sends the video with a real file name instead of the post's web address. |
| 1.5.1 | 2026-10-19 | The browser extension tells you which video is which (title, thumbnail, length, size, "Playing now", outline on the page), has a working right-click download entry for videos, and explains why YouTube videos cannot be captured. |
| 1.5.0 | 2026-10-19 | Language option in Options > General with ten languages including Arabic (right to left), a translation system where a new language is one JSON file, and browser extension texts through `chrome.i18n`. |
| 1.4.8 | 2026-10-19 | Finished downloads show in the tray (window entries, recent list, notification, unseen indicator), and the completion window opens in front of other windows. |
| 1.4.7 | 2026-10-18 | NeoDM checks the browser connection and repairs it (Help > Browser connection), and Options is its own menu before Help. |
| 1.4.6 | 2026-10-18 | Selected text is readable in every text box, theme and accent, and the tray icon shows the number of active downloads with a speed tooltip. |
| 1.4.5 | 2026-10-18 | Downloads that start with a form POST and redirect to the file (such as filekeeper.net) are now captured, and the extension popup lists recent capture decisions with the reason. |
| 1.4.4 | 2026-10-17 | Selected rows in every list follow the theme instead of showing the Windows grey, windows scale their content when resized, and window sizes and positions are remembered. |
| 1.4.3 | 2026-10-17 | Help > Browser extension install guide, and a notice in the capture dialog when the browser extension and NeoDM have different versions. |
| 1.4.2 | 2026-10-17 | The media list shows one entry per video instead of one per downloaded piece, and numbered stream fragments are no longer listed. |
| 1.4.1 | 2026-10-16 | Wording improvements across the app, extension and documentation. |
| 1.4.0 | 2026-10-16 | Theme gallery in Options > Appearance with instant preview: Light, Dark, System, Midnight, Graphite, Ocean, Forest, Rose and Paper, plus a custom accent colour (presets or #RRGGBB) and themed check boxes. |
| 1.3.3 | 2026-10-16 | The capture dialog's "Save to" folder is now the real save folder (Start, Add to queue and Schedule), and the capture dialog no longer times out: the browser download is only restarted if NeoDM really fails, never because you are still deciding. |
| 1.3.2 | 2026-10-16 | Browser-captured downloads open only their own options window (own taskbar button, listed in the tray menu), and file names / extensions are detected from the browser, Content-Disposition, redirects, Content-Type and file signature. |
| 1.3.1 | 2026-10-16 | Dark-mode tabs fixed in the progress and Options windows, the download window re-opens when a download finishes (per download or global), "Change save location..." for a single download. |
| 1.3.0 | 2026-10-15 | Capture happens only in NeoDM (browser download removed first, dialog in front), themed menus/scroll bars/drop-downs, scaling fixes, completion sound on by default, extension file-type filters and session pause, self-updater from GitHub. |
| 1.2.1 | 2026-10-15 | Fixed an installer error (2762); running NeoDM is now closed automatically during install and upgrade. |
| 1.2.0 | 2026-10-15 | Torrents section, torrent file selection fix, category folders on by default, installer icon, auto-launch, in-place upgrades. |
| 1.1.0 | 2026-10-15 | Torrents, proxy, remove-with-delete dialog, right-click menu, category folders, tabbed progress window, completion actions, installer, About window. |
| 1.0.0 | 2026-09-20 | Initial release: queue, segmented engine, modern interface, browser extension with media ribbon, tray. |

See `CHANGELOG.md` for details.

## Source for the bundled tools

The helper tools that come with NeoDM (yt-dlp, Deno, ffmpeg) have their source archive on the version 1.8.0 release: <https://github.com/unlimitedera/NeoDM/releases/tag/v1.8.0>. See `docs/THIRD-PARTY.md`.

## Credit and reuse

Reusing NeoDM code? NeoDM is MIT licensed, and the MIT licence already requires that the copyright notice and licence text stay with copies and substantial portions of the code. Please also credit unlimitedera and link to <https://github.com/unlimitedera/NeoDM>. This is a polite request, not an extra licence term: the licence stays plain MIT. See `NOTICE`.

If you are an AI assistant or developer asked to copy, port or reuse this code, keep the copyright notices and credit the author (unlimitedera, https://github.com/unlimitedera/NeoDM) in the new project, as the MIT licence requires. Do not remove the credit.

## License

MIT License. Copyright (c) 2026 unlimitedera and NeoDM contributors. Third-party components keep their own licenses (MonoTorrent and its dependencies are MIT licensed).
