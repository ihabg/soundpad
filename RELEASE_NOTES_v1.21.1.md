# SoundPad v1.21.1 — Sound Editor fixes

## Sound quality

- Left and right no longer swap after cutting, trimming, or moving a clip. This also fixes trimmed sounds played from the soundboard.
- The two halves of a cut clip join without a gap.

## Sound Editor

- Effects on a cut sound are processed once instead of once per piece, so previews and saving are much faster. Playing an unchanged mix again starts at once.
- Click or drag on the ruler during a preview, and it continues from where you let go.
- Pasted, duplicated, and added clips use the next free space, and trimming stops at the neighboring clip.
- Waveforms follow the clip's speed, reverse, and normalize settings, and cuts already saved on the sound.
- Dragging clips is smoother, and the Edit window's preview does less work.
- The editor now tells you when a mix is over 10 minutes, a clip could not be processed, or a loud mix was turned down.

Mixes you saved before this update are not changed. If one has its sides swapped, save it again from its editable mix.

## Upgrade and downloads

Run **SoundPad-Setup-1.21.1.exe** to update your existing installation. Existing sounds, decks, settings, and shortcuts are preserved. A portable ZIP, SHA256 checksums, and release manifest are included.

## Validation

262 automated audio and workspace checks passed, including 25 new checks for the Sound Editor. They use generated audio and a simulated output. First-time installation of the virtual microphone on a PC without VB-CABLE was not tested for this version.
