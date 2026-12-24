# SoundPad v1.21.0 — Built-in virtual microphone setup

## Virtual microphone included

- SoundPad now comes with VB-CABLE by VB-Audio, so Discord and games can hear your sounds without a separate download.
- Keep **Set up the virtual microphone** ticked in the installer, allow the Windows prompts, and restart once. The option is hidden if VB-CABLE is already installed.
- After the restart, SoundPad selects the virtual microphone by itself. An output you already chose is never replaced.
- If Windows makes the new device your default speakers or microphone, SoundPad switches back to the ones you used before.

## Status, repair, and test

- **Settings > Discord / Game Routing** shows whether the virtual microphone is ready, with **Set Up** or **Repair** when needed. This also works in the portable version.
- **Test Discord Output** now listens at the other end and tells you whether the virtual microphone works.
- SoundPad updates never change the virtual microphone. Uninstalling SoundPad asks before removing it.

In Discord or your game, choose **CABLE Output** as the microphone.

## About VB-CABLE

VB-CABLE is made by VB-Audio Software: www.vb-cable.com. It is a donationware, all participations are welcome. SoundPad includes the original package unmodified. Companies and organizations may need a paid license from VB-Audio.

## Upgrade and downloads

Run **SoundPad-Setup-1.21.0.exe** to update your existing installation. Existing sounds, decks, settings, and shortcuts are preserved. A portable ZIP, SHA256 checksums, and release manifest are included.

## Validation

237 automated audio and workspace checks passed, including 24 new checks for the virtual microphone setup. Detection and audio were also checked with a real VB-CABLE installation, and the installer was checked with isolated test installs. First-time driver installation on a PC without VB-CABLE has not been tested yet.
