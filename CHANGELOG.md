# Changelog

All notable changes to NeoDM are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
and the project uses [Semantic Versioning](https://semver.org/). The rule for keeping this file current is in `docs/VERSIONING.md`.

## [2.1.0] - 2026-12-08

### New
- Download only a part of a video. In the YouTube window, tick "Download only a part of the video" and press "Choose the part...". A window opens with a small preview player, a strip of pictures from the video and two handles for the start and the end. You can also type the times, press "Set start" and "Set end" at the playhead, step by 5 seconds or by one frame, and press "Preview range" to play only the chosen part again and again. NeoDM then downloads only that part, not the whole video, when the site allows it. "Quick" copies the part without changing it (the start can be a moment earlier, at the nearest keyframe) and "Exact" cuts it on the exact frame, with a time estimate. Save it as an MP4 video, as MP3 with a bitrate you pick, as M4A, or as an OGG copy of the sound. The file name carries the range, for example "Title [2m20s-5m30s].mp4". Cancel works at every step. The preview is lower quality than the download.
- Shapes for a part. Choose Original, 9:16 (TikTok, Reels, Shorts), 1:1, 4:5 (Instagram post), 16:9 or your own ratio. A frame of that shape appears over the picture with the rest dimmed. Drag it to choose what stays, make it smaller or bigger from a corner or with the - and + buttons, press "Center frame" or "Reset". "Follow with keyframes" lets the frame sit in different places at different times and move smoothly between them. "Fit with blurred bars" keeps the whole picture and fills the rest with a blurred copy instead of cutting anything. A shape needs Exact mode and the window says so.
- Subtitles in a part of a video. Under Output, choose Subtitles: "Burn into the video" draws the words on the picture (needed for TikTok and Instagram), "Keep as a track" adds them as a track a player can switch on and off (MP4, or MKV if you tick it), or Off. Pick the language from the video's own list. The words start at the beginning of your part and stay inside the visible picture.
- Caption style. When the words are burned in, a panel lets you choose how they look: five ready-made looks, six bundled open-licence fonts (Noto Sans, Noto Sans Arabic, Montserrat, Poppins, Anton, Roboto) or any font on your PC, bold, italic and capitals, size, colours, outline, shadow, and a box behind the words with its colour, opacity and rounded corners. The words start in the middle of the picture; drag them in the preview and they snap to the centre lines and never leave the picture. "Save as my style" keeps a look under a name, and your styles are kept in your settings and in a backup. Arabic and other right-to-left text is drawn correctly.
- Quick subtitle choice on YouTube. The button over a YouTube video now has a small arrow with three tabs: Whole video, With subtitles and Subtitles only. Pick the language (the one you picked last time, then your browser's language, then English) and SRT or VTT. NeoDM opens its YouTube window with that language already ticked and "Embed" or "Save as a separate file" chosen. NeoDM has to be running to list the languages; if it is not, the arrow says so and the button still sends the whole video. VTT is also a choice in the YouTube window now.
- FTP and FTPS. NeoDM now downloads from ftp:// and ftps:// links. It shows the size and the date from the server, carries on where a stopped download left off, and uses several connections when the server allows it. Secure FTP works both ways: explicit TLS on port 21 and implicit TLS on port 990. Without a user name NeoDM signs in as anonymous; a user name and password can be written in the link. The password is never shown, logged or saved in readable form, and a link with a line break or another unsafe character is refused. FTP links are recognised in Add download, in the link grabber and in the clipboard offer. FTP connections go straight to the server and do not use the proxy setting.
- Explore the site, in the link grabber. Open "Explore the site", paste the address of a page, choose how deep to go (0 to 5) and press Explore. NeoDM reads the page, follows its links and adds every file it finds to the list, with the same tick boxes, names, sizes, packages and Add to queue as before. Choose the file types (pictures, video, music, documents, archives, programs or your own list), keep or skip addresses that match words with * in them, set how many pages to read (up to 2000), how many at once (up to 10) and a speed limit, and stop at any time. Live numbers show the pages read, waiting, files found and failed. By default it stays on the same site and inside the folder you started from; you can allow pages on other sites (one step only). Addresses that look like downloads but have no file name, such as download.php?id=5, are asked with a short request that reads only the headers. NeoDM never runs a page's scripts and never solves a check: when a page builds its links in the browser it says so and points you to the NeoDM browser or the extension's Download all links. Pages on your own computer or local network are read only when you confirm the start address. Your proxy setting applies, and the crawl stops by itself if a site asks it to slow down.
- Paste a checksum. Under "More options" in Add download, and in the Properties of a download, there is a Checksum box. Paste a checksum (SHA-256, SHA-1, SHA-384, SHA-512 or MD5) written as sha256:abc..., as SHA-256 abc..., as the bare value, or as a line from a checksum file such as abc  name.zip. When the download has finished and been put together, NeoDM reads the file in the background, shows a progress line, and says "Checksum OK" or "Checksum does not match". It does not slow the download down and it never deletes the file. If it does not match, choose Keep the file, Download again (a new copy is made) or Ignore the checksum.
- Change link. Right-click a download that is not finished and choose "Change link...", or press the button next to its address in the download window, to give it a new address. NeoDM checks that it is the same file (size, the ability to continue, a similar name, the same checksum or file stamp when the sites publish one, and a comparison with what is already saved) and then carries on with the same download, keeping the saved parts. If it cannot prove the file is the same, it tells you why and asks first. If the size or the content is clearly different, it refuses and changes nothing. Earlier addresses are kept so you can switch back.
- Queue arrows. Each queue in the sidebar has an arrow to show or hide its downloads. NeoDM remembers it for every queue, Left and Right work on the keyboard (swapped for right-to-left languages), and the arrow points the right way in those languages.
- Queue window. Double-click a queue in the sidebar to open its downloads in one window with a numbered tab for each download, in queue order. It works even when "Show downloads as tabs" is off, and double-clicking again brings the same window forward. A bar at the top shows how many downloads are done, how much of the total is downloaded and the percent, and it updates as the queue changes. Downloads whose size is not known yet are counted at the average size and the percent says "about". The sidebar row shows the short form, for example "3 / 10 · 42%". Edit queue is still in the right-click menu and on F2.
- Save to. Add download has a "Save to" row. It shows the folder NeoDM would pick for the file type, with a Browse button and your recent folders. The folder you choose also reaches YouTube videos, playlists and magnet links. Network paths and paths with ".." are refused.
- Safer resume. When a download resumes, NeoDM first checks the last bit of what is already on disk against the server. If a part does not match, only that part is downloaded again, and the details say so. If the file on the server has changed since the download started, NeoDM stops and asks before starting over, and your saved parts stay until you agree.
- Dates and columns in the download list. The list can show when a download was added and when it finished, how long it took, its average speed, time left, status, queue, category, save folder, site, server country, checksum result and source type. Right-click a column header to show or hide columns or to reset them; drag a header to move a column and drag its edge to resize it. Click a header to sort, and click again to reverse; empty values always go last. Recent dates read "Today 14:05" or "Yesterday", with the full date when you point at them. You can group the list by day, and the search box also finds dates as they are shown. Your columns and sort are remembered, also in a backup, and are the same in every category and queue.
- Facebook videos with sound in one file. When the picture and the sound of a Facebook video are separate files, the extension now sends them together and NeoDM shows one window with the real name, the combined size and a "video + audio" note. It downloads both and joins them into one file with sound. The two parts are removed only after the join worked. If one half fails, a retry keeps the half that already finished. Change link, Refresh link and mirrors are not offered for these downloads, and the download window says why. With an older NeoDM the extension still sends two downloads as before.
- Simpler caption style. The caption panel now starts with big picture tiles for the ready-made looks (including Clean, Bold yellow and Boxed), the six fonts shown in their own letters with "More fonts..." for the fonts on your PC, one Size slider, one colour row, and Outline, Shadow and Box buttons. Everything else is under "More options", with short names and tips. Reset goes back to the look you picked, and picking a look never changes your saved styles.
- Auto-follow in the clipper. With a shape other than Original and Exact cut, "Auto-follow the main person" looks through your part on this computer, finds the main person's face and moves the frame with them smoothly. The result is ordinary keyframes you can move or delete. It shows its progress and can be cancelled. If it finds no face it follows the main movement instead and says so.

### Changed
- A download that stopped getting data now says that the server stopped sending data and for how long, instead of "The operation was canceled." NeoDM tries again by itself a few times with longer pauses, keeping what was downloaded, and lowers the number of connections for that site after repeated stalls.
- Options > Downloads: the request timeout is now called "Wait for data from the server" (default 30 seconds).
- The Request attempts line explains itself: 206 means the server accepted a partial request, and a repeated number means NeoDM reconnected. Each connection in the download window says why it stopped instead of only "Disconnect."
- The right-click entry "Refresh address" is now "Change link...".

### Fixed
- Facebook: the NeoDM button on a video now downloads the video it sits on, not another one from the feed, the reels or the pop-up viewer. Files seen on a page you have left no longer stay in the list when Facebook changes page without reloading. Before the button sends a Facebook video link, NeoDM now checks that Facebook accepts it, so a link that would fail with an error 403 is never sent. On Facebook Reels the button finds the right video by comparing the length of the reel on screen with the length of each video file the page has loaded, so it no longer downloads a reel that Facebook has already loaded in the background. When the page offers a video list for the reel (a DASH manifest) that belongs to it, the button sends that one list and NeoDM joins picture and sound into one file with sound. When it does not, a Facebook video with a separate sound file is saved as two downloads, first the video without sound, then the sound, and the button says so. The file name comes from the reel itself (author and caption), never from the page title, which Facebook updates late while you scroll. The button never sends a post link and never sends a page address as a file. When it cannot find the video yet, it says "Could not find this video yet. Let it play for a few seconds and press again." and sends nothing; after three tries it adds how to copy the debug info. To measure the lengths the extension asks Facebook's video servers for the first bytes of a few files, which makes a few small extra requests from the page. Holding Shift while clicking the button on Facebook copies a short debug text to the clipboard instead of downloading (no cookies, no account names and no link signatures), so a wrong pick can be reported. A video or sound link that the button already sent to NeoDM is no longer picked up a second time when the browser starts its own download of the same link, and when NeoDM answers that it is busy the sound file is asked for again a few times before an error is shown.
- A Facebook page address (a post, reel or watch page) sent by the extension is no longer saved as a file ending in .bin; NeoDM says that it is a page, not a video file, and saves nothing.
- The sidebar no longer grows wider than its column when a download has a long name, which hid the arrows and the counts on the right. Long names now wrap or are cut with "...".

### Known limits
- Facebook was tried on real reels by one person only. On a few reels, where two files have almost the same length, the button shows "Try again" because NeoDM cannot tell which one is the video on screen; reload the page or press again. FTP, FTPS and YouTube subtitle lists were not tried on real servers or videos. Everything was checked against test servers and test pages on this PC. Secure FTP servers that insist on reusing the TLS session for the data connection will refuse it.
- The installer was not tried on a clean PC.
- The text in the new windows for languages other than English was written by AI and may read oddly.
- Auto-follow finds faces that look roughly towards the camera. Side views, very small faces and busy crowds can be missed; then it follows movement, which can pick the wrong thing. It does not follow who is speaking.
- Explore the site does not run scripts, so pages that build their links in the browser need the NeoDM browser or the extension. FTP jobs and checksums are not part of backup and restore.

## [2.0.0] - 2026-11-19

### New
- A new step called "Processing". When all the pieces of a download have arrived, NeoDM puts them together into the finished file. You now see the word "Processing" with a percent, the speed and the time left in the list, the tabs, the progress window, the taskbar and the tray. Each piece is deleted as soon as it is copied, so a big file no longer needs twice its size on the disk.
- Options > Downloads > Temporary files folder. Choose where the pieces are kept while a file downloads. The default is the same drive as the download, so nothing is written to your C: drive when you save somewhere else.
- Before a download starts, NeoDM tells you when you already have the file (the same link, or the same name and size in your list or your save folder) and lets you choose Download again, Rename or Skip.
- A low space warning. NeoDM names the drive that is short and the numbers, before a download starts and also if the drive fills up while it runs. You can pick another folder or a temporary folder on another drive.
- Options > Downloads > Clean up partial files removes unfinished data left behind by cancelled downloads. NeoDM also does this by itself when it starts.
- Removing or cancelling a download now says how much unfinished data will be deleted.
- Start now. A download that is waiting in a queue has a Start now button in its right-click menu, in the Downloads menu, in the bar that shows when you tick downloads, and in its download window. It starts at once next to the running ones, even when the queue is full, on hold or scheduled for later. The queue's own limit does not change.
- Pause queue, Hold queue and Resume queue in the right-click menu of a queue and in the Downloads menu. Pause queue stops what is running and starts nothing new. Hold queue lets the running downloads finish and starts nothing new. Resume queue puts back what the pause stopped and fills the free places. A paused queue shows a pause mark and the word Paused in the sidebar, and it stays paused after you restart NeoDM.
- A new switch in the queue settings: also resume a paused queue when its schedule starts. It is off by default, so a queue you paused yourself stays paused.
- The download window now shows which country the server is in and how fast it answers, with the country's flag, for example "Germany, about 40 ms (fast)". NeoDM works out the country on your PC from a list built into the program, so no address is sent to any website. Nothing is shown when the country is not known, and with a proxy the line names the proxy instead. You can also add a Server column to the download list under Options > Appearance.
- Mirrors. When a site offers other places to get the same file (in its own list of mirrors or in a Metalink file), NeoDM finds them, checks that they have the same size and can resume, and picks the one that answers fastest. Open "Servers and mirrors" in a download's window to choose a mirror yourself, add your own address with "Add mirror", or go back to "Automatic (best)". Switching keeps everything that is already downloaded and carries on from there.
- When a site publishes a checksum for a file, NeoDM checks the finished file against it and does not keep a file that does not match. If a mirror was used and no checksum was published, the window says the mirror could not be verified.
- Options > Downloads > "Pausing a download pauses its queue", switched on. With one download at a time, pausing it holds the queue until you resume. With two or more at a time, the others keep going, and when one of them finishes the paused download restarts before the waiting ones; if you pause it a second time it stays paused and the queue goes on without it. Switch it off to get the old behaviour, where the next waiting download simply starts.
- Refresh link. When a download stops because its link expired (the site now says "forbidden"), a Refresh link button in the failed download's window and its right-click menu opens the page the download came from in your browser, finds the new link there and carries on with the same download, keeping what was already saved. If the page asks you to sign in, NeoDM says so and goes on after you have signed in. It needs the NeoDM browser extension, updated to this version.
- Welcome screen. The first time you start NeoDM it asks three short things: where to save downloads, whether the browser extension is connected (with a button for the install guide), and which look you like. You can skip it, it never comes back by itself, and you can open it again from Help > Welcome and setup.
- Search in Options. Type a few words above the pages and NeoDM lists the settings that match, opens the right page and marks the setting. It works in every language NeoDM speaks, including right-to-left ones.
- Backup and restore under Options > General. Save your settings, categories, queues and schedules to one file and restore them later or on another PC. NeoDM checks the file first and asks before it replaces anything. Passwords, the proxy login and the program to run after downloads are never saved in the file or taken from it, and a folder is only used if it exists on the PC.
- Help > Report a problem (also in About). NeoDM makes a zip file on your Desktop with the version, your Windows build, your settings without secrets, the last lines of its own logs and a count of your downloads, and opens a prepared page on GitHub where you describe the problem and drag the file in. The file holds no download links, cookies, proxy login, folders or your name, and you can open it and read it first. Nothing is sent by NeoDM. Without a GitHub account, Copy summary gives you the text to send another way.
- If NeoDM closes by itself because of an error, the next start says "NeoDM closed unexpectedly. Report a problem?" once, and the note about the error goes into the report.
- An early release of the NeoDM extension for Firefox, with the same features as the Chrome one. It is not in the Firefox add-on store yet. It is on the release page for people who want to test it, and the install guide explains how to add it. The setup connects NeoDM to Firefox.

### Changed
- Up to 64 connections for one file (it was 32).
- Download tabs got seven improvements. A long name that starts the same as another tab (the parts of one big file, for example) now shows the part that differs, such as the part number, instead of looking identical. Each tab shows the speed or the time left under its percentage. In Options > Appearance you can have finished tabs close by themselves after a number of seconds you choose, and a Close completed tabs button closes them at once; tabs of failed downloads always stay. Tabs of one package or queue sit together and carry the same colour mark. Closing the tab of a running download now asks only Hide or Cancel (Remember my choice still works). After your third download NeoDM asks once whether you want downloads shown as tabs, with a Don't ask again box. A small filter above the tabs shows All, Active or Failed, and a list of all tabs appears when you have 20 or more.
- The release page no longer carries the very large source file for the bundled tools. It has not changed since version 1.8.0 and stays on the 1.8.0 release, which About links to.

### Fixed
- Cancelling a download could leave its unfinished data on the disk, and the space stayed used. NeoDM now removes it, tries again if another program is still holding a file, and cleans up what is left at the next start.
- A big download that reached 100% and then showed nothing while it was being put together now shows "Processing" and its progress.
- The mouse wheel did not scroll the Appearance page in Options when the pointer was over the theme list. The wheel now scrolls the page on every Options page and every other long window.
- The box that asks which queue to use after the browser sends a download could vanish behind the browser when you clicked somewhere else, and you had to minimise everything to find it. It is now a proper window: it has its own taskbar button, shows in Alt+Tab, stays in front until you answer and flashes in the taskbar if Windows does not let it take focus. The questions about duplicates and low disk space behave the same way.

### Known limits
- The space check before a download needs to know the file size, so for some links NeoDM can only warn after the download has started. The country in the download window comes from a free list that is not always exact, and a site that uses a content network shows the copy nearest to you, not the original server. Refresh link needs the NeoDM browser extension of this version, the page has to open in your default browser, and a site that only shows the new link after you press a button on its page cannot be refreshed this way.

## [1.16.2] - 2026-11-18

### Added
- The site check on a page link finishes by itself. When a page asks the person to prove they are human, NeoDM opens the site's page in your own browser, presses the check with the real mouse at the place the widget actually sits, waits for the page's answer and lets the page's own download start. The download then goes into the same package job as before, in its queue. Nothing is sent to any other party, nothing is typed or scripted, and the check is still the site's own widget.
- A new setting under Options > Downloads, "Finish website checks automatically", switched on. When it is switched off, the site check is shown to you as in 1.16.1.
- While the check runs, the link shows "Waiting for the site check" and then "Finishing the download" in the list, and the small page in the browser says the same in your language.

### Changed
- If the site's check refuses to draw on NeoDM's own local page, NeoDM opens the site's real page in your default browser instead and finishes the check there, with the NeoDM browser extension pointing out the widget. The NeoDM browser window is no longer needed for this step.

### Known limits
- The automatic check needs the NeoDM browser extension installed in your default browser. It presses the small box the sites usually show; a check with pictures to pick still needs you.

## [1.16.1] - 2026-11-16

### Added
- Host pages without a browser page. For a link that answers with a web page, NeoDM now first tries the host's own form with plain web requests (the page is read, the form of the first step is posted after the site's own timer, the second step is read, the direct link is found and checked). The site's timer is always waited in full and shown with the seconds left, one link at a time, with a time budget and Skip this link and Cancel the rest always working. Hosts whose page NeoDM does not recognise still use the NeoDM browser window as in 1.16.0.
- The captcha step is done by you, in your own default browser, once per file. NeoDM opens a small page on this computer (address 127.0.0.1, a random port, one use, closed after five minutes or when it is done) with the host's own check, brings its window forward with "This site needs you. Click 'I'm not a robot' in your browser, then NeoDM continues by itself." and continues by itself when the check is done. Buttons: Open the page again, Skip this link, Cancel the rest. NeoDM never clicks, solves, scripts or skips a captcha, never uses a solving service, never shortens a timer, and never reuses a token for another file.
- Pages that draw their second step with a script instead of a form (seen on the pilot host) are read from the attributes of that element, with the site's countdown and its Cloudflare Turnstile check.
- The NeoDM browser window and the page links window have Back, Forward, Reload, Stop, Open in your browser and Copy address. Close always works; closing the window while a link waits for you skips that link, and a page that never answers cannot hold the resolver (Skip and Cancel work at once).

### Changed
- A host whose captcha key only works on its own address (checked on the pilot host: the check does not load on the local page) is done in the NeoDM browser window at the real address, with Open in your browser as a second way.

### Fixed
- The main window did not fill the whole screen when maximized: a gap of 48 pixels was left on the right and at the bottom. Windows of a fixed size no longer have their maximized size capped.

## [1.16.0] - 2026-11-15

### Added
- Named queues. The sidebar has a Queues section: every queue is a node that expands to show its downloads with a status dot, a count, and the percentage while a download runs. Click a queue to show only its downloads, in run order. "+ New queue" creates one, right-click a queue for Start queue now, Stop queue, Edit queue, Move up, Move down and Delete queue. Deleting asks whether to move its downloads to the Main queue or remove them from the list; the Main queue cannot be deleted.
- Drag a download onto a queue to move it, drag inside a queue to set the run order, or use "Move to queue" in the right-click menu and in the bulk bar. The engine takes the next download from a queue by its place in the queue.
- "Add to queue" asks which queue when you have more than one. The queue you used last is preselected, "+ New queue..." makes one on the spot, and when the chosen queue is full the wait or download now question is part of the same small window. With only the Main queue nothing changes.
- Queue schedules, in Edit queue: start on chosen weekdays or on one date, a start time and an optional stop time, "When done" (do nothing, sleep, hibernate, shut down or restart, with the usual cancellable countdown), and "Allow running at the same time as other queues" (off by default, so a queue waits behind a running queue). A scheduled queue shows a clock and "Starts Tuesday at 23:00" in the sidebar. The timer checks once a minute, stops a queue politely at its stop time (its downloads stay queued), starts a window that is already open when NeoDM starts, and handles clock changes. A start missed while NeoDM was closed runs only if the window is still open. A scheduled start never asks you anything.
- Downloads at once per queue. Each queue has its own number in Edit queue, starting from the number in Options > Downloads; a queue without its own number follows the Options number, including changes made while NeoDM runs.

- Link grabber packages. When the pasted links are clearly the parts of one set (Part_1 to Part_4, name.part1.rar, name.z01, name.001, "name (1 of 4)", name_01 and the like, on the same site with the same name), the grabber suggests one package for them: the shared name (or "Files from the site" when the names are only Part_N), a queue of its own, and a "Start automatically" tick that is on by default, so "Add and start" begins the queue without more clicks. You can change the name and the queue. A name you typed is never replaced, and a single numbered file is never grouped.
- Page links. A link that answers with a web page instead of a file (many file hosts do) is opened in the NeoDM browser, one link at a time, in order, in a small window that does not take the focus. NeoDM waits for the page's own timer, clicks the page's own download button (Download, Free download, Slow download, Create download link, Continue; never Premium or Buy), captures the download and gives it to the same download in the package, which then continues in its queue. A window lists every link with its state: waiting for the site's timer, needs you, ready or failed.
- "This site needs you." When a page shows a captcha, a sign-in or another human check, or has no download button NeoDM can recognise, the NeoDM browser window comes to the front with a plain message and NeoDM waits. You finish the check (or click the button yourself) in that window and NeoDM continues by itself. "Show the window" and "Skip this link" are in the list window. NeoDM never solves a captcha, never skips or speeds up a timer, never calls hidden addresses and only follows the site of the link you pasted.
- The download tab view shows which queue the download is in and lets you move it to another queue.
- The Queues header in the sidebar can be folded with its arrow and remembers your choice. With more than one queue it starts open.

### Fixed
- The text on the main (accent coloured) buttons was dark and hard to read on some themes, for example Save in the queue editor and Add in the queue chooser on the Light theme. The text colour is now always the one with enough contrast for the theme and your accent colour, also while the pointer is over the button.
- The sidebar label "DOWNLOADS" stayed pinned above the queue items when the list was scrolled and looked like a heading of the queue. It is gone.

### Changed
- The Scheduler button and menu entry now open the queue editor of the selected download's queue. The old scheduler window is gone; the queue editor replaces it. Downloads that were already scheduled keep their start time, and you can still give a single download its own start time: "Schedule..." is in the right-click menu, in the Downloads menu and on the bulk bar (for several downloads at once).
- Existing downloads move to a "Main queue" on upgrade and nothing is lost; the number from Options > Downloads is the Main queue's number.

## [1.15.0] - 2026-11-13

### Added
- Downloads as tabs. Options > Appearance has a new switch, "Show downloads as tabs" (off by default). When it is on, every download that would open its own progress window opens as a tab of one shared window instead. Each tab shows the file icon, the file name, the state and the percent (for example "Downloading - 12%", "Paused", "Failed", "Completed - 100%") and a thin bar under it in the same colour as the progress bars: blue while downloading, green when completed, yellow when paused, red when failed. Under the tabs you get the usual progress window for the selected download. A plus button at the end opens Add URL.
- Many tabs work: the tabs share the row until they reach a minimum width, then the row scrolls with arrow buttons, and the selected tab is always brought into view. Middle click closes a tab, Ctrl+Tab and Ctrl+Shift+Tab switch tabs, Ctrl+W closes the selected one, the tooltip shows the full file name, and every tab has a close button that shows on hover and on the selected tab. The tabs follow every theme, mirror in right-to-left languages, and work with the keyboard.
- Closing a tab: a finished, failed or paused download simply closes. A download that is running or waiting in the queue asks "Cancel the download" or "Hide (keep downloading)", with "Remember my choice". Hiding closes the tab and keeps the download going; double-click the download in the list to open it again. Closing the whole window with running downloads asks once for all of them. The remembered answer can be reset in Options > Appearance.
- A new download is opened quietly in the shared window: if you are working in another app, the window appears without taking the focus and its taskbar button flashes.
- A question when you add to a busy queue. If you add downloads to the queue while as many downloads as your "Downloads at once" number are already running, NeoDM asks: wait in the queue (the default), download now alongside the running ones (only for the new download, your number stays), or change "Downloads at once" with Apply. A list of downloads (a playlist, the link grabber, several selected rows) asks once for the whole list. "Remember my choice and don't ask again" stops the question; Options > Downloads has "Ask when adding to a busy queue" to bring it back. Nothing is asked when a slot is free, when nothing is running, or for starts that happen by themselves (scheduled downloads, resuming at startup).

### Fixed
- The browser connection helper's built-in self-check wrote two of its result lines to the wrong output, which broke the helper's own framing test. Only the self-check was affected.

### Changed
- New installs now start with 1 download at a time (it was 3). Everyone who already has a settings file keeps the number they have.
- "Downloads at once" in Options now takes effect right away, without restarting NeoDM.
- The progress window's content is now one reusable piece used by both the separate window and the tabs.
- The browser extension has the same version as the app. Its files did not change.

## [1.14.0] - 2026-11-11

### Added
- Subtitles that a video player loads separately. Many streaming sites do not list their subtitles in the stream itself: the player fetches a .vtt or .srt file on its own. The browser extension now notices those files for the page you are on (only the address, language and format are kept, in memory, for at most 20 files per tab, and forgotten when you leave the page). When you send a stream to NeoDM they travel with it.
- A small note under the Download stream button on the page ribbon: "Subtitles found: English. For other languages, pick them in the player first." It lists the languages seen so far, has its own close button and never shows when no subtitle file was found.
- The stream window has a Subtitles list for those files. None is ticked by default, your Windows language is highlighted, and you choose between embedding them in the video (MP4 and MKV) or saving them as separate .srt files. The window says that only languages the player loaded are listed. After the video is written NeoDM checks that it really contains a subtitle track and falls back to separate .srt files with a message if not.
- WebVTT files convert more carefully to .srt (byte order marks, other text encodings, tags, notes, style blocks and cue settings), and a subtitle file larger than about 2 MiB is refused.

### Changed
- The extension, the browser connection helper and the app accept an optional list of subtitle files with a stream capture. An older extension, helper or app ignores it.

## [1.13.2] - 2026-11-11

### Fixed
- The proxy no longer touches everything. Before, one proxy setting was used for update checks, pictures, torrents and downloads alike, so a local proxy that cannot carry some of that traffic broke it: update checks failed, YouTube pictures stayed empty and magnets found no peers (torrents through a proxy have to switch off DHT, which a bare magnet depends on). Options > Proxy now has "Use the proxy for": file downloads (on for an existing proxy), torrents (off), YouTube downloads (off) and "Also use the proxy for update checks and pictures" (off). An existing proxy keeps working for file downloads only. One policy decides which proxy each kind of request may use, and a test fails when new code creates an HTTP client without it.
- YouTube pictures that were logged as "cancelled" were really timeouts: a slow connection hit the 15 second limit and the picture was given up at once. Each picture now gets 15 seconds, then one retry. The log (thumbs\trace.log) says timeout, network error, status or cancelled by the window, and names the proxy when one carries the request.
- Open on a downloaded installer (an .msi or .exe) now closes the window like Open folder does. Windows asks "Open File - Security Warning" from inside the launch call for files marked as downloaded, and the call waits for the answer; NeoDM ran it on the window thread, so the window froze and stayed. The launch now runs in the background and counts as done once Windows accepted the request. A failed launch still keeps the window open with its message.
- A torrent whose save drive was unplugged no longer stays broken. Resume now checks the save folder first. If the drive is not there, the torrent shows "Drive not available: E:\ Reconnect it and press Resume." and stays stopped. When the drive is back, Resume starts the torrent again from a fresh engine handle without restarting NeoDM. A torrent whose drive is missing when NeoDM starts is kept in the list instead of being dropped.

### Added
- Options > Proxy shows which proxy types are accepted (http://host:port, https://host:port, socks5://host:port), fills type, host, port and login from a pasted address, shows the detected type, says what goes through the proxy and what goes direct, and warns when an HTTP proxy is used for torrents (many refuse peer ports; SOCKS5 is better).
- The bundled YouTube helper gets the proxy (with the right scheme for SOCKS5) only when the YouTube switch is on.
- A magnet that finds no peers now says why after 15 seconds: how many UDP trackers answered, the listen port and port mapping, whether a proxy carries torrent traffic, and the likely reason.
- Update check failures name the proxy when one was in use.

## [1.13.1] - 2026-11-11

### Fixed
- Open and Open folder now close the window users actually see after a download finishes: the progress window in its finished state. 1.13.0 wired the close-after-open behavior only into the separate complete dialog, so for most people nothing changed. Both windows now close after a successful open unless the keep-open option is on; a failed open keeps the window with its message. Verified by clicking the real buttons in the real app.
- Magnet links find their metadata again. The search gave each attempt only a few seconds, and while a timed-out attempt was still saying goodbye to its trackers, every following attempt was refused by the engine ("already registered"), burned itself up, and the last refusal even escaped as an error, so a magnet failed after about 25 seconds with peers already connected. Attempts now wait out that wind-down, a refused attempt no longer counts, metadata that arrives during the wind-down is kept, and each attempt gets a longer slice. Measured on a real magnet link: metadata in about 1.5 minutes (with its trackers) and in a few seconds from a bare info-hash link, where 1.13.0 always failed after 25 seconds.
- YouTube subtitles arrive again. When this was reproduced, YouTube answered "429 Too Many Requests" for caption files requested the normal way, so a subtitle job ended with "could not fetch subtitles" and nothing was embedded. Captions the creator uploaded are now requested through the embedded TV player, which served them in every measurement; verified with a real video, and the embedded tracks (MP4 and MKV) now show up in players with their language and a readable name like "English". When YouTube refuses automatic captions the job says so instead of claiming success.
- An embed that writes no text track (it can happen silently) is now detected with a stream check of the finished file; the job then reports the problem and keeps the .srt files next to the video instead of claiming success.

### Added
- Thumbnail loading writes a small diagnostic log (`thumbs\trace.log` in the state folder, bounded) naming each picture address tried and the result, so a "no pictures" report can show the reason. The real fetch path was checked against the live picture hosts and decoded the pictures.

## [1.13.0] - 2026-11-08

### Added
- Options > General has "When Windows starts NeoDM": minimized to the tray (the default), a normal window, or maximized. It applies only when Windows starts NeoDM at sign-in. Opening NeoDM yourself always shows the normal window.
- Options > Downloads has "Keep the window open after Open / Open folder" (off by default).
- The NeoDM browser now has tabs. Open it from Tasks > NeoDM browser. It has a new tab button, close buttons on tabs, Ctrl+T, Ctrl+W, Ctrl+Tab and Ctrl+Shift+Tab, tabs for links that open a new window or a middle click (up to 12 tabs), page titles on the tabs, a Home page with an address box, an address bar you can type in (a web address opens as it is, with https added when you leave it out; other words are searched; other kinds of addresses are refused with a hint), and Back, Forward, Reload and Stop. A download that starts in any tab is sent to the normal NeoDM window (Add to queue, Start now or Schedule) and the browser stays open. When a page plays a video, a small bar at the bottom offers Download this video. Sign-ins are kept between runs in the browser's private folder, and Options > Downloads still clears them. The failed-download button works as before.
- The single-video YouTube window shows the video's picture and title next to the quality choices.
- YouTube format picker. The long list of every format is replaced by short steps: Type (Video + audio, Video only, Audio only), Container (MP4, WebM or MKV, only the ones that can hold the chosen streams), Resolution (Best and the sizes the video really has, each with its codec, frame rate and an estimated size on a second line) and Audio quality. A line at the bottom says what you will get, for example "1080p MP4 plus audio 128 kb/s, about 112 MB". When a container needs the streams repackaged (nothing is re-encoded) the window says so. "Show all formats" opens the full list for advanced use, grouped, searchable and sortable; picking a format there replaces the steps above. The Playlist window uses the same words and has a Container choice too.
- Subtitles for YouTube videos. When a video has captions, the window shows a Subtitles row: the ones the creator uploaded first, automatic captions below, none ticked, and your Windows language highlighted. Choose Embed in the video (MP4 gets text tracks, MKV keeps many tracks, WebM cannot hold them so the file becomes MKV and the window says so) or Save as separate .srt files next to the video. The captions are looked up in their own small helper call that reads only the language names, never caption text. The job shows a "Fetching subtitles" step. A subtitle problem never fails the video: it ends with a short note. Audio-only downloads skip subtitles.
- Subtitles for streams (HLS and DASH). When the stream lists subtitle tracks (HLS subtitle renditions, DASH text tracks that are one plain WebVTT or SubRip file), the stream window offers them with the same Embed or Save separately choice. Embedding works for MP4 and MKV files; other file types get separate .srt files with a note. Subtitles that a site loads on its own, outside the stream list, cannot be seen and are not offered; the window says so. The Playlist window has one global subtitle choice: none, your Windows language when a video has it, or a list of language codes.

### Changed
- In the download complete window, Open and Open folder now close the window once the file or folder has opened. Turn on the new option to keep the old behavior. If opening fails, the window stays with its message.
- The startup entry written by the installer now carries a `--startup` marker so NeoDM can tell a Windows start from a manual start. NeoDM rewrites an older entry of its own that has no marker; other programs' entries are never touched.
- The on-video corner button's × now hides it at once, with no message. The side ribbon keeps its Undo message after Hide for now, Hide on this website or Hide everywhere, but the message is now small, see-through, in the ribbon's own corner (never over the video), and fades away by itself within 5 seconds.
- Settings file format version 11 (the two new options start at their defaults).

### Fixed
- Picture previews in the Playlist window now load. YouTube's listing gives picture addresses that answer in a format the window cannot show, so every picture was left empty. NeoDM now asks for the plain JPEG address (medium, then high, then small size), shows a neutral placeholder for videos without a picture, and asks again for a failed picture when its row is scrolled back into view.

## [1.12.0] - 2026-11-07

### Added
- The NeoDM browser. When a download fails and the site may need your sign-in, the progress window has a new button, "Open in NeoDM browser", under the message, and the failed download's right-click menu has the same entry. It opens a small window with its own private profile (separate from your web browser) at the page the download came from. Sign in, start the download on the page, and NeoDM takes it over: the same failed download continues with the new sign-in details (no second download), and the window closes. Back, Forward and Reload buttons, the site name in the address bar, a status line, all themes, right to left and small sizes are supported. Options > Downloads has "Clear NeoDM browser data". If the Microsoft Edge WebView2 runtime is missing, the window says so and links to Microsoft's page instead of failing.
- The side ribbon has a minimize button. It folds the ribbon into a small tab for that website, remembered until you click the tab to restore it.
- The extension popup has a separate switch, "Show media button on videos", next to "Show side ribbon".

### Changed
- The side ribbon and the on-video button are now independent. The side ribbon's × still opens Hide for now, Hide on this website and Hide everywhere, but these only affect the side ribbon. The on-video button has its own ×, with no menu, which hides it for that page view only. Hiding the side ribbon on a website no longer hides the button, and the other way round. Your 1.11.0 hidden websites now belong to the side ribbon, and the on-video button is switched on. The popup list is titled "Sites without the side ribbon".
- Downloads no longer write anything on the system drive when the destination is on another drive. Part files, the joined copy, streaming pieces and the YouTube helper's temporary files are kept in a hidden folder next to the destination file (named after the download, ending in .ndmpart) and the file is moved into place by a rename on the same drive. Free space is checked on the destination drive. Removing or cancelling a download deletes that folder. A download started by 1.11.0 and paused keeps working: its parts are found where they were.
- The failure message under a refused download now points at the "Open in NeoDM browser" button instead of the extension settings.
- A download that is sent to another website (a redirect) now carries the address of the page it started from, without the page path, the way a browser does. Some download hosts refuse requests that arrive without it. Cookies still never leave the first website.

### Fixed
- 403 Forbidden after a redirect to another website that wants to know the page the download came from. Other 403 causes were checked with test servers (browser identity, missing page address, refused HEAD or range probes, range-only refusals, cookie required, accept header required) and already worked. Two causes are not handled and fail with a clear 403 message: a server that refuses the browser's own captured User-Agent, and a firewall that refuses the plain "identity" encoding (answering would need NeoDM to decode compressed downloads).

## [1.11.0] - 2026-11-04

### Added
- NeoDM now checks the extension version for each browser on its own (Chrome, Edge, Brave and other Chromium browsers). The extension tells NeoDM which browser it runs in and its version, once when the browser starts and with every captured download. Options > General lists each browser with its version and whether it matches, and says how to fix it. When a browser has an outdated extension (or one that is newer than the app), a small notice names the browser: "The NeoDM extension in Microsoft Edge is outdated (version 1.10.0, app version 1.11.0) and might cause problems." It appears once for each browser and version, never as a modal dialog, and never takes the focus. The capture dialog shows a quiet line above its buttons while the capturing browser is outdated.
- Magnet links: Options > Torrents has a new switch, "Add open trackers to magnet links", on by default, with a list you can edit (up to 20 udp, http or https addresses). While NeoDM looks for the file list of a magnet link it also asks these trackers for peers. Private torrents never get them.
- Magnet links show what they are doing: "Looking for peers: DHT nodes 17, connections 3. Attempt 2 of 5". When nothing arrives, the message says the likely reason (the DHT network could not be reached, nobody with the torrent answered, or peers connected but sent nothing) and offers Retry.

- The YouTube window explains itself. The first button now reads "Step 1: Load video info", a line below it says to load the info first and choose a quality second, and the download buttons stay off until the info is loaded (their tooltip says why). While the info loads there is a progress panel with a percentage bar, a plain line for the stage (preparing the tools, contacting YouTube, solving the player challenge, reading the formats, building the list), the seconds elapsed and a Cancel button. NeoDM follows the helper's own progress lines for the stage; the percentage is an estimate that stays below 95 until the answer arrives, and the panel says so. Errors show a plain message with a Copy button.
- YouTube playlists in bulk. Paste or drop a playlist link, or use the extension popup or the right-click entry on a playlist link, and the Playlist window opens. It lists every video with a checkbox, thumbnail, title, channel and length (unavailable ones are shown and switched off), a filter, Select all, Select none and Invert, the selected count and total length. Video quality, audio quality and Audio only (with MP3) apply to all selected videos, and each row can override them. Choose the folder, a package name, numbering (01 - Title) and Downloads at once (1 to 4, default 1, also in Options > Downloads), then Download now, Add to queue or Schedule. Each video is its own job in one package and reads its formats when it starts; a rate-limit answer pauses the rest of the package. Mixes and account lists are refused, and at most 500 entries are read. Thumbnails come from YouTube's image servers, only for the rows on screen (documented in PRIVACY.md).
- Add URL, paste, drop, the link grabber and bulk import open the YouTube window for a YouTube video link and the Playlist window for a playlist link. Add URL shows "YouTube link detected" while you type. A watch link with a playlist asks whether you want this video or the whole playlist, and several video links offer one by one or one shared quality.
- The × on the media ribbon and on the video button opens a menu: Hide for now, Hide on this website, Hide everywhere. The extension popup lists the hidden websites (up to 500) with a Remove button each and "Show on all websites", and its ribbon and video-button switches are the way back from Hide everywhere. No new permission: the settings use the storage permission the extension already had, and nothing leaves the browser.

- Completion options say what they do. "Show a completion window when this download finishes" and "Bring this progress window back when the download finishes" have their own wording and one line of help each in the download window and in Options > Downloads. The "Turn off computer when done" checkbox is replaced by a "Power options when done" list: Do nothing, Sleep, Hibernate (only when this PC supports it), Shut down, Restart, Lock. A setting made with the old checkbox shows as Shut down. Force applies to Shut down and Restart only. Every power action still shows the 30 second countdown with Cancel.
- Selection checkboxes in the download list, with a header checkbox that checks or clears the downloads that are shown (a search or filter keeps the others as they were). Checked downloads get a bar above the list with Resume, Pause, Add to queue, Move to..., Copy links, Remove, Remove with files and Clear selection. The bar asks the same confirmation as the Remove button, and shows how many checked downloads a filter hides. Space checks the highlighted row and Ctrl+A checks everything shown. Which rows are checked is never saved; View > Show selection checkboxes (on by default) turns the column off.
- "Add to queue" for paused, stopped and failed downloads, in the right-click menu, the Downloads menu and the bulk bar. It lets the download start when a queue slot is free (or at its schedule time); "Resume now" starts it at once. Torrents have no queue state and keep Resume only.
- Update notifications (Options > General): Quiet (the default) checks in the background and shows an "Update available" button in the status bar and a Help menu entry, and nothing else: no window, no focus change. "Notify me when idle" adds one notice per version, only when Windows says you can be notified, no full screen app, game or presentation is running, and you have been idle for a minute. Off makes no automatic request. "Check now" is next to the choice. Checks start 20 to 80 seconds after launch and then every 22 to 26 hours, never on a fixed beat. Skipping a version removes the button.
- The taskbar button of the main window shows progress: the most complete active download in the normal colour, paused downloads in Windows' paused colour, and an indeterminate bar when no active download knows its size. It is cleared when nothing is active and when NeoDM exits, and put back after hide to tray. Windows chooses the colours.
- One schedule control in every dialog that asks for a start time (Add URL, file, stream, YouTube and Playlist windows, and the Scheduler): a text field in your own date and time format, a calendar drop-down (week starts as in your region, days before today off), hour and minute boxes with arrows (12 or 24 hour clock as in your region), "In 1 hour", "Tonight" and "Tomorrow" buttons, and a plain line such as "Starts Thursday November 5 at 11:00 PM". The field, calendar and boxes stay in step both ways; an empty, unreadable or past time shows a message under the field, and so do times that do not exist or happen twice when the clock changes. The older yyyy-MM-dd HH:mm still works.
- Every window now gets its dark or branded title bar before it is shown. Message boxes (Yes/No questions) are NeoDM windows in the theme instead of white system boxes.

### Changed
- The YouTube window's buttons are now Download now (starts at once), Add to queue (starts when a queue slot is free) and Schedule..., the same words as the file and stream windows. The old "Queue paused" and "Add / schedule" are gone; Pause and Resume stay in the job's context menu.

- The playlist, YouTube and file windows use one wording for the queue button everywhere: "Add to queue" (also in the link grabber and every language).
- The sidebar arrow of All downloads is centred on its row at every size, and the extension's hidden-sites list now says "media button and ribbon" because it hides both.

### Fixed
- Bulk import never opened the YouTube or Playlist window for the YouTube lines it found, because the router refused to start while the import window was still counted as open. It now starts after the import window closes.
- A window opened after the theme was chosen (for example Scheduler) could show a white title bar with black text, because the title bar colours were applied after the window was first drawn. They are applied before it is shown, and the frame is redrawn.
- Magnet links without a tracker (only an info hash) did not fetch their file list on some networks, while the same torrent as a .torrent file worked. The torrent engine starts its DHT with one built-in router, and that router never answered there, so the DHT stayed empty and no peers were found. NeoDM now also asks another public router for DHT nodes, retries the search up to five times with a pause between attempts, saves the DHT node list regularly, and reuses the file list it already fetched when you add the link.

### Removed
- The setup no longer offers the browser extension policy option (the checkbox "Also install through browser policy" and the INSTALL_POLICY setting). It only worked on managed PCs. Installing or updating NeoDM removes a policy entry that an older NeoDM version wrote, and leaves every other policy alone. The browser connection (native messaging host) and the trusted extension IDs are unchanged.

## [1.10.0] - 2026-11-03

### Added
- The All downloads entry in the sidebar has an arrow that opens and closes a list of categories: Compressed, Programs, Videos, Music, Pictures, Documents, every category you made in Options > Save To, and Other for files that match nothing. Each entry has a line icon, its name and the number of downloads. Choosing one shows that category in every status. A file goes to the same category that decides its save folder: your address rules first, then your extensions, then the built-in address rules, then the built-in extensions. A status entry (Downloading, Paused and so on) or All downloads clears the category choice, and the search box narrows inside whatever is chosen. The counts update as downloads change. The list opens and closes with the arrow, with Left and Right (swapped in right-to-left layouts) and is remembered between runs. If the chosen category is renamed, deleted or switched off, the list goes back to All downloads; a category that becomes empty stays chosen with a count of 0. It works with screen readers as an expandable list, follows every theme and scrolls in small windows.
- Pictures is now a built-in category (jpg, jpeg, png, gif, webp, bmp, svg, tif, tiff, heic, ico) with its own folder in Options > Save To. New downloads of these files go to a Pictures folder inside the download folder unless a category of yours matches first. A category of yours that was already named Pictures is kept as "Pictures (custom)".
- File icons: every file name in the download list shows a drawn page with a folded corner and the file extension written inside it (ZIP, MP4, PDF and so on, up to four letters). The colour shows the type: archives amber, video purple, audio blue, programs and installers green, documents red, pictures pink, disc images blue-violet, everything else grey. Every theme has its own set of colours that keep the letters readable (4.5:1 or better), the icons stay sharp at 100 to 200 percent scaling, are drawn once per type and theme, and are not mirrored in right-to-left layouts. A download without an extension shows a plain page, a torrent of several files shows a folder, and streams and YouTube downloads show the type of the finished file.
- Progress bars take the colour of their state everywhere (download list, download windows, pieces bars, update, tool install, link check): Downloading blue, Completed green, Paused amber, Failed red, Queued and Scheduled slate, Seeding teal. Merging, converting and joining are work in progress and use the Downloading blue. The colour fades smoothly when the state changes (it changes at once when Windows animations are off), and a bar with an unknown total is a full bar in the same colour. Every colour keeps at least 3:1 against the bar track and the normal, hover, selected and unfocused-selected row, in every theme and with custom accents.
- Optional soft sweep on the bars of downloads that are receiving data: a light band of the same blue moves over the filled part in about two seconds (right to left in right-to-left layouts). It is the same hue as the bar, never lowers its contrast, and stops for paused, queued, failed and finished downloads and when no bytes move. Options > Appearance has the new checkbox "Animate progress bars while downloading" (on by default, also for existing users), which applies at once. It is off whenever Windows animations are off, and the checkbox then shows a note. One shared timer at about 30 frames a second drives every bar; it runs only while a bar that is receiving data is visible and a window is on screen, so nothing runs when the window is minimised or hidden in the tray.
- The status bar shows the activity of the shown disk next to its size: read and write speed ("R 3 MB/s  W 12 MB/s"), how busy the disk is, and a small line chart of the last 30 seconds in the theme accent colour. Clicking still shows the next disk and the activity follows it, and the tooltip lists every disk with its numbers. The numbers glide, are read once a second only while the window is on screen, and nothing is shown for a disk that has no Windows performance counters. In a narrow window the chart goes first, then the speed text.

### Changed
- The settings file moves to schema 10 (Pictures folder, category list state, animation switch). Older settings load unchanged.

## [1.9.1] - 2026-11-03

### Added
- Added a short credit and reuse notice to the About window (all ten languages), the README and a new NOTICE file. NeoDM stays MIT licensed: the copyright and licence notice must stay with copies of the code, and anyone reusing NeoDM code is asked to credit unlimitedera and link to the project.

### Fixed
- Grab download info in the YouTube window no longer ends with "The YouTube tool failed. Check the network or try a newer NeoDM release." and empty quality lists. NeoDM used to ask the helper for everything it knows about the video. For most videos that includes automatic captions in every language, which made the answer over 11 MB and was refused as too large. NeoDM now asks only for the title, availability and the list of formats, which is a few dozen kilobytes.
- An answer that is too large or cannot be read now shows "The video metadata is invalid or too large." instead of the generic tool failure. Cancelling still closes the window quietly, and a video that is live, upcoming, protected or private still shows its own message.
- When the helper fails for a reason NeoDM does not recognise, the error area keeps the usual message and adds a selectable "Details" line with the last error line the helper printed, so a report can say what happened. The new label is translated in all ten languages.
- Formats that only hold thumbnails or storyboards are not listed as qualities.

## [1.9.0] - 2026-11-02

### Added
- The sidebar has crisp line icons for every filter and for Import URLs and Resume all paused. They are drawn as vector shapes, follow the theme colours and stay readable when a row is hovered, selected or unfocused.
- The Status column is coloured by state: Completed green, Downloading blue, Paused amber, Failed red, Queued slate and Seeding green-teal. Every theme has its own set of six colours that read at 5:1 or better on its row, hover and selected backgrounds, also with a custom accent. A failed download that can be retried shows "Failed, click to retry", and a click on it retries.
- The status bar shows the used and free space of one disk with a thin usage bar, starting with the disk of the download folder. Click it (or press Enter or Space) to show the next disk, Escape returns. The tooltip lists every disk. The disks are read every five seconds only while the window is on screen, and an offline network folder shows "not available".
- The download window has a Disk row (drive, free space) and a Disk activity row with this download's write rate and, where Windows provides it, how busy the disk is. Numbers move smoothly, unknown values stay unknown, and a plain warning appears when the free space is lower than what is still to download.
- New Deep Navy theme: a deep navy window, slightly lighter sidebar and panels, thin borders, a blue accent, mint highlights, rounded cards and pill buttons. Live preview, custom accents and every row state work like in the other themes.
- Custom categories in Options > Save To. Add, rename, reorder and delete your own categories. Each has a name, a folder (inside the download folder, or a full path), file extensions with presets (documents, archives, audio, video, images, programs, e-books) and optional address rules. An address rule is a site such as example.com (also its subdomains), a pattern with * and ? such as *.cdn.example.com, or a pattern with a path such as example.com/files/*. It is checked against the link and against the site of the page the link came from. The five built-in categories stay editable (folder, extensions, address rules, on or off) but cannot be deleted, and one button puts them back to their defaults. Order: a folder you choose yourself first, then your categories from the top (address rules, then extensions), then the built-in ones, then the download folder. The same rules apply to normal downloads, streams, YouTube, torrents, the capture dialog preview and the final saved path, also after the server settles the file name. Folders that go outside the download folder with "..", use reserved Windows names or device paths, or pass through links (junctions, symbolic links) are refused with a plain message.
- Link grabber (Tasks > Link grabber, the sidebar button, Ctrl+Shift+V, or the buttons in the empty list). Paste or drop any text, a .txt, .csv, .m3u or .json list, or a web page's text and NeoDM finds the http and https links: repeats are skipped, trailing punctuation and brackets are handled, up to 5000 links of up to 8192 characters each. A table shows file name, site, size and status with tick boxes, a filter box, a site filter, select all, none and invert, and renaming. Links already in your downloads start unticked. "Check links" asks each site for the size and whether the file exists (at most four at a time, can be stopped, skips links that look single use and stream playlists). Choose a package name and save by the category rules, in a folder, or in a new folder named after the package. Add to queue starts the downloads within your connection limit in table order, Add paused keeps them waiting. Downloads show their package in a new Package column and the search finds package names. The grabber is generic: it does not read web pages for hidden links, solve puzzles, skip waiting times or use accounts. A link that returns a web page instead of a file fails with the usual message.
- Optional clipboard watching for link lists (Options > Downloads, off by default). When on, copying text with two or more web links opens the link grabber. It reads only text you copy while it is on, never what was there before, and ignores text NeoDM copied itself.
- The empty download list is now a dashed drop zone with an icon and the buttons Add URL, Add torrent and Link grabber. Drop links, text or a list file to open the link grabber with them, or drop a .torrent file to add a torrent. It follows every theme, right-to-left layout and window size.

### Changed
- The YouTube "protected streaming format" message is removed from the extension popup, the on-page note and the on-video button, in every language. On a YouTube watch or shorts page Send to NeoDM is the only action, and a YouTube page with nothing to send shows nothing.

### Fixed
- The "Resume all paused" sidebar button no longer cuts off its last word. Sidebar buttons wrap long text and the sidebar grows a little for longer translations, in every theme, language and scaling.
- The five category folder boxes in Options > Save To (Programs, Compressed, Music, Video, Documents) no longer show clipped, garbled text. The rows were fixed at 38 pixels while each box needs more, which squeezed the text area; rows now size to their content, in every theme, at 100 to 200 percent scaling and at small and large window sizes.

## [1.8.0] - 2026-11-02

### Added
- Both extension packages include the popup, link context-menu and on-video Send to NeoDM handoff. Only the canonical page URL and protocol metadata go to the desktop chooser, with no browser cookies or automatic download. Store rejection or removal remains a policy risk; no store approval or compliance is claimed.
- Grab download info shows an indeterminate loading indicator. Video quality and audio-only selection are separate, and the destination follows the configured Video or Music category unless edited.
- Helper telemetry preserves selected format sizes, combines video and audio bytes, accepts estimated and fragment totals, and reports download and processing phases instead of HTTP connection placeholders.
- Live numeric displays interpolate between measured samples and respect reduced-motion settings.

### Changed
- Installed helper discovery verifies pinned executable sizes and SHA-256 hashes before launch, with runtime files kept in writable app state. Developer builds without the helper bundle fail clearly and never download it at runtime.
- Bundled-tool packaging remains blocked until the exact corresponding-source and dependency notice material is verified. This version has not been published.

## [1.7.1] - 2026-11-02

### Added
- The manually loaded extension offers an explicit "Send YouTube link to NeoDM" popup button for supported watch, shorts and youtu.be pages, plus a dedicated right-click video-link entry. It sends only the canonical page URL and opens the existing desktop quality dialog. No browser cookies, request identity, manifest text or media fragments are sent by this action. Nothing starts before a desktop choice, and tool installation still requires consent.
- Strict host, path and video-ID validation in the extension, native host and desktop. Duplicate pending links are refused, disconnected dialogs cannot submit, and older hosts or running apps return an update error without falling back to an ordinary file download.
- Separate, auditable build-time extension variants, both version 1.7.1. The manual CRX and unpacked package include handoff. The store ZIP removes its code, UI and messages and keeps the prior no-YouTube behavior. No runtime store-ID detection, reviewer detection or remote flag is used. Store approval is not guaranteed.
- Regression tests cover actual packaged store code, canonical links, invalid inputs, absent and older apps, cancellation, pending limits and real current-user pipe fixtures. Real Chromium smoke uses a throwaway profile and mocked native transport, not a signed-in browser or a real YouTube download.

## [1.7.0] - 2026-11-01

### Added
- Desktop Add URL accepts individual public YouTube video pages, with video quality, separate audio quality, original audio-only saving and optional MP3 conversion. Only videos you own or have permission to download are supported. Live, protected and sign-in restricted videos are refused.
- Optional yt-dlp and Deno installation requires explicit consent. Official versioned downloads have pinned sizes and SHA-256 hashes, checked at installation and before every launch. The standalone extractor bundles EJS. ffmpeg remains optional and is requested when merging or converting is needed.
- YouTube jobs use the existing persistent queue, schedule, progress, pause, resume and remove controls. Pause stops the helper. Resume restarts it and lets it reuse partial files where supported, without promising byte-range resume. Speed limit changes apply after pause and resume.
- Deterministic fake-process tests and WPF dialog tests. An opt-in network test is separate from the normal suites.

### Changed
- Bulk import explains that YouTube quality selection and tool approval need Add URL.
- The extension package version matches 1.7.0. Its YouTube unsupported message and behavior are unchanged. No new YouTube action or permission was added to the store extension.

## [1.6.0] - 2026-10-27

Streaming downloads (HLS and DASH): the download engine can now save videos that a site delivers in many small pieces.

### Added
- Streaming downloads (HLS and DASH) in the download engine: playlists (`.m3u8`) and manifests (`.mpd`) are read, the pieces are fetched in parallel (up to 16 connections), joined in order and saved as one file. Finished pieces are remembered, so pause, resume and a restart of the app continue where the download stopped.
- Plain delivery encryption (AES-128 with a key address you can open over http or https) is decrypted while downloading. Streams that need a license (DRM) and live streams are refused with a clear message.
- Videos that come as separate picture and sound tracks, or transport streams you want as MP4, are joined without re-encoding by a helper tool (ffmpeg). The tool is downloaded only when you ask for it, from one pinned address, and is checked against a fixed SHA-256 before it is used. Without it the picture and sound are saved as two files and the download says so.
- A plain download of a link that turns out to be a playlist or manifest is still refused as before, and the failure now says it is a stream so the app can offer the streaming path.

- A stream dialog (a new window like the download dialog): NeoDM reads the playlist ("Reading the playlist...", with Cancel), then shows the file name, the quality (best one preselected, with resolution, rate and an estimated size), the sound track when the picture and sound are separate, the file type (MP4 or TS) when both are possible, the folder with the category folders, and the estimated size and length. Buttons: Start now, Add to queue, Schedule and Cancel. Live streams, protected (DRM) videos and unreadable playlists are explained in plain words and can be copied.
- The browser extension offers streams: a page with an HLS or DASH video gets the "Download stream" button, the ribbon, the popup list, the picker and the right-click menu entry. The extension sends only the playlist address with the page title, the page address, the cookies and the browser identity it sends for a file; it never sends the playlist text. Protected (DRM) and live streams stay listed with their reason ("Protected (DRM)", "Live stream: only finished videos can be saved") and send nothing. The popup summary counts streams.
- Add URL and the bulk import send an address that ends in .m3u8 or .mpd to the stream dialog (bulk import adds it with the best quality). A plain download that turns out to be a playlist now says "This address is a streaming playlist, not a video file." and offers "Download as stream" (button in the progress window and a context menu entry); the stream keeps the referer, cookie and browser identity and the failed entry is removed.
- Streams in the list show a "Stream" label and an estimated size that becomes the final size. The progress window shows "Pieces: 120 of 800" and a bar instead of the connection table, with the steps "Downloading pieces", "Joining pieces" and "Merging with the video tool". The completion window says when the picture and sound were saved as two files because the video tool is missing and offers "Install ffmpeg and join them"; the join copies the tracks without re-encoding.
- Options > Downloads: "Video tool (ffmpeg)" with status, Install, Remove, a result message that can be copied, the choice "Use ffmpeg found in PATH" (off by default), a licence link, and "Stream connections" (1 to 16, default 8).
- Native messaging: an optional `stream` field ("hls", "dash" or "auto") on a capture request. Older extensions and older apps keep working; the reply is unchanged.

### Changed
- The browser extension no longer says that streams cannot be saved yet; only protected and live streams are refused, each with its own reason.
- A failed plain download of a playlist keeps its cookie in memory (never saved) so that "Download as stream" can send it again.
- The stream dialog's folder is the folder that is used (the category folder is shown and applied).

## [1.5.9] - 2026-10-27

The extension's cookies option is on by default, and the app can stop asking before it opens a finished download of a safe kind.

### Important for the browser extension
- The extension now asks for the browser's `cookies` permission as a required permission (it was optional before). Browsers turn off an extension update that adds a required permission until you approve it, so if you installed NeoDM Integration from the Chrome Web Store you will see an approval prompt once after the update (in Chrome: the extension is shown as disabled with a request in the extensions page or the menu; press Review or Enable). Until you approve it the extension stays off. The manually loaded extension needs a reload (remove it and use Load unpacked again).
- The option can be turned off at any time in the popup (Include authentication cookies). Turning it off only stops NeoDM from using the cookies; nothing is asked or removed. The permission itself stays granted until you remove the extension.

### Added
- Popup: "Include authentication cookies" is on by default. For a download without a captured request (the video button, the ribbon, the right-click menu and the popup list) the extension reads the cookies the browser would send to that exact address and gives them to NeoDM. They are kept in memory only (not in storage, not in the capture log), up to 8192 characters, and go only to the NeoDM app on your PC. The cookies the browser sent with a captured download are still used first. Existing users get the option switched on once by the update; if you turn it off afterwards it stays off.
- A new confirmation window when you open a finished download (the list, the completion window and the progress window all use it): the same question as before in a window that follows the theme and the language, with the file name that can be selected and copied, Yes and No (No is the default), and for safe kinds a box "Don't ask again for <kind> files". Choosing it and pressing Yes remembers Yes for that kind. A No is never remembered.
- Kinds you can allow: Videos, Music, Pictures, Documents (pdf, txt, rtf, csv, epub, md) and Archives. Programs, scripts, shortcuts, Office files (they can hold macros), web pages and every unknown or missing extension always ask and have no box. The last extension decides, so video.mp4.exe is a program. A settings file edited by hand cannot switch off the question for these kinds.
- Options > Downloads > "Open finished downloads without asking": one box per kind, applied at once. Untick a box to be asked again. Programs, scripts, shortcuts and Office files always ask.

### Changed
- `cookies` moved from optional to required permissions; the popup no longer requests or removes a permission. The explanation under the option no longer says it is optional.
- The "Open folder" action is not affected.
- YouTube is unchanged: the page player exposes no direct file address, and NeoDM does not work around that.

## [1.5.8] - 2026-10-27

The extension's download button on videos now follows the video itself instead of guessing from timing. It works in frames, shows on every playing video, and says why when a video cannot be saved. The download windows let you select and copy links, errors and paths.

### Added
- The extension runs in all frames from the start of the page (also in sandboxed frames and about:blank frames that belong to a web page), so players embedded in other pages are covered.
- A small script in the page itself watches how the page loads media (requests, MediaSource buffers, the source of each video element). It only observes, calls the original function first, and switches itself off on any error. It talks to the extension through a private channel with a random name and token. The threat model is in SECURITY.md.
- Every file or stream is tied to the video element that received its data. Feeds that reuse one video element for many videos get a separate entry per video, and a video and audio pair is one entry with two parts.
- The video button shows on every playing or hovered video of at least 160 by 90 pixels, in a top corner, even when no file is known yet. States: ready, checking, choose (a picker when there are several sources), and cannot save (protected, stream in pieces, YouTube, nothing found yet) with the reason one click away.
- The cross (x) hides the button for that video until the page is reloaded, and offers "Don't show on this site" (managed in the popup), "Move to the other corner" and Undo. The corner can also be set in the popup.
- HLS and DASH playlists are detected and listed as "Stream (HLS)" or "Stream (DASH)" with the best quality and the length. They have no download action yet.
- The popup shows how many videos were found in how many frames and how many can be saved, a "Why is there no download button?" explanation, the sites without the button, and the extension version.
- Download windows: URL, status and error text (including the request attempts), file name, save path and referer can be selected and copied (Ctrl+C, right click: Copy, Copy all, Select all). The same on the capture dialog, the completion window, Properties and the error texts of the connection, update and About windows.
- Download list: right click gives Copy link, Copy file path and Copy error message (only when there is something to copy); Ctrl+C copies the link of the selected download.

### Changed
- A download started from a player inside a frame uses that frame's address as the page address (Referer), as the browser would.
- A video that only appears as a stream or as a protected video now gets a grey button with the reason instead of no button.
- Streams and playlists are never sent to the app; the app cannot join pieces before 1.6.0.

## [1.5.7] - 2026-10-27

Downloads taken from many sites no longer fail right away with "400 Bad Request" or "403 Forbidden". NeoDM used to send a bare request (its own name as User-Agent, no Accept, no Accept-Language, and a one-byte test request first), which many servers refuse even though the browser gets the file. A download taken from the browser is now repeated with the browser's own request headers, and when a server still refuses, NeoDM tries other shapes of the same request before it gives up.

### Fixed
- Captured downloads that failed with 400 or 403 on legitimate sites: the request now carries a browser User-Agent, Accept and Accept-Language.
- A link that works only once is no longer used up by a test request: when the server answers the first request with the whole file, that answer is the download.
- A server that allows only one connection (or a few) per link no longer fails the download: NeoDM halves the number of connections, down to one, and carries on from where each part stopped. Nothing is lost or mixed.

### Added
- The extension sends the browser's own User-Agent, Accept and Accept-Language for the download it captured (the same hop as the cookie and page address). They are kept in memory only, not saved and not in the capture log. Pages and buttons where no request was seen use the browser's own User-Agent and language list.
- Compatibility attempts: when the first answer is 400, 401 (without a sign-in prompt), 403, 405, 406, 409, 416, 429, 501 or 503, NeoDM tries up to five times with small pauses (it honours Retry-After up to 10 seconds): without the Range header, with the browser identity, with the site's own address as the page, and without a page address. What worked is remembered for that site until NeoDM closes. The attempts are listed in the progress window ("Request attempts") and in the final error. NeoDM never changes your IP address, uses no other route and does not answer challenges or logins.
- Options > Downloads > Identify as: Browser (recommended), NeoDM or Custom with your own User-Agent text. Settings migrate to Browser.
- Plain-words messages for a refused request (400, 401, 403, 404, 405, 406, 429, 5xx) in all ten languages, with the "Open the page in the browser" action for downloads that came from the browser.
- A name check no longer asks with HEAD again for a site that refused HEAD.

### Changed
- Requests without a browser behind them (a link typed into Add URL) use a browser-style User-Agent that still names NeoDM at the end, plus Accept and Accept-Language.
- A request refused with a 4xx status (except 408 and 429) is not repeated by the retry setting; the compatibility attempts already tried other shapes.

## [1.5.6] - 2026-10-23

The NeoDM extension from the Chrome Web Store now connects to NeoDM. Until now the app, the browser helper, the installer and the connection check trusted only the manual copy of the extension, so the store copy said "native host unavailable". Both copies are trusted now.

### Fixed
- The store extension (ID `ojbaibjfbdjodgmfbiajkigpanbdkiid`) can talk to NeoDM next to the manual one. The helper accepts either ID and still refuses any other. An older single-ID settings file keeps working.
- The connection check (Help > Browser connection) expects and repairs the entries for both IDs in Chrome, Edge and Brave.

### Changed
- Version notice: for the store extension NeoDM no longer offers the manual install guide. It says the store updates extensions by itself within a few hours, how to update at once, and offers Open the store page and Close. It appears only when the store copy is older than NeoDM, at most once a day for each pair of versions. A store copy that is newer than NeoDM raises no notice.
- The install guide, the Help menu, About and Options now start with Install from the Chrome Web Store. The manual install is the alternative. Edge and Brave users can use the store too.
- The installer text, the setup shortcut and the documents no longer say the store listing is waiting for approval.

### Added
- The helper tells the app which extension called it (store or manual copy).
- Documents explain that the extension files in the install folder are for the manual install only and that NeoDM updates never change the store copy.
- `tools/build-store-zip.cjs` builds the store package from the extension folder.
- Text for the new store buttons and the store notice in all ten languages.

## [1.5.5] - 2026-10-21

MediaFire and similar sites now give NeoDM the real file. The cause of the 32 KB download was found: the download server only answers with the file when the request carries a session cookie that the browser holds, and otherwise redirects to a "Repair your download" page.

### Fixed
- Captured downloads from sites that need the browser session (MediaFire is the example that was reported) ended as a 32 KB web page. The extension now hands NeoDM the cookies the browser sent with that exact download, and NeoDM sends them to the same site only.
- A download that the site answers with a redirect to one of its own web pages (a .php or .html page) while a file is expected now stops at once with a clear message and the advice to use "Download in browser instead".

### Added
- Extension popup: the switch "Pass the browser's session cookies for a download to NeoDM", on by default for new and existing users, with a short explanation. Turn it off and no cookies are forwarded. The older option "Include authentication cookies" keeps its own behaviour.
- Cookies of up to 8192 characters travel from the extension to the app. They stay in memory in the extension, are kept encrypted in the app only while the download runs, and the connection refuses values with control characters.

### Browser extension
- New text in all ten languages for the cookie switch and its explanation, and for the redirect message.
- Not covered: the popup list, the media ribbon, the video button and the right-click menu send addresses the browser did not request as a download, so they send no browser cookies.

## [1.5.4] - 2026-10-20

Downloads from sites that hand out one-time or browser-only links (MediaFire is the example that was reported) no longer end as a broken file.

### Fixed
- NeoDM no longer saves a web page as the file. When a site answers a captured download with a page (for example an "expired link" page with a normal status), or with far fewer bytes than the browser reported, the download now stops with the message "The site sent a web page instead of the file (about 32 KB instead of 103 MB). The link may have expired or may only work in the browser." Nothing is saved under the file name and the temporary data is removed. The same check applies when a download is added by hand and its file name or type says it is not a web page.
- The capture dialog showed a wrong size such as 32 KB for these links. It now shows the size the browser reported, at once, marked "size reported by the browser".
- One download could open both the NeoDM dialog and the browser's own save window. The extension now ignores a second start of the same download (a page that starts it twice) while the first one is being handled, and does not restart the browser download when you chose to hand it back.

### Added
- "Download in browser instead" in the capture dialog. The browser then downloads the file itself, once, and NeoDM keeps nothing.
- When a captured download fails because the site sent a web page, the download window and the right-click menu offer "Open the page in the browser", with the hint to try the download in the browser and to turn on "Include authentication cookies" in the extension if the site needs your sign-in.
- Sites left to the browser. When you choose "Download in browser instead", or a captured download comes back as a web page, the extension remembers the site and no longer captures its downloads (the log says "Left to the browser"). The extension popup lists these sites in a collapsed "Sites left to the browser" section with a Remove button each, and has "Capture this site again" for the current site. Sites are matched by their main domain, so download1336.mediafire.com and www.mediafire.com count as mediafire.com.
- The extension popup's recent downloads show the size the browser reported (for example "103 MB").
- The browser extension and the app talk about the size and the hand-back through new optional fields; older extensions and older app versions keep working.

### Browser extension
- New text in all ten languages for the list of sites, the new log reasons and the status text.

## [1.5.3] - 2026-10-20

Security hardening. Nothing changes in how downloads look or work, except the points marked as visible.

### Added
- Signed updates. Every release now carries `SHA256SUMS.txt.sig`, a signature of `SHA256SUMS.txt` made with a key that stays on the release machine. NeoDM has the matching public key built in. The updater downloads both files, checks the signature, and only then trusts the SHA-256 in the list. A release without the signature file, or with a signature that does not fit, is refused with a clear message and nothing is installed.
- The update installer is checked more strictly. NeoDM reads the version and the product code from inside the downloaded installer: the version must match the release and be newer than the running version, and the product code must be NeoDM's. The downloaded file is held open from the moment it is checked until the installer has taken it over, so another program cannot swap it in between. Update downloads may only start at the official NeoDM release address on GitHub and may only be redirected, over https, to GitHub's file hosts; the download is limited to the size the release declares (never above 200 MB).
- Options > Downloads > "Mark downloaded files as coming from the internet" (on by default). Finished downloads, and files that finish downloading in a torrent, get the Windows "downloaded from the internet" mark (the Zone.Identifier stream), so Windows can warn before you open a program or document from an unknown source. The page address and the file address are stored in the mark. Drives without this feature (FAT, exFAT) are skipped quietly. A settings file from an older version turns the option on once.
- Warning in the capture dialog: when the address the browser page chose points to your own computer or your local network (localhost, 127.x, 10.x, 172.16 to 172.31, 192.168.x, 169.254.x, fc00::/7, fe80::/10, and names that resolve there), the dialog says "This address is on your own computer or local network." The download is not blocked.
- Disk space check: a download that declares its size is refused up front, with the needed and free space in the message, when it does not fit on the drive that holds the working files or the destination. A download without a declared size stops when less than 100 MB is free.

### Changed
- The installer only accepts an install folder under Program Files (or Program Files (x86)). Setup runs a helper from the install folder with administrator rights, so a folder that a standard user can change would have been a way to run code with those rights. The folder page says so and does not continue, and a silent install into another folder fails with a message. Setup also sets the folder so that only administrators can change it, and the setup helper refuses links (symbolic links, junctions) on its target folders.
- Cookies that the browser sends with a download are no longer saved as plain text in the download list. They are stored protected for your Windows account, read back when NeoDM starts (an older list with plain text is converted at the next save), and removed when the download completes, fails or is removed.
- A download that is redirected from https to http is stopped with a message. The page address (Referer) is no longer passed to another site when a download is redirected there; the cookie already was not.
- File names: invisible and direction-changing characters (zero-width characters, left-to-right and right-to-left controls) are removed, and the names desktop.ini and autorun.inf are no longer used as they are (an underscore is put in front). Torrents are checked the same way (also CLOCK$ and the COM and LPT names with superscript digits), and a torrent is refused when its save folder contains a link (symbolic link or junction).
- A .torrent path given on the command line or by a second launch must be on a local drive; network (UNC) and device paths are refused. The Add torrent window shows where the file came from.
- The browser capture connection (named pipe) is created as the first instance with current-user-only access. If another program already owns the name, NeoDM does not accept captures and writes a line to the browser-connection log; when it is another NeoDM it shows that one. The client side refuses a server that belongs to another user. At most 8 capture dialogs wait at the same time; further requests are answered "busy" and the browser keeps the download.
- The download list (`queue.json`) is read only up to 64 MB and `settings.json` up to 1 MB; a larger file is left untouched and NeoDM says why.
- "Show in folder" after a download selects the file in Explorer again (the argument was quoted wrongly).
- BinaryFormatter is switched off in the app (it was on by default in the framework). NeoDM never used it.
- Settings schema 5 (the new option above).

### Browser extension
- A page can no longer change the extension's internal tables through an element key named `__proto__`, `constructor` or similar.
- The Referer sent with a request is the full page address only when the file is on the same site (origin) as the page; for another site it is the site address with a slash, and nothing when the page is https and the file is not. This covers the page list, the button on videos, the popup and the right-click entries.
- The buttons of the ribbon and of the video bar react only to real clicks, not to clicks made by a web page's own script.
- The extension pages have an explicit content security policy (`script-src 'self'; object-src 'self'`).
- The `tabs` permission stays: the popup and the right-click entries read the address and title of the current tab. See SECURITY.md.

## [1.5.2] - 2026-10-19

### Added
- A small NeoDM bar over each video. It sits in the top corner on the start side of the video (the left in left-to-right languages, the right in Arabic) and shows the NeoDM name, a Download button and the quality and size when known, for example "720p 12.3 MB". It appears while you point at the video, while the video plays, or while it has keyboard focus. The × button hides the bar for that video until the page is reloaded. When a site sends the sound as a separate file, a small arrow next to Download offers "Audio only". The bar follows the video while you scroll, never blocks clicks on the video or its controls, and is not shown on YouTube, while NeoDM is paused for the site, when the file type is switched off, or when the new "Show a button on videos" setting is off. This setting is stored apart from the page ribbon setting, so the ribbon list and the buttons can be switched on and off on their own. In fullscreen the bar moves into the fullscreen element; when the video itself is the fullscreen element there is no room for it and it stays hidden. Bars are only built for videos that are at least 200 by 120 pixels. When the page has a video player without a file of its own while the tab holds files that no video has claimed, the bar opens the list so you can choose.
- The extension now links each file to the video element that fetched it. The page reports a stable key and the playback events (load start, metadata, progress, playing, seek, time update) of every video, and the background worker gives a newly seen file to the video whose events are closest in time (from 2.5 seconds before to 1 second after the file was seen; a tie goes to the playing video). A linked file takes the title, length, size in pixels, poster and thumbnail of its video, also for videos that play through a blob address. Without a title on the element, the title is the text of the surrounding post, else the page title.
- Facebook file addresses carry an encoded encoding name (the efg parameter). The extension reads it, so audio-only and video-only files are marked correctly and the quality is shown. An unreadable value is ignored.
- Ten languages for the new texts (en, ar, de, es, fr, ja, pt-BR, ru, tr, zh-CN).

### Changed
- The list of a page now holds up to 200 files (it was 30). The page reports up to 200 videos (it was 50), and every video that scrolls into or out of view is described again. When it is full, the oldest files that no video owns go first. A file whose video is on the page, or was seen in the last 30 minutes, is not dropped.
- A file is hidden as a leftover only when no video owns it, and it is smaller than 10% of the biggest such file in the same folder of the same host. The old rule compared all files of a host, which hid smaller videos on sites that serve every video from one host.
- The list is no longer cleared when a page changes its address without loading (history.pushState), which feeds do while you scroll. It is cleared when the browser loads a new page. YouTube keeps the old behaviour, because its player swaps videos through pushState.
- Right-clicking a video that sits inside a link now looks for the video first. If a video is under the pointer, the video is downloaded (its own file, else the file that is playing, else a clearly largest complete file). A web page address is never sent as a media download.
- A link entry on a web page (an address on the same site or on a social site without a file extension, such as a post link) now shows "This link is a web page, not a file." instead of sending the address. Links with a file extension, or with a download word in the path, are sent as before.

### Fixed
- Every request the extension makes for a video (the on-video button, the right-click entries, the popup and the page list) now carries a real file name (the video's title and an extension), the type (video/mp4 and so on) and the page as referer. Before, the right-click on a video with a direct address sent an empty name, so an address without an extension (or with a token as its last part) ended as <host>-download.bin. A name without an extension takes the extension from the type in the app.
- Short video files (32 KB up to 512 KB, whole file, not a range address or a fragment name) were dropped by the 512 KB limit and never listed. They are listed now. Short clips that a page plays directly were always listed through the video element.
- The right-click "Download media" or "Download video" entry on a video asks the page for the video under the pointer and uses its title for the file name.
- A change of the page's origin in the same tab now starts a new list. A feed that only changes its path while you scroll keeps its list.
- The small arrow of the bar ("Audio only") was visible on bars that have no separate audio file; it is hidden now. A bar no longer stays open after a mouse click on its Download button.
- Titles of pages such as "2.8M views | Title | Facebook" give the file the name "Title" without the counters.
- Videos on infinite-scroll pages (Facebook) were missed, or vanished from the list when you scrolled back. Causes: files were compared by host and the smaller ones were hidden, the list was cleared when the address changed while scrolling, and the newest 30 files replaced older ones.
- The right-click entry on a Facebook video sent the post address, so NeoDM opened a capture dialog for a web page named facebook.com-download.bin. It now sends the video file.

### Verified
- The real FileNameResolver of the app was run for the request shapes above. The post page address gives facebook.com-download.bin (the old behaviour), a signed Facebook file address of 614 characters gives its own .mp4 name, and every request sent now by the button or the right-click gives "<title>.mp4".
- A real Chrome 155 run on a local page that imitates a feed (12 videos: signed direct addresses with range and tag parameters, one address without extension, one of more than 600 characters, three short clips, three blob players, a video under an overlay, a video in a link; posts removed and added again; pushState while scrolling) kept all 12 videos in the list after scrolling down and up, and each button sent its own video with the right file name. The logged-out public Facebook video page https://www.facebook.com/facebook/videos/10153231379946729/ was opened in the same way: the video was listed, the button showed, and both the button and the right-click sent the 614 character .mp4 address with the name "How to share with just friends.mp4".

### Not verified
- Nothing was tested on a live, logged-in Facebook feed (only the public logged-out video page above). The pairing of files and videos was tested with a local page that imitates a feed, with mocked browser APIs, and in Chrome 155 (real right-click mouse events, real extension). Facebook's own video player and its real request timing were not seen. When several videos start loading at the same moment, the pairing can pick the wrong video. Native menu clicks were not made; the menu handler was called directly.

## [1.5.1] - 2026-10-19

### Added
- The browser extension now tells you which video is which. Each row in the popup and in the page ribbon shows a title, a thumbnail, the size in pixels, the length, the file size and the host. The title comes from the video element, the closest heading or the page title, or from the file name when only the network saw the file. Videos that the page is playing right now carry a "Playing now" badge and are listed first, then videos that are visible on the page, then the other complete files by size.
- Hovering a row, or moving the keyboard focus to it, outlines the matching video on the page with a 3 px accent line and scrolls it into view when it is off screen. The outline goes away when you leave the row, close the popup, or after 3 seconds without a refresh. Rows also have a "Show on page" button.
- Click the thumbnail to play a short preview with sound, so you can check the video before you download it. Only one preview plays at a time. For files that the page did not describe, the popup and the ribbon load the first frame and the length from the file itself; if that fails the preview is simply hidden.
- A new right-click entry, "Download video with NeoDM", on the page and in frames. It is shown only while the current tab has a video or audio file in the list. The existing "Download media with NeoDM" entry on a video now also works for blob videos and for players that sit under an overlay: the page reports which video is under the pointer, and NeoDM picks the matching file, else the one that is playing, else a clearly largest complete file. When it cannot decide between several files it shows the ribbon and asks you to choose there. The menus are created again when the browser starts and when the extension's background worker starts.
- Ten languages for all new texts (en, ar, de, es, fr, ja, pt-BR, ru, tr, zh-CN).

### Changed
- The popup is 400 px wide (it was 420) so it fits narrow windows.
- The page content script now loads `sniff.js` before `content.js`.

### Fixed
- YouTube: the player sends video in a protected streaming format that a browser extension cannot save as one file, and the extension used to list many useless fragment rows from googlevideo.com. Those rows are hidden now, and the popup and the ribbon show a short note that explains the limit. A complete combined file from googlevideo.com is still shown if one ever appears.
- Two parts of the background worker could read a tab's list at the same time and end up with different copies, which could make a freshly detected file disappear from the list. The list is now read once per tab.

### Not verified
- Nothing was tested on a live YouTube page in this release; the YouTube behaviour follows what was observed in the player data and is covered by unit tests.

## [1.5.0] - 2026-10-19

### Added
- Languages. NeoDM now shows its whole interface in English, Arabic, Spanish, French, German, Brazilian Portuguese, Russian, Turkish, Simplified Chinese or Japanese. Options > General has a new Language row at the top: "System default (<your language>)" followed by every installed language by its own name, with the English name in grey (for example "العربية - Arabic"). Choosing a language changes every open window at once, without a restart. Cancel puts the previous language back, Save keeps it. A settings file from an older version loads with "System default". On the first start NeoDM follows the Windows display language (ar-* gives Arabic, pt-* gives Brazilian Portuguese, simplified Chinese gives zh-Hans, other languages by their primary tag) and falls back to English.
- Arabic reads right to left. The windows, menus, toolbar, sidebar, tabs, columns, scroll bars, progress bars, context menus, combo lists, tooltips and the tray menu mirror. URL, path, number and hex boxes stay left to right. Numbers use the digits 0-9 in every language. Sizes, speeds, paths and file names inside Arabic sentences keep their own direction. Arabic counts use all six plural forms (none, one, two, few, many, other). Fonts: Segoe UI first, then Tahoma and Arial for Arabic and Persian, Microsoft YaHei UI, Yu Gothic UI, Malgun Gothic and Nirmala UI for the matching languages.
- Translations are one JSON file per language in `src/NDM.App/Locales/` (`en.json`, `ar.json`, `es.json`, `fr.json`, `de.json`, `pt-BR.json`, `ru.json`, `tr.json`, `zh-Hans.json`, `ja.json`), embedded in the program. A language appears in Options as soon as its file exists. A key missing from a file shows the English text for that key and never a key name. The catalog also knows hi, it, ko, id, nl, pl and fa, so those languages are added by dropping in a file. `docs/TRANSLATING.md` explains the format, plurals, placeholders and the steps, and `docs/translation-glossary.md` fixes the Arabic terms.
- Languages that no native speaker has reviewed show a grey note under the Language row in that language: "This translation was made with AI and may contain mistakes. Help improve it on GitHub." with a link to `docs/TRANSLATING.md`. Every language except English is flagged this way. The Arabic file: it was written with AI help and has had one self-review pass against the English text, not a review by a native speaker.
- Browser extension: texts come from `_locales/en` and `_locales/ar` through `chrome.i18n`. The popup, the media ribbon, the context menu titles, the capture log reasons and the error texts follow the browser's UI language. The popup and ribbon switch to right to left for Arabic, Persian and Hebrew. The extension does not read the NeoDM language setting.
- `tools/check-locales.cjs` checks every locale file against English (missing and extra keys, empty values, placeholders, plural categories, lost `NeoDM`, whitespace). `build.ps1` runs it for the app and the extension files.
- A pseudo-language for layout checks: start NeoDM or a test with `NEODM_PSEUDO=1` and every text becomes accented, 30 percent longer and wrapped in brackets. `NEODM_LANG=en` forces a language for one run.
- New test suite `Localization` (191 checks plus popup, mirroring and Arabic layout) and `tests/extension-i18n-tests.cjs`. A scanner fails the build when a window or a dialog contains a hard-coded English text that is not on the allowlist with a reason.

### Changed
- Error messages from the download engine and from Windows are shown in the chosen language when they have a stable category: HTTP status codes, disk full, access denied, timeout, canceled, name resolution failure, certificate error and proxy sign-in failure. Any other message keeps its English detail in a second, grey line. This gap is listed in `docs/TRANSLATING.md`.
- The button rows of the capture dialog and the update window wrap onto a second line when a translation is longer than the window.
- The extension manifest takes its name, description and toolbar title from the extension messages. The extension ID and signing are unchanged.
- English release notes in About and in the update window stay left to right inside a right-to-left window.

### Fixed
- The bridge test "500 cycles, managed memory grows" measured one sample that was bimodal (about 47 KB or about 1.14 MB depending on JIT tiering). It now warms up with 150 cycles, collects, then runs three batches of 200 cycles, and requires the last batch to grow by less than 256 KB and the three together by less than 1 MB.

### Not translated yet
- The installer (MSI) texts and the shortcuts stay English in this release.
- Windows system dialogs (file pickers, administrator prompt) follow the Windows display language, not the NeoDM setting.

## [1.4.8] - 2026-10-19

### Added
- Finished downloads in the tray. The tray menu lists every open completion window as "Finished: <file name>" after the capture dialogs and progress windows, and a click brings that window to the front. Under the window list, "Recent downloads" shows the last five files finished in this session, newest first. A click opens the folder with the file selected, an item is disabled when the file is gone, and "Clear recent downloads" empties the list. The block is hidden when there is nothing to show.
- Tray notification when a download finishes: "Download complete" with the file name. A click opens the completion window. Each finished download gets one notification. When more than three finish within 10 seconds, one summary "N downloads finished" replaces the rest. Downloads that were already complete when NeoDM started never notify. Windows Focus Assist and its notification settings apply as usual.
- Options > Downloads has the checkbox "Show a tray notification when a download finishes", on by default. A settings file from an older version loads with it on.
- The tray tooltip adds the number of finished downloads you have not looked at ("NeoDM, 2 downloading, 1 finished"). When nothing is downloading and there are unseen finished downloads, the tray icon shows a small green check mark badge instead of the count. The count on the badge still means active downloads. Opening the main window or any completion window clears both.

### Fixed
- The window of a finished download did not reliably appear in front of the browser or other apps. Windows lets only the foreground app take the foreground, so a request from NeoDM while the browser was active only flashed the taskbar button. The separate complete dialog was also shown without activation, owned by the main window (which hid it when the main window went to the tray), and the progress window of a finished download was left behind other windows when it was already open. The completion window is now shown topmost, which draws it above other windows without foreground rights, together with the foreground steps NeoDM already used and a taskbar flash as the last fallback. Topmost ends after about 8 seconds or at the first mouse, key or activation event, and the window behaves normally afterwards. The complete dialog is an independent window with its own taskbar button.
- While a full-screen app, a full-screen game or presentation mode is in front, NeoDM does not pop up the completion window. The tray notification still appears and the window opens when you leave the full-screen app.

## [1.4.7] - 2026-10-18

### Added
- Browser connection check. The native host is started by the browser for each connection and exits when the browser closes it, so the app cannot keep it running. What can break is the registration, the app's own listener, or the host failing to start. NeoDM now checks all three: it sends a self check to its own pipe, reads the `com.ndm.bridge` registration of Chrome, Edge, Brave and Chromium (current user key first, then the machine key, as the browser does) and checks the manifest file, its name and type, the host path and the allowed extension ids, and it starts `NDM.NativeHost.exe` once with a ping and waits up to 3 seconds for the answer. The pipe accepts a new `selfcheck` request that opens no dialog and creates no job.
- Repairs. A per-user registration whose manifest or helper no longer exists is deleted (only the `com.ndm.bridge` key of that browser). A missing or invalid registration, a manifest without a known extension id, or one that points to another helper is replaced by a manifest in `%LOCALAPPDATA%\NDM\host` that is registered for the current user, so no administrator rights are needed. A listener that stops answering is restarted once. Each problem is repaired at most once per 10 minutes, and runs with `NDM_STATE_DIR` check but never repair.
- Help > Browser connection opens a window with the last result, one line per check with a grey detail line, and the buttons Check now, Repair (ignores the 10 minute limit), Copy report, Install guide and Close. It works in every theme and remembers its size.
- A problem that could not be repaired shows one tray notice per session and per problem ("Browser connection problem: ... Open Help > Browser connection."). A repair shows "Repaired the browser connection." once per session. No dialogs.
- Options > General has the checkbox "Check the browser connection automatically", on by default. A settings file from an older version loads with it on. When it is off, only Help > Browser connection checks.
- Resource budget. The first check runs 10 seconds after start, then every 5 minutes for the first 3 healthy results, every 15 minutes for the next 3, then every 60 minutes. A problem, a repair, a capture failure (at most once per 60 seconds) or Check now returns to 5 minutes. A run uses one timer and one below-normal background thread, is skipped during a full-screen app, a presentation, a locked session or battery saver, skips the host start when a browser already runs the helper or no supported browser is installed, starts at most one helper process at below-normal priority, and keeps only the last report and 20 log lines in memory. The log file `bridge-watchdog.log` in the state folder stays under 100 KB.
- The installer script deletes stale per-user `com.ndm.bridge` keys of Chrome, Edge, Brave and Chromium on install and upgrade. Keys that point to an existing manifest stay.

### Changed
- The tray icon is now always visible while NeoDM runs. It is created at start, stays in the notification area in every window state (normal, maximized, minimized, hidden to the tray, capture dialogs open) and is removed when the app exits or shuts down. A left click restores a waiting capture dialog first, otherwise shows the main window or brings it to the front; it never hides it. Options > Downloads has a hint under the tray checkbox for the case where Windows keeps the icon in the hidden-icons area (drag it to the taskbar corner or turn it on under Windows Settings > Personalization > Taskbar > Other system tray icons). NeoDM does not change Windows settings for this.
- Options is its own top-level menu item between View and Help (access key O) and opens the Options window directly. It is no longer in the Downloads menu. The menu order is Tasks, File, Downloads, View, Options, Help. The top-level item shows hover, pressed and keyboard states from the theme.
- The listener loop in the app no longer ends on an unexpected error while accepting a connection. It waits 100 ms and tries again, and asks for a connection check.

### Fixed
- A stale per-user browser registration hid the correct machine registration and gave "host unreachable" in the extension popup. It is now found, removed and reported.

## [1.4.6] - 2026-10-18

### Fixed
- Selected text in a text box was invisible: the selection showed as a solid accent bar with no text. WPF paints the selection of a TextBox and PasswordBox in a layer above the text, so an opaque selection colour covered the glyphs, and the selection text colour was ignored. NeoDM now draws the selection behind the text (the setting is written to the runtime configuration and also set when the app starts), so the selection text colour applies.
- Every theme has a selection pair, `SelectionBackgroundBrush` and `SelectionForegroundBrush`, used by TextBox, PasswordBox, RichTextBox and the text part of an editable combo box. The pair is at least 4.5:1 in all themes. A custom accent gets near-black or white text, whichever reads better on it.
- The proxy password box and the editable combo box had no theme style and used the Windows selection colours. They now use the same pair as the other boxes. A rich text box keeps a translucent overlay (30%), because that control cannot draw the selection behind its text.

### Added
- The tray icon shows how many downloads are active. A badge in the upper right corner of the icon holds the number (9+ above nine) in the accent colour, with a thin ring in the text colour so it shows on light and dark taskbars. The icon is slightly tinted while downloads are active. Downloading, Connecting and Checking items count. Seeding, paused, queued, scheduled, failed and completed items do not.
- The tray tooltip shows the activity: `NeoDM` when idle, `NeoDM, 2 downloading, 5.4 MB/s`, or `NeoDM, 2 downloading, 1 seeding, 5.4 MB/s`. The icon is redrawn only when the count, the icon size, the theme or the accent changes. The tooltip changes at most once per second. The icon size follows the system DPI (16, 20, 24 or 32 pixels), and each replaced icon handle is destroyed.
- Options > Downloads has the checkbox "Show the number of active downloads on the tray icon", on by default. Turning it off restores the plain icon at the next refresh. A settings file written by an older version loads with it on.

## [1.4.5] - 2026-10-18

### Fixed
- Downloads on file hosts such as filekeeper.net were never captured. The page submits a hidden form with POST, the server answers 302 with the address of the file, and the browser then fetches that address with GET. The extension treated the whole chain as POST because it kept the method of the first request, so the browser downloaded the file itself and NeoDM showed nothing. The extension now records the method and redirect code of every hop. A 301, 302 or 303 after a POST makes the next hop a GET, so the file is captured. A 307 or 308 keeps the POST and the form body, a form that answers with the file directly cannot be repeated, and both are still left to the browser.
- NeoDM now receives the final address after redirects, and the page that started the download is sent as the referer.
- The capture dialog no longer requests the address to read the file name when the download came from a form POST redirect or the address is a long token address (over 200 characters with a token-like path part). Such addresses can be single use, so the name given by the browser is used.
- The native host and the app accept download addresses up to 8192 characters and reject longer ones. The host limit was 16384 and the app had none.

### Added
- The extension popup has a Recent downloads section with the last 10 capture decisions (time, site, taken or left to the browser, and the reason) and a Clear button. The extension keeps the last 20 in the session storage of the browser, without addresses.
- The extension icon shows an exclamation mark for 2 seconds when a download was left to the browser because capture is off, the site is paused or the file type is turned off.

## [1.4.4] - 2026-10-17

### Fixed
- A selected or hovered row in the connection table of the download window, and in every other list, no longer turns white-grey with unreadable text in dark themes. The cause was that list rows had no template of their own, so Windows drew its default selection gradient. Rows now have themed states for normal, hover, selected, selected while the window is inactive (what you see after clicking away), disabled and keyboard focus.
- Controls that still read Windows colours (column headers, text selection in boxes, tree rows, combo box items, data grids) now follow the theme, because every theme overrides the Windows highlight, inactive highlight, control and control text colours.
- The connection table in the download window kept a fixed height of 190 units and ended in an empty header cell. The table now takes all spare height, the Info column fills the remaining width, and the segment bar and progress bar span the whole window and repaint on resize.
- Windows did not use extra space when they were enlarged or maximised. The download window, Download complete, Remove, Text prompt and the extension notice window can now be resized (Properties already could), and Properties keeps its buttons below the scrolling fields, and their content, buttons and scrolling areas follow. The torrent file list and the main download list give their spare width to one column.
- Hiding the details in the download window now makes the window shorter by the height of the table, showing them again restores that height, and your own manual resize is not undone.
- The tray list no longer shows a dash in parentheses for a download whose size is not known yet.
- Long file names and addresses in the Download complete, Properties, Torrent and main window detail lines are cut with an ellipsis and show the full text in a tooltip.

### Added
- NeoDM remembers the size and position of the download window, Options, Add download, the capture dialog, Properties, the torrent windows, the extension guide and the update window. The values are stored in `window-placement.json` in the state folder. A saved window that would be off the screen, larger than the work area or smaller than its minimum is corrected when it opens, and unreadable entries are dropped. A window closed while maximised reopens maximised with its normal size kept.
- Theme keys `ItemHoverBrush`, `ItemSelectedBrush`, `ItemSelectedInactiveBrush` and `ItemSelectedForegroundBrush` in all eight theme files. With a custom accent the selection colour follows the accent.
- Styles for `ListViewItem`, `TreeViewItem`, `TreeView`, `DataGrid`, `DataGridRow`, `DataGridCell` and `DataGridColumnHeader`. Text selection in boxes uses the accent with its readable foreground.

### Changed
- The download window opens at 640 by 700 and no longer sizes itself to its content when the details are shown.
- While a list has no keyboard focus, its selected row uses `ItemSelectedInactiveBrush`, a neutral shade, instead of the accent shade.
- Tests: the theme suite renders a selected row in every theme, with and without a custom accent, in an inactive and a focused window, and checks the row colour, the absence of near-white (dark) or near-black (light) pixels and the text contrast. It also checks the new keys and the Windows colour overrides in every theme, and extends the contrast matrix to selected, hover and inactive rows. A new layout suite resizes 17 windows (and checks the countdown window at its fixed size) to a small, default and 1.6 times size at 100, 125 and 150 percent work areas and checks that the main area grows, nothing is clipped and the corner button keeps its position. It also covers the download window (table fill, header cell, hide and show details), the fill column rule and the placement store. `NEODM_SHOTS=<dir>` also saves the download window with a selected row for Midnight and Dark at the default and an enlarged size.

## [1.4.3] - 2026-10-17

### Added
- Help > Browser extension install guide opens a window with numbered steps for loading the extension in Chrome, Edge or Brave (the extension is not in a browser store yet). A browser selector swaps the extensions page address (`chrome://extensions`, `edge://extensions`, `brave://extensions`) and offers Copy and Open this page, which starts the browser found through its App Paths entry or default install folder, or says that the browser is missing. The steps start with removing an old NeoDM Integration, then Developer mode, Load unpacked, the extension folder, a check of the version and the Test connection button, and what to do after an update. Step 3 shows the real extension folder (the installed `extension\unpacked` folder, else the development copy, else a reinstall message) with Copy path and Open folder. Four small screenshots are included. The same guide is on GitHub in `docs/EXTENSION-INSTALL.md` (with its screenshots), linked from the README, and Help > About has an install guide button. The README, the guide and the window say that the Chrome Web Store listing is waiting for approval and that the manual install is for the time until then.
- Extension version check. The extension sends its manifest version as the optional field `extVersion` with every capture, ribbon, popup and context menu download. The native host accepts only 2 to 4 numeric parts of 1 to 4 digits (at most 24 characters), forwards it to the app, and rejects anything else. NeoDM compares it with its own version. When the extension sends no version, or an older or newer one, the capture dialog shows a banner such as "Your browser extension is version 1.3.3, NeoDM is 1.4.3. Update the extension so captured downloads and the media list keep working." with Show install guide and Dismiss buttons, and a standalone notice window is used when no capture dialog is on screen. The banner never delays or blocks the download. It appears once per app session for each pair of versions, and "Don't remind me about this version" is saved in `settings.json` (`MutedExtensionVersions`, no schema change).
- The host's reply to the popup's Test connection includes `appVersion`, read from the file version of `NeoDM.exe`, and the popup shows "NeoDM app 1.4.3, extension 1.4.2. Open Help > Browser extension install guide in NeoDM." when the two differ. Older hosts and older extensions keep working because both fields are optional.
- Tests: a version compare table, the banner and notice window, once-per-session and saved dismissal, guide window checks in every theme (images, folder cases, browser selector, copy, Help menu), the host self-test for `extVersion`, and extension tests for `extVersion` on every request path and the popup line. `NEODM_SHOTS=<dir>` also saves the guide window for Midnight and Light.

## [1.4.2] - 2026-10-17

### Fixed
- The media ribbon listed one video several times while it buffered, once for each downloaded piece. Pieces of the same file are now one entry: requests that differ only in range, segment-number or cache-busting parameters (for example `range`, `bytestart`, `byteend`, `sq`, `rn`, `rbuf`, `_`) or in a `/range/0-1048575/` path part are grouped, and the entry shows the full size from `Content-Range`. A partial response whose total size is unknown is not listed. Numbered fragments of segmented streams (`seg-12.mp4`, `frag_00042.m4v`, `init.mp4`) are hidden, and the extension popup, which now lists the media of the current tab, explains why with one row: "Segmented stream, cannot be saved as one file". A video the page plays directly is listed first. Downloading an entry sends the URL without range parameters and retries once with the original URL if NeoDM cannot start it.

## [1.4.1] - 2026-10-16

### Changed
- Wording improvements across the app, extension and documentation.

## [1.4.0] - 2026-10-16

### Added
- Themes in Options > Appearance: a gallery of selectable cards, each with a small live swatch of the theme (window chrome, sidebar, list rows, progress, accent button). Picking a card applies it instantly to every open window (no restart); Save keeps it, and Cancel or closing the window restores the saved theme. Nine themes: Light and Dark (unchanged), System (follows the Windows light/dark app setting, re-checked when Windows reports a settings change), and new Midnight (flat near-black charcoal, 8 px cards, hairline borders, soft violet accent with a gradient primary button and progress bars, roomier rounded toolbar buttons), Graphite (neutral grey, teal), Ocean (deep blue, cyan), Forest (dark green, mint), Rose (dark plum, pink) and Paper (warm sepia light, brown). All colours and the rounded-card styling are original.
- Accent colour: nine presets plus a custom `#RRGGBB` box (live preview, validation, the `#` is optional) and "Reset accent". The override recolours buttons, progress bars, selection and focus rings in any theme; the accent is nudged until it is readable (4.5:1) and the text on it is picked automatically.
- Themes are resource dictionaries with the same keys (a test diffs the key sets of every theme); shape and density are theme-level keys (`ControlRadius`, `CardRadius`, `ControlPadding`, `CommandPadding`, `CommandMinHeight`) and the primary fill is `AccentFillBrush`, so a theme can change radius and density without touching templates.
- Themed check boxes and radio buttons (the box is no longer a bright system square in dark themes) and a themed `ListView` background.
- Settings: `Theme` accepts any known theme id (unknown values load as Light; the old `Light`/`Dark` values keep working, no schema change) and new optional `AccentOverride` (`#RRGGBB`). Windows 11 title bars follow dark-type themes, and the branded themes also colour the caption, border and title text.
- Tests: new theme suite (registry, key parity, contrast matrix for every theme and ten extreme accents, System resolution with an injected OS provider, apply/revert, persistence and legacy migration, Options Appearance UI, per-theme pixel checks, per-theme render of the main window, Options, progress window and small dialogs). The existing contrast, menu, tab, combo and tooltip checks now run for every theme. `NEODM_SHOTS=<dir>` saves a populated main-window screenshot per theme (`docs/images/themes`).

### Changed
- Options has an Appearance tab after General (General keeps a shortcut button); the old Light/Dark radio buttons are gone.

## [1.3.3] - 2026-10-16

### Fixed
- The capture dialog ignored its "Save to" folder. Root cause: the dialog exposed `SavePath` but the job was added with the bare request, so the engine's own category resolver chose the folder. `DownloadRequest` has a new optional `TargetDirectory`; the dialog sets it whenever you typed or browsed a folder or picked a category, and the engine saves into exactly that folder for Start now, Add to queue and Schedule: created if missing, proven writable up front (a folder that cannot be written keeps the dialog open with the reason), collision-safe unique name, never overwrites, kept across name refinement and restarts (persisted with the job). If you leave the path untouched the behaviour is unchanged (category folder of the final extension; the pre-fill follows the detected name and now honours the category-folder setting). The progress window shows the real final path.
- A capture dialog left open for more than 5 minutes made the extension restart the download in the browser, so a later Start in NeoDM duplicated it. The native host now sends keep-alive frames (`{"pending":true}` every 15 s) to extensions that ask for them (`keepAlive:true` in the request), the extension waits without limit while they arrive (60 s idle limit, re-armed by every frame) and restarts the download only when NeoDM fails or goes silent. The app no longer times out waiting for the user (the pipe also had a 30 s ceiling) and serves several captures at once. If the browser side hangs up while the dialog is open, the dialog is locked with an explanation and cannot add a duplicate. Old extension + new host/app and new extension + old host keep working (one reply frame, legacy 330 s limit).

## [1.3.2] - 2026-10-16

### Fixed
- Captured downloads sometimes saved with a random name and no extension, so the file did not open until renamed. Root cause: the extension sent an empty file name, the app never read the server's `Content-Disposition`, took the name from the ORIGINAL address (not the one after redirects), ignored the `Content-Type`, and filled the dialog from the last path segment only. The name is now decided in this order: (1) the name the browser itself decided (`downloads` item file name and content type, forwarded as new optional `fileName` / `mime` fields; the wire contract stays backward compatible and the native host validates both strictly, 255 / 100 characters, no path or control characters); (2) `Content-Disposition` (`filename*` UTF-8 percent-encoding beats `filename`; quoted or not; path parts removed); (3) the final address after redirects (percent-decoded last segment, query and fragment ignored) or a name in the query (`filename=`, `file=`, `name=`, `fn=`, `response-content-disposition=`); (4) a missing or script-like extension (`.php`, `.aspx`, `.cgi`, `.html` ...) is repaired from the `Content-Type` (built-in table: archives, programs, documents, video, audio, images, text, torrent ...; `octet-stream` adds nothing; a valid extension is never replaced) and, as a last resort, from the first bytes (zip, rar, 7z, pdf, exe, mkv/webm, mp4, mp3, png, jpeg, gif, gzip); (5) a GUID-like, empty or dots-only name becomes `<host>-download.<ext>`. The download folder (category) follows the FINAL extension.
- The same resolver runs when a transfer starts, so links added without the capture dialog (Add URL, bulk import, context menu, media ribbon) get correct names too. A name you typed, or the browser's own name, is kept; collisions still get `name (1).ext`.
- The capture dialog no longer brings up the whole app. It is an independent top-level window (no owner, its own taskbar button with the NeoDM icon and the file name as title) that opens above the browser and never shows, restores or activates the main window, even if that is minimised, hidden to the tray or closed to the tray. The progress window opened by "Start Download" is independent in the same way. Several captures at once are several separate dialogs (no modal on modal).

### Added
- Pre-download check: when the capture dialog opens, NeoDM looks at the link in the background (HEAD, then a ranged GET of the first bytes if HEAD is refused or does not settle the extension; redirects followed, proxy, referer and cookies honoured, 8 s limit) and fills the "File name" box with the real name unless you already edited it. The dialog shows the detected size and type, and moves the category / folder along with the final extension unless you changed them.
- Tray menu section: every waiting capture dialog and every open progress window is listed in the tray icon's right-click menu (`\u2022 Download options: <file>`, `\u2022 Downloading: <file> (42%)`); clicking one restores and activates that window. Left-click or double-click on the tray icon restores a waiting capture dialog first, else the main window. The tray icon stays visible while such a window is open. The section is hidden when nothing is open.
- The extension remembers the browser's own file name from `downloads.onDeterminingFilename` (no `suggest()` call, so the browser is never held up).

### Changed
- `DownloadRequest` has an optional `AutoName` flag (a name the engine may still refine); explicit names are never touched. Redirect hops keep the request method.

## [1.3.1] - 2026-10-16

### Fixed
- Dark mode: the tabs of the per-download progress window (Download status / Speed Limiter / Options on completion) and of the Options window (General / Save To / Downloads / Proxy / Torrents) were bright white or grey with unreadable text, and the selected tab was pure white. Tab headers are now themed in both themes: unselected = sidebar colour with muted text, hover = subtle highlight with full-contrast text, selected = surface colour with full-contrast text and an accent underline, themed keyboard focus ring, readable disabled state, themed content border. Tests render the headers in both themes (no near-white background) and check text contrast of at least 4.5:1 for selected, unselected and hover (3:1 for disabled).

### Added
- "Show this window when the download finishes": per-download checkbox in the progress window's "Options on completion" tab, and a global setting Options > Downloads > "Open the download window when a download finishes" (`ShowProgressOnCompletion`, on by default; settings schema 4 switches it on once for existing settings). When a download completes and its window was closed, hidden or minimised, the same single window for that download opens again (or is restored), comes to the front and shows the Complete state with Open / Open folder / Close. An already open window just shows Complete without taking focus. A download's own choice overrides the global one both ways; it is stored with the other per-download completion options (kept across restarts with "Remember this choice"). Downloads that were already complete when NeoDM started never open a window.
- Exactly one completion window: when this window is shown for a job it replaces the separate "download complete" dialog for that job. If the option is off for the job, the existing "Show download complete dialog" behaviour is unchanged; its greying rules for the other completion options (Exit NeoDM, Turn off computer) are unchanged too.
- "Change save location...": next to the read-only "Save To:" path of the "Options on completion" tab. It opens a folder picker (a themed text prompt if the system dialog is unavailable) and applies the folder to this download only, through the new `DownloadManager.MoveTo(id, folder)`. A finished download's file is moved (only that file). An unfinished download keeps its partial data in NeoDM's state folder (addressed by part id), so nothing partial has to move: the job's target folder is switched, a running transfer keeps running and finishes in the new folder, and the folder is created and write-tested first. A name already used in the new folder gets a unique name ("name (1).ext"); nothing is ever overwritten. A missing drive, a folder without write permission or an invalid path gives a clear message and leaves the job and files unchanged; choosing the current folder does nothing. The Save To text, the list and Properties follow. Torrent rows have the button disabled with a tooltip pointing to Options > Torrents.

### Changed
- Settings schema is now 4 (adds `ShowProgressOnCompletion`).

## [1.3.0] - 2026-10-15

### Fixed
- Browser capture now starts the download only in NeoDM. Before, the browser download was paused and cancelled only after NeoDM had acknowledged it, so it could keep going (or leave a file) while the options dialog was open. Now the extension cancels and erases the browser download (partial file, finished file and history entry) the moment it is created, and only then asks NeoDM. Chosen approach: `downloads.onCreated` plus `cancel` / `removeFile` / `erase`; no extra permission and no `onDeterminingFilename` or blocking `webRequest`, which would not make the cancel any earlier.
- Pressing Cancel in NeoDM's capture dialog now discards the download on purpose (the app reply carries `cancelled`). If NeoDM is unreachable or fails, the extension restarts the browser download from the same URL so nothing is lost.
- The capture dialog and the progress window of a captured download now open in front of the browser and every other window: foreground rights are passed from the native host to the app, then the window attaches to the foreground input queue, goes topmost briefly and, if Windows still refuses, the taskbar button flashes. The dialog is no longer owned by a minimised main window.
- Dark mode: menus and right-click menus no longer show white border or inner lines; menu items, separators, check marks, highlight and disabled text are fully themed in both themes.
- Dark mode: the sidebar and every other list, text box, combo box popup and grid use a thin themed scroll bar (rounded thumb, transparent track, hover and pressed states) instead of the Windows one.
- Dark mode: drop-down lists, combo boxes, tooltips and column headers are no longer bright white with unreadable text; hover, selected and disabled states have at least 4.5:1 text contrast (3:1 for disabled text), checked by tests for both themes.
- Scroll bars no longer touch or cover text boxes at the right edge of Options (all five tabs), Add download, the capture dialog, speed/schedule, Properties, progress and completion windows; content keeps a gutter wider than the scroll bar. Windows are limited to the usable screen area so nothing is clipped at 100%, 125% or 150% display scaling, and tall windows scroll instead of running off the screen.
- Options no longer has "Remember this choice for future sessions": what you pick under "When all downloads finish" in Options is saved permanently. The remember choice stays where a choice is temporary: the "Options on completion" tab of a download (unremembered per-download choices are no longer written to disk).

### Changed
- Completion sound is on by default. Existing settings are switched on once (settings schema 3); after that your choice in Options is kept. Each download can override it in its "Options on completion" tab (new "Play sound when done"), and a download muted there stays silent.
- Extension: capture of browser downloads is on by default for new installs and, once, for existing users who never chose (an explicit off is kept). The extension version follows the app (1.3.0).

### Added
- Extension: file-type preferences in the popup (Video, Audio, Images, GIF, Archives, Programs/installers, Documents, Other). They apply to the media ribbon and to download capture. Default: Video, Audio, Archives, Programs, Documents, Other on; Images and GIF off. Images and GIFs are only detected while ticked.
- Extension: session pause for "this site" or "all sites" (kept in `storage.session`, so it resets when the browser closes). While paused neither capture nor the ribbon trigger; the popup shows the state and has a one-click re-enable.
- Self-updater: NeoDM checks GitHub (`api.github.com/repos/unlimitedera/NeoDM/releases/latest`) 20 seconds after start and then every 24 hours, at most once per 12 hours across restarts, silently when offline or rate limited. A themed update window shows the release notes, "View full changelog" and "Release page" links and the buttons Update now, Remind me later and Skip this version. Update now downloads `NeoDM-Setup-*.msi`, verifies it against the release's `SHA256SUMS.txt` (refusing a mismatch, a missing entry or a file that is not an MSI) and runs `msiexec /i <msi> /passive` elevated; the installer closes and restarts NeoDM. Proxy settings from Options are used. See `docs/UPDATES.md`.
- Help > Check for updates, an About window with the GitHub repository link, the version and a "Check for updates" button, and Options > General > "Check for updates automatically" (on by default) with a way to forget a skipped version.
- `build-installer.ps1` also writes a versioned `NeoDM-Setup-<version>.msi` and `SHA256SUMS.txt` next to the MSI, ready to publish as a release the updater can use.

## [1.2.1] - 2026-10-15

### Fixed
- Installer: setup failed with error 2762 while installing. The running-app check scheduled a script action before the install transaction started.

### Changed
- Installer: a running NeoDM (and its browser host) is now closed automatically, with no prompt and no manual step, both on install and on in-place upgrade. Unfinished downloads are interrupted and can be resumed.

## [1.2.0] - 2026-10-15

### Added
- Sidebar has a separate TORRENTS section (All torrents, Downloading, Seeding, Completed); the View menu mirrors it.
- Installer: NeoDM starts automatically after install and after upgrade, as the normal user (never elevated). `NO_LAUNCH=1` turns it off.
- Installer: NeoDM icon in Apps & Features, shortcuts and the setup wizard (banner and welcome/finish artwork generated from the icon).
- Settings schema marker (`SettingsSchema`) so one-time default changes can be migrated.

### Changed
- Category folders are on by default for new installs; existing settings that still carry the old default (off) are switched on once, after which your choice in Options is kept.
- The DOWNLOADS section of the sidebar shows only non-torrent items; torrents appear only under TORRENTS.
- Installing a newer MSI upgrades in place (same upgrade code); installing an older one is refused with a clear message. User data in `%LOCALAPPDATA%\NDM` is never touched; the startup entry, native host manifest/config and extension files are refreshed.

### Removed
- The "Connecting" sidebar filter (connecting items stay in All and Downloading).
- The flat "Seeding" and "Torrents" sidebar entries (replaced by the TORRENTS section).

### Fixed
- Add torrent dialog: clicking a file checkbox did not uncheck it (the three-state check box cycled back to checked), so files could only be deselected with Select none. File and folder boxes now toggle both ways; folders toggle their children and the summary and Start button follow.

## [1.1.0] - 2026-10-15

### Added
- Torrents are part of the normal product: magnet links and `.torrent` files, file selection, seeding, Torrents options tab. The installer registers NeoDM for `magnet:` links and `.torrent` files.
- Proxy support (HTTP, HTTPS, SOCKS5, optional credentials stored encrypted, test button).
- Remove dialog with an optional "also delete the file(s) from disk" choice.
- Right-click menu on downloads.
- Category folders: files can be saved to Programs, Compressed, Music, Video and Documents subfolders.
- Tabbed progress window with per-download completion actions.
- Completion actions for when downloads finish (shut down, restart, sleep, hibernate, sign out, run a program and more).
- Installer with a browser extension page (unpacked copy always installed, optional browser policy).
- About window showing the version, the creator and this changelog.
- Single product version and this changelog (`docs/VERSIONING.md`).

### Changed
- Options: the Connection tab was removed. Maximum simultaneous downloads, connections (segments) per download, retries, timeouts and dynamic segmentation now live in the Downloads tab, group "Connections". Existing settings files keep working.

## [1.0.0] - 2026-09-20

### Added
- Download queue with pause, resume, retry and scheduling.
- Segmented download engine with dynamic segmentation and resume.
- Modern interface with light and dark themes.
- Chrome, Edge and Brave extension with a media ribbon for detected audio and video.
- System tray integration and start with Windows.
