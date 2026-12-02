# Hallow Photos

Private photo and video backup from your Android phone to your own PC - and on to your NAS if you like - instead of Google Photos or OneDrive camera upload. No cloud, no accounts: everything stays on your PC.

- **Backup from your phone** with [Hallow Photos for Android](https://github.com/Dom428/hallow-photos-android): pick folders (Camera, Screenshots, WhatsApp...), and new photos and videos go to this PC by themselves (on Wi-Fi only, or also on mobile data; only while charging if you like) - resumable, every file checked with SHA-256
- **Organised for you:** `Pictures\Hallow Photos\<year>\<MM Month>\` by the date each photo was taken (the phone's date, else the photo's EXIF, else the file's own date). The same photo is never kept twice (SHA-256), and nothing is ever written over - a different file with the same name becomes `name (2).jpg`. Live photos keep their photo and video side by side; motion photos stay whole
- **Albums** are simply the folders you make in the library (next to the year folders); photos you put in the library yourself show up too
- **Timeline** with fast thumbnails (Windows' own - HEIC with Windows' HEIF extension, videos with Windows' codecs), **albums**, **search by date** ("July 2024", "2023-12-24"), and a **viewer** for photos and videos with the date, size and - when the camera saved it - the place as coordinates (no map service is ever asked); **turn** photos and **delete** them to the Recycle Bin (with Undo) right in the viewer
- **Per phone:** last backup, how many, how much space; "Backing up 12 of 340" in the tray and the status line while a phone sends
- **Copy to NAS:** a second copy in a folder or share you pick (`\\nas\photos`) - copies only, each one checked; nothing on the NAS is replaced or deleted; when the NAS is off it tries again (after 1, 2, 5, 10, then every 30 minutes). Only if you turn on **Mirror removals** (with a warning) are the NAS copies of things you removed moved into `Hallow Photos removed` on the NAS - never deleted, and only copies Hallow Photos made
- **Storage:** library size, free space, the thumbnail cache (Clear thumbnails)
- Tray app, light and dark (follows the Hallow family setting), the Hallow accent, updates from GitHub that ask first, crash reports kept on this PC

## How it works (and why Hallow Remote receives)

Your phone already talks to this PC through [Hallow Remote](https://github.com/Dom428/hallow-remote): a paired, private link over Tailscale or your home network (HTTPS when you turn it on), with the link's secret code, a CSRF token, the same-origin rule and rate limits. Hallow Photos for Android pairs by scanning the **same** Remote QR code, and Remote 1.24+ receives the uploads - so there is no second server, port or pairing to secure. Remote checks each upload (code, token, size cap, free space, safe name, SHA-256 of the whole file) and puts only verified files into the library's staging folder (`.hallow-incoming`); Hallow Photos organises them, keeps the index (`%APPDATA%\HallowPhotos\library.json`) and thumbnails, and Remote serves that library back to the phone by id - never by path. Hallow Photos tells Remote where to put files and whether to take them (`receive.json`); while Hallow Photos is closed, uploads wait in the staging folder until it runs again.

## Free up space (on the phone)

The phone only offers to remove files whose exact SHA-256 and size this PC confirmed - and the PC hashes them again from its disk right before. Android itself then asks you, and on Android 11+ they go to Android's trash for 30 days.

## For other Hallow apps

`status.json` (in `%APPDATA%\HallowPhotos`) and the family pipe (`HallowPhotos.exe --cmd ping|status|show|scan|nas-copy`) only ever carry counts and states - never file names, folders, places or the NAS path.

## What's new

- **1.1.1** - **Hallow Photos' own dialogs.** Turning on Mirror removals, installing an update, the "closed unexpectedly" note and the update-check answers now open in Hallow Photos' own dialog - a card on a dimmed layer inside the window, in its light or dark look (a small window of its own when it's in the tray) - instead of a plain Windows message box. The buttons say what they do (*Turn on* / *Keep it off*, *Install update* / *Not now*, *Open folder* / *Close*), the risky one is red, the safe choice is focused so Enter never does the risky thing, and Esc steps back. Same questions at the same moments, same answers. The tests check that no message box is left in the source or the exe, the answers, Esc / Enter, and the Mirror removals switch both ways; `--snap` draws the dialogs (`dialog-*.png`).
- **1.1** - **Rotate and delete in the viewer.** Turn a photo left or right (Ctrl+L / Ctrl+R): the turn is kept in the library's index and the thumbnails (on the phone too) are made again turned - the file itself is never re-encoded or changed, so it's lossless and its SHA-256 still matches the phone's copy (Free up space and duplicates keep working). **Delete** (the Delete key) asks first; the photo - and a Live photo's video with it - leaves the library at once and goes to the **Recycle Bin** a few seconds later from where it was (so the Recycle Bin's Restore puts it back in its month), with **Undo** (Ctrl+Z) until then. If Hallow Photos closes first, it sends them on at the next start. On a drive without a Recycle Bin (a network share, a USB drive) Delete isn't offered - nothing is ever deleted for good.
- **1.0** - First release: backup from Hallow Photos for Android through Hallow Remote 1.24, the organised library with duplicates kept once and nothing written over, timeline / albums / date search / viewer, per-phone status, Copy to NAS with retries and optional mirrored removals, storage, tray, light and dark.

Built with the C# compiler that ships with Windows (.NET Framework 4.8): run `build.ps1` (`-Tests` also builds `tests\PhotosTests.exe`). Developer pictures: `HallowPhotos.exe --snap <folder>` draws every page from a made-up library in a temp folder.

## Credits

Icons: [Font Awesome Free](https://fontawesome.com) 7.3.1 by Fonticons, Inc., licensed [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) (see FontAwesome-LICENSE.txt).
