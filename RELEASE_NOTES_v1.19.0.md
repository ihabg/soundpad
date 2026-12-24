# SoundPad v1.19.0 — Playback control and device reconnect

## Play modes

- Each sound now has its own play mode: **Play once**, **Loop until stopped**, **Hold to play**, or **Press again to stop**.
- Right-click a sound and choose **Play Mode**, or set it in **Edit**. Modes work with hotkeys, list rows, pads, and Mini Mode.
- Existing sounds keep playing once, as before. Play modes are included in duplicates and backups.

## Master volumes

- **What you hear** and **What others hear** have separate volume sliders in **Settings → Audio Routing**.
- The microphone keeps its own volume.

## Device reconnect

- When the monitor device is unplugged, SoundPad moves to the default output, and playing sounds continue there.
- When the virtual cable disappears, virtual output turns off instead of playing your microphone through your speakers.
- SoundPad switches back to your chosen devices when they return. Windows notifies it about device changes, so it does not check for them in the background.
- Instant Replay capture devices are not reconnected automatically.

## Safer updates and backups

- The in-app updater checks each installer against its published SHA256 checksum. A file that does not match is deleted and never run.
- Exporting a backup replaces the previous file only after the new backup is complete, and suggests the same file next time so backups do not pile up.
- Removing a sound now stops it if it is playing, and duplicating a deck keeps each sound's tags, cuts, speed, and effects.

## Upgrade and downloads

Run **SoundPad-Setup-1.19.0.exe** to update your existing installation. Existing sounds, decks, settings, and shortcuts are preserved. A portable ZIP, SHA256 checksums, and release manifest are included.

## Validation

150 automated audio and workspace checks passed, including 36 new checks for play modes, master volumes, device changes, verified updates, and backups. Idle CPU and memory use measured about the same as v1.18.4. The self-contained Windows build and Inno Setup installer are packaged for this release. Clean-machine installation was not repeated.
