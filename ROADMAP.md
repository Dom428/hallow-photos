# Hallow Photos roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | The organiser (`.hallow-incoming` from Hallow Remote 1.24 -> `<year>\<MM Month>` by the phone's date / EXIF DateTimeOriginal / file time; duplicates by SHA-256; never writes over a file; safe names; Live photo pairs side by side), the index `library.json` (id = first 16 hex of the SHA-256, path inside the library, size, date, pixels, GPS, album = the first folder that isn't a year, device) read by Remote, the scan of files you add (size + time, then SHA-256), EXIF / GPS through WIC, shell thumbnails (IShellItemImageFactory) with a WPF fallback, a virtualised timeline / albums / date search, the viewer (MediaElement for video), per-phone stats, Copy to NAS (temp name + SHA-256 check + rename, clashes left alone, `nas.json` of what it copied, offline retries 1 / 2 / 5 / 10 / 30 min, mirror removals off by default and moved to `Hallow Photos removed`), `receive.json`, `progress.json` -> "Backing up 12 of 340", tray, status.json (counts only), family pipe, theme.json light / dark + accent, crash reports, GitHub updates, `--snap` with a made-up library, `--organise` (test folder only) for the cross test |
| **1.1** | The viewer turns photos (`rot` 90 / 180 / 270 in `library.json`, on top of the EXIF orientation; the thumbnail is made again turned - the file is never rewritten, so its SHA-256 stays the phone's) and deletes them: a confirm, then out of the library and the index into `<library>\.hallow-removed\<token>\` (hidden; `removed.json` written first) for Undo (10 s, Ctrl+Z), then moved back and sent to the Recycle Bin from where it was (`SHFileOperation` with `FOF_ALLOWUNDO` + `FOF_WANTNUKEWARNING`); files still held are sent at the next start; local fixed drives only; a file the Recycle Bin refuses stays in the library. Live-photo pairs go and come back together. Tests use a stand-in Recycle Bin in the test folder (Windows' own refuses in test mode) |
| **1.1.1** | Hallow Photos' own dialog (`HallowDialog.cs`) in place of every Windows message box (Mirror removals, update, update check, crash note): a card on a dimmed layer inside the window, a borderless owned / centred window from the tray; verb buttons, destructive red, the safe choice focused, Esc / Enter, light and dark, narrow windows; same answers through a nested frame. The viewer's own delete confirm stays as it was |

## Next

- Places by name - **not without an online service**: Windows has no offline reverse geocoder; a bundled offline place list (country / city) could come later
- Faces and objects ("dogs", "beach") - would need an on-device model; not planned for now
- Thumbnails and playback for codecs Windows doesn't have (HEVC / HEIF without Windows' extensions) - the files are kept and show once the extensions are installed
- More than one library folder, and moving the library (today: pick a new folder; nothing is moved out of the old one) - needs Hallow Remote to serve items from more than one root (its `library.json` reader and its file / thumbnail / have checks resolve every path against the one `root`, and `receive.json` names one staging folder)
- The phone's viewer showing a turned photo the turned way: the thumbnails already are; the full photo needs Hallow Remote to pass `rot` in `api/photos/library` items (Hallow Photos for Android 1.2 already reads it)
- Sharing an album as a link - only through Hallow Remote, later

## Not verified

- A real phone over Tailscale with HTTPS; the shell's thumbnails for HEIC / HEVC on a PC with Windows' extensions; a real NAS share (tests used a temp folder as the "NAS")
