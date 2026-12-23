<p align="center">
  <img src="framework/Assets/logo.png" width="72" alt="Meddle icon">
</p>

# Meddle

A local patcher for the Medal desktop app on Windows. It opens the
`app.asar` in your own install, unlocks the premium parts of the client
and changes a few library behaviors. It writes a backup first, so
Restore puts everything back.

![The patcher window](docs/screenshot.png)

## No downloads here

This repository has no exe and no releases. To get a build, fork it and
run the **Build** workflow yourself, or compile it locally (see
[Build](#build)).

If you got an exe from a video, a mirror or a download site, it did not
come from here. Don't run it.

## What it touches

- Only files inside your Medal install folder (`app.asar` and its
  unpacked folder) plus the backup written next to them.
- No telemetry, no update check, no server of its own.
- Medal itself stays an online app; the patcher doesn't change that.

## What it does

Tested on Medal 2651.753.1.

- **Clean downloads.** Clips download without the Medal watermark, in
  the resolutions the download dialog offers.
- **No ads.** The ad slots in the app UI are hidden.
- **Premium everywhere.** The sidebar upsell, billing page and profile
  screens show an active Premium plan, and a premium badge appears next
  to your name in your own client (profile, chat, premium hub). The
  badge is local view only.
- **Profile backgrounds.** The picker shows every background as
  unlocked and saving one works.
- **Screen recording upload.** Screen recordings can be uploaded
  instead of being kept on your PC only.
- **Higher upload caps.** The client-side quality and length limits are
  lifted, so longer and higher-resolution clips can be published.
- **Watermark toggle.** The author watermark switch in settings is
  available.
- **Custom hotkey sounds.** The premium sound picker is open for clip,
  bookmark, screenshot, session and notification alerts, including your
  own mp3/wav files.
- **Editor extras.** Editor options that were hidden behind the premium
  flag are opened.
- **Cloud Sync as storage (risky, off by default).** Library Cloud Sync
  uploads clips as Private instead of the Cloud Backup tier the server
  refuses. Synced clips show up under Library → Uploaded and can be
  downloaded from there. The sync icon and the sidebar "Back up now"
  button hide once a clip is uploaded.
- **Permanent share links.** Copy Link creates an Unlisted link instead
  of an expiring Ephemeral one, and copying a clip whose link was
  already expiring upgrades that same link. Shared clips stay in
  Uploaded.
- **Private uploads (risky, off by default).** Anything that asks for
  cloud or library storage is saved as Private, which avoids the 403
  premium upload error.
- **Private audience.** The clip page audience selector can set a clip
  to Private; the post dialog only offers Public and Unlisted.

> **Warning — Cloud Private Upload:** The cloud/private upload patches
> (`Private Uploads`, `Cloud Button → Private`, `Cloud Sync Uploads as
> Private`, and `Cloud Sync Eligibility Query`) rewrite how uploads are
> sent to Medal's servers. They are **risky** and **turned off by
> default** in the patcher — enable them only at your own risk.

Server-side features (storage quota, subtitle generation, achievements,
the recorder token) are not touched and still come from Medal.

## FAQ

**Do I need the backup?** Yes. Medal replaces `app.asar` when it
updates, and the backup is what Restore uses.

**Will it work after a Medal update?** Not until the patcher is updated
for that version. It checks every pattern before writing, so it stops
with an error instead of leaving a half-patched install.

**Why does Windows warn about the exe?** It is unsigned and swaps files
in another app's folder, which is exactly what SmartScreen is suspicious
of. The source is here; build it yourself if you don't trust a build.

**Can I use a build from someone else?** Treat it as untrusted. This
repo can't verify or support third-party builds.

**Does it need internet?** No. The patcher only reads and writes local
files.

## Build

There is no exe in this repo and no release page. To get a binary you
build it yourself.

### From a fork

1. Fork this repo.
2. In your fork open **Actions → Build**.
3. Press **Run workflow** and wait for the run to finish.
4. Download the `Meddle` artifact from the run.

The workflow only runs when you start it; nothing builds on push.

### Locally

You need the .NET Framework compiler that ships with Windows.

```powershell
cd framework
.\build.cmd
```

That writes `framework\Meddle.exe` (under 100 KB).

## Use

Run the exe, pick the features, hit **Patch Medal**. It closes Medal,
backs up the original asar next to the installed one, patches it and
verifies the rebuild. **Restore Original** puts the backup back.

For a headless check:

```powershell
Meddle.exe --selftest
```

It writes `selftest.log` next to the exe and opens no window.

## Layout

| Path | What it is |
|-|-|
| `framework/Program48.cs` | WinForms UI |
| `framework/Core.cs` | asar reader/writer, patch list, and patch engine |

## License

MIT, see [`LICENSE`](LICENSE).

Not affiliated with Medal. It only touches your local copy.
