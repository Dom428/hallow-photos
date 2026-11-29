# Hallow Photos roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | The organiser (`.hallow-incoming` from Hallow Remote 1.24 -> `<year>\<MM Month>` by the phone's date / EXIF DateTimeOriginal / file time; duplicates by SHA-256; never writes over a file; safe names; Live photo pairs side by side), the index `library.json` (id = first 16 hex of the SHA-256, path inside the library, size, date, pixels, GPS, album = the first folder that isn't a year, device) read by Remote, the scan of files you add (size + time, then SHA-256), EXIF / GPS through WIC, shell thumbnails (IShellItemImageFactory) with a WPF fallback, a virtualised timeline / albums / date search, the viewer (MediaElement for video), per-phone stats, Copy to NAS (temp name + SHA-256 check + rename, clashes left alone, `nas.json` of what it copied, offline retries 1 / 2 / 5 / 10 / 30 min, mirror removals off by default and moved to `Hallow Photos removed`), `receive.json`, `progress.json` -> "Backing up 12 of 340", tray, status.json (counts only), family pipe, theme.json light / dark + accent, crash reports, GitHub updates, `--snap` with a made-up library, `--organise` (test folder only) for the cross test |

## Next

- Places by name - **not without an online service**: Windows has no offline reverse geocoder; a bundled offline place list (country / city) could come later
- Faces and objects ("dogs", "beach") - would need an on-device model; not planned for now
- Thumbnails and playback for codecs Windows doesn't have (HEVC / HEIF without Windows' extensions) - the files are kept and show once the extensions are installed
- Rotate / delete from the viewer (to the Recycle Bin) - later
- More than one library folder, and moving the library (today: pick a new folder; nothing is moved out of the old one)
- Sharing an album as a link - only through Hallow Remote, later

## Not verified

- A real phone over Tailscale with HTTPS; the shell's thumbnails for HEIC / HEVC on a PC with Windows' extensions; a real NAS share (tests used a temp folder as the "NAS")
