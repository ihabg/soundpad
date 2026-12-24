# SoundPad v1.18.4 — Preview resume fix

## Preview fixes in Edit Sound

- Play Preview now continues from where you paused instead of jumping back to the beginning. This replaces the reset behavior introduced in v1.18.3.
- The preview button switches between **Play Preview** and **Pause Preview**, and shows the time where you paused.
- Click the waveform during a preview to keep playing from that position. Dragging the playhead handle pauses the preview and continues when you release it.
- New **Back to Start** button returns the playhead to the beginning. A preview that has reached the end also starts over on the next play.
- Spacebar plays and pauses the preview after you click the waveform, even if a text field was focused before.
- Resuming or seeking with effects enabled reuses the rendered audio instead of rendering it again.
- Resuming partway through a fade keeps the correct fade level.

## Upgrade and downloads

Run **SoundPad-Setup-1.18.4.exe** to update your existing installation. Existing sounds, decks, settings, and shortcuts are preserved. A portable ZIP, SHA256 checksums, and release manifest are included.

## Validation

114 automated audio and workspace checks passed, including 12 new checks for pausing, resuming, seeking, restarting, fades, cut blocks, and effects. The self-contained Windows build and Inno Setup installer are packaged for this release. Clean-machine installation and extended game/Discord routing were not repeated.
