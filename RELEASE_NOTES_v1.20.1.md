# SoundPad v1.20.1 — Push-to-talk fix

## Auto push-to-talk fixes

- The talk key is released shortly after you stop hearing a sound. Before, silence at the end of a file kept the key pressed until the file ended.
- The **Stop All Sounds** shortcut now releases the talk key immediately, and sends the release again after you let go of the shortcut. This helps when the same keys also open a game overlay, such as Shift+Tab in Steam, that can hide the release from the game.
- A busy SoundPad window can no longer delay releasing the key.
- SoundPad checks that the key really came up and tries again if it did not.

If Stop All uses Shift+Tab, consider choosing another shortcut in **Settings > Global Shortcuts**, because Steam uses the same keys to open its overlay.

## Upgrade and downloads

Run **SoundPad-Setup-1.20.1.exe** to update your existing installation. Existing sounds, decks, settings, and shortcuts are preserved. A portable ZIP, SHA256 checksums, and release manifest are included.

## Validation

213 automated audio and workspace checks passed, including 11 new checks for releasing the talk key. Key presses and a global shortcut were also checked with real Windows input. The Steam overlay and individual games were not tested. The self-contained Windows build and Inno Setup installer are packaged for this release. Clean-machine installation was not repeated.
