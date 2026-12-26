<p align="center">
  <img src="framework/Assets/logo.png" width="72" alt="Meddle icon">
</p>

<h1 align="center">Meddle</h1>

<p align="center">
  A local interface and library preferences utility for the Medal desktop app on Windows.<br>
  Tested on Medal <code>2652.761.1</code>.
</p>

<p align="center">
  <img src="docs/screenshot.png" alt="Meddle window">
</p>

## What this is

Meddle edits local interface flags and library preferences in your own Medal install. It keeps a backup before writing, so **Restore Original** returns the app to its prior state.

- Only edits files inside your Medal install folder (`app.asar` and its unpacked folder).
- Runs completely offline. No telemetry, no updater, no servers of its own.
- No proprietary files are bundled. No server-side checks are altered.
- Medal itself still connects to Medal's servers as normal.

## No downloads

This repo has no `.exe` and no releases page. Build it yourself using GitHub Actions or on your own PC.

If someone gave you a prebuilt exe from a video, link, or mirror, it did not come from here. Don't run it.

## Changes

**Included by default**
- **Clean downloads** — Downloads clips without the Medal watermark in the resolutions the dialog offers.
- **No ads** — Hides ad slots in the app.
- **Interface flags** — Local display of the full sidebar, billing and profile UI, plus a local badge next to your name (profile, chat, hub).
- **Profile backgrounds** — Shows all backgrounds in the picker.
- **Screen recording uploads** — Enables uploading screen recordings from the client.
- **Higher upload limits** — Raises the local upload length, resolution and frame rate fields.
- **Watermark toggle** — Shows the author watermark switch in settings.
- **Custom hotkey sounds** — Opens the sound picker for clip, bookmark, screenshot, session, and notification alerts (including your own mp3/wav files).
- **Editor extras** — Shows the full set of local editor options.
- **Permanent share links** — Copy Link creates an Unlisted link instead of an expiring one, and copying an expiring link upgrades it.
- **Private audience** — Adds a Private option to the clip page audience picker.
- **Disable auto updates** — Stops the built-in updater from replacing the local install on its own.

**Optional, off by default**

> Local upload privacy preferences. These change which privacy setting the client requests when uploading. Only enable them if you know what that means.
>
> The cleanup options (`Free-up Space after upload`, `Auto delete after 5 GB limit`, and `Free-up Space setting`) let the "delete original files after cloud backup" setting work with Private uploads. With that setting on, local files are removed once you exceed the 5 GB retention budget.

**Not changed**
- Anything enforced on Medal's servers (storage quota, subtitles, achievements, recorder token) still comes from Medal.

## Build

### GitHub Actions (easiest)
1. Fork this repo.
2. Open **Actions → Build**.
3. Click **Run workflow**.
4. Download the `Meddle` artifact when it finishes.

The workflow only runs when you trigger it manually.

### Local build
Uses the .NET Framework compiler that comes with Windows 10/11:

```powershell
cd framework
.\build.cmd
```

This creates `framework\Meddle.exe` (under 100 KB).

## How to use

1. Open `Meddle.exe`.
2. Pick the changes you want.
3. Click **Apply changes**.

It closes Medal, backs up `app.asar`, applies the changes, and checks the result before replacing the file. Click **Restore Original** to undo everything.

For a headless check (no window, writes `selftest.log` next to the exe):

```powershell
Meddle.exe --selftest
```

## Quick FAQ

| Question | Answer |
| --- | --- |
| **Do I need the backup?** | Yes. **Restore Original** uses it to revert your install. |
| **What happens after a Medal update?** | Medal replaces `app.asar`. Apply changes again after updating. If patterns changed, Meddle stops with an error instead of breaking your install. |
| **Why does Windows SmartScreen warn?** | The exe is unsigned and edits another app's files. Build it from source if you want to be sure what you're running. |
| **Does it need internet?** | No. It only reads and writes local files. |

## Files

| Path | What it does |
| --- | --- |
| `framework/Program48.cs` | App window, scrollbars, live status, taskbar icon |
| `framework/Core.cs` | ASAR reader/writer, change list, local engine |
| `framework/build.cmd` | Build script for `csc.exe` |
| `framework/Assets/logo.png` | App icon PNG |
| `framework/Meddle.ico` | Exe and taskbar icon |

## License

MIT — see [LICENSE](LICENSE). Not affiliated with Medal.
