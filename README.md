<p align="center">
  <img src="framework/Assets/logo.png" width="72" alt="Meddle icon">
</p>

<h1 align="center">Meddle</h1>

<p align="center">
  A local patcher for the Medal desktop app on Windows.<br>
  Tested on Medal <code>2652.761.1</code>.
</p>

<p align="center">
  <img src="docs/screenshot.png" alt="Meddle window">
</p>

## What this is

Meddle opens the `app.asar` file in your Medal install, turns on client-side premium features, and changes a few library options. It saves a backup before touching anything, so **Restore Original** always puts your files back.

- Only edits files inside your Medal install folder (`app.asar` and its unpacked folder).
- Runs completely offline. No telemetry, no auto-updater, no servers.
- Medal itself still connects to Medal's servers as normal.

## No downloads

This repo has no `.exe` and no releases page. Build it yourself using GitHub Actions or on your own PC.

If someone gave you a prebuilt exe from a video, link, or mirror, it did not come from here. Don't run it.

## Features

**Included by default**
- **Clean downloads** — Downloads clips without the Medal watermark in the resolutions the dialog offers.
- **No ads** — Hides ad slots in the app.
- **Premium UI** — Shows an active Premium plan on the sidebar, billing page, and profile, plus a local-only badge next to your name (profile, chat, hub).
- **Profile backgrounds** — Unlocks every background in the picker.
- **Screen recording uploads** — Removes the local block on uploading screen recordings.
- **Higher upload limits** — Lifts client-side length, resolution, and frame rate limits.
- **Watermark toggle** — Enables the author watermark switch in settings.
- **Custom hotkey sounds** — Opens the sound picker for clip, bookmark, screenshot, session, and notification alerts (including your own mp3/wav files).
- **Editor extras** — Opens editor options normally hidden behind the premium flag.
- **Permanent share links** — Copy Link creates an Unlisted link instead of an expiring one, and copying an expiring link upgrades it.
- **Private audience** — Adds a Private option to the clip page audience picker.

**Off by default (risky)**

> **Warning:** The upload patches (`Cloud uploads`, `Sync to Cloud button`, `Library Cloud Sync`, and `Cloud Sync eligibility`) change how uploads are sent to Medal's servers. They are **turned off by default** because they are risky. Only turn them on at your own risk.
>
> The cleanup patches (`Free-up Space after upload`, `Auto delete after 5 GB limit`, and `Free-up Space setting`) let Medal's "delete original files after cloud backup" setting work with Private uploads instead of the Cloud Backup tier. They are off by default too; with that setting on, local files are removed once you exceed the 5 GB retention budget.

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
2. Pick the patches you want. Hover a patch to see what it does. Your picks are remembered for next time.
3. Click **Patch Medal**.

It closes Medal, backs up `app.asar` on the first run, applies the patches, verifies the rebuild, and then swaps the file in atomically. Click **Restore Original** to undo everything.

For a headless test (no window, writes `selftest.log` next to the exe):

```powershell
Meddle.exe --selftest
```

## Quick FAQ

| Question | Answer |
| --- | --- |
| **Do I need the backup?** | Yes. **Restore Original** uses it to revert your install. |
| **What happens after a Medal update?** | Medal replaces `app.asar`. Patch again after updating. If patterns changed, Meddle stops with an error instead of breaking your install. |
| **Why does Windows SmartScreen warn?** | The exe is unsigned and edits another app's files. Build it from source if you want to be sure what you're running. |
| **Does it remember my picks?** | Yes. Selections are saved in `meddle-patches.txt` next to the exe. Risky patches stay off until you turn them on yourself. |
| **Does it need internet?** | No. It only reads and writes local files. |

## Files

| Path | What it does |
| --- | --- |
| `framework/Program48.cs` | App window, scrollbars, live status, taskbar icon |
| `framework/Core.cs` | ASAR reader/writer, patch list, patch engine |
| `framework/build.cmd` | Build script for `csc.exe` |
| `framework/Assets/logo.png` | App icon PNG |
| `framework/Meddle.ico` | Exe and taskbar icon |

## License

MIT — see [LICENSE](LICENSE). Not affiliated with Medal.
