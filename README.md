# SoundPad

A Windows soundboard app with a dark comic-inspired interface, bold ink outlines, and yellow/cyan accents.
Play sounds to any output device, route them into Discord and games with the included virtual microphone, and assign global hotkeys so your hands never leave the keyboard.

---

## Features

- **Soundboard shortcut lock** — click the lock beside the sound count to release all SoundPad global hotkeys to your game. The icon changes between open/cyan and closed/yellow, with a LOCKED label. Set a toggle shortcut by right-clicking the lock or going to Settings → Global Shortcuts → Soundboard lock. While locked, only this toggle shortcut remains registered; sound, Stop All, and replay shortcuts are released. Mouse controls and any already-playing audio continue normally. The state and shortcut persist across restarts and deck changes.

- **Recording workspace** — a dedicated Recording tab for Instant Replay, manual capture, and recent clips. Save the last 15, 30, or 60 seconds (or the full replay buffer); record new clips up to 5 minutes, with automatic saving at the limit or on app exit. Capture the selected system output with an optional microphone. View live levels and saved waveforms, preview locally on the monitor output, trim non-destructively in the sound editor, then add a copy to your active deck. Recording history persists in `%AppData%\SoundPad\Recordings`; unadded recordings stay separate from decks and are not included in library ZIP backups.
- **Sound library** — add any MP3/WAV/OGG/FLAC/AAC/M4A file, give it a display name, category, and tags; set per-sound volume; search by name, category, or tag; filter by tag; sort by Manual order, Name A–Z, Name Z–A, Newest, Oldest, Category, or Favorites first; Manual order enables drag-and-drop reorder
- **Profiles / Decks** — organize sounds into named decks; create, rename, duplicate, and delete decks; the active deck persists across restarts; sounds, categories, and hotkeys are all per-deck; switching decks stops active sound effects but does not interrupt mic passthrough; the Stop All hotkey remains global
- **Grid / Pad View** — toggle between List and Grid view using the toolbar buttons; List View shows the full editing table and is best for managing sounds; Grid View shows large clickable pads (name, category, hotkey, and favorite star) optimized for quick soundboard use during Discord sessions or gaming; active pads highlight and show a ▶ indicator; hotkey presses highlight the correct pad; Stop All clears all pad highlights; search and category filters work in Grid View; deck switching refreshes the grid; right-click any pad for the same actions as List View; selected view persists across restarts; drag pads or rows to reorder sounds within the active deck — order persists after restart and affects both views; Grid View pad size is configurable (Small / Medium / Large); Compact Grid Mode hides category badges and favorite stars for a denser layout
- **Mini Mode / Floating Soundboard** — click **Mini** in the toolbar to open a compact always-on-top floating window showing every pad in the active deck; play or stop sounds directly from Mini Mode; active state syncs bidirectionally with the main window — playing from either UI highlights the pad in both; Stop All works from either window; deck switching and active deck renames update Mini Mode automatically; the pin button toggles always-on-top; closing Mini Mode hides it without exiting the app; Mini Mode window size and position persist across restarts; hotkeys continue to work while Mini Mode has keyboard focus; designed for Discord and gaming use where the main window is hidden in the tray
- **Sound colors** — right-click any sound in List View or Grid View → **Color…** to open the Color Picker dialog; choose one of 9 preset colors (Red, Orange, Yellow, Green, Blue, Purple, Pink, Gray, or Default to clear), or enter a custom HEX code like `#FFAA00`, or adjust RGB sliders (0–255); a live preview swatch updates as you type; Apply saves, Cancel discards; in List View the color appears as a 4 px vertical accent stripe on the left edge of the row; in Grid View the color fills the pad background; colors are stored per-sound as `PadColor`; old decks, settings, and backups without `PadColor` load correctly with the default appearance
- **Favorites** — star any sound to pin it in the Favorites filter
- **Recent sounds** — filter to the last 7 days of played sounds, ordered by most recently played
- **Drag-and-drop import** — drag audio files directly onto the Sound Library panel to add them instantly
- **Library backup** — export your entire sound library (sounds + metadata) to a ZIP, and import it on another machine
- **Dual output** — Monitor Output (hear it yourself) and Virtual Output (send to Discord/VB-CABLE) run simultaneously
- **Play modes** — set each sound to play once, loop until stopped, play while held, or stop when pressed again; works with hotkeys, rows, pads, and Mini Mode
- **Master volumes** — separate volumes for what you hear and what others hear
- **Automatic device reconnect** — when headphones or a virtual cable are unplugged, SoundPad falls back safely and switches back when they return
- **Now playing bar** — pause, seek, or stop the newest sound from the footer
- **Auto push-to-talk** — holds your Discord or game talk key while sounds play to others (off by default)
- **Voice ducking** — lowers sounds while you talk (off by default)
- **Even loudness** — makes loud and quiet sounds feel equally loud (off by default)
- **Random sound** — play a random sound from the current view, with a button or a global hotkey
- **MIDI controllers** — assign sounds to pads or keys (off by default)
- **Active sound controls** — each playing sound shows a live Stop button on its row; the row highlights while active
- **Playback mode** — choose between **Mix** (all sounds play simultaneously) or **Interrupt** (each new sound stops the previous one)
- **Global hotkeys** — assign Ctrl+Alt+1…N (or any combo) to sounds; they fire even when the app is minimised or hidden
- **Stop All hotkey** — a single global key stops every playing sound instantly
- **Microphone passthrough** — your mic audio is mixed into the virtual output so Discord hears both you and the sounds
- **Discord / Game Routing Wizard** — step-by-step guide with live status dots and auto-detect for VB-CABLE / Voicemeeter
- **Audio Performance Presets** — choose between Stable (300 ms), Balanced (100 ms), and Low Latency (60 ms) buffer sizes
- **In-app updater** — when a new release is detected, a panel appears with release notes and a **Download & Install** button; the installer downloads to a safe temp path, verifies the file, asks for confirmation, and launches the installer — the app never overwrites its own running executable; auto-check only notifies and never downloads automatically
- **Tray mode** — minimise or close to the system tray; hotkeys keep working
- **Start with Windows** — one toggle to register SoundPad in the current-user Run key (no admin required)
- **Settings persistence** — devices, volume, window position, and all hotkeys survive restarts
- **Perceptual volume curve** — the volume slider feels natural (power-2 curve: 50 % UI = −12 dB)
- **Pro Sound Editor** — CapCut-style block timeline; Select (A) and Cut (C) tools; cut splits a block without removing audio; remove blocks to ripple remaining audio together; drag block edges to trim; drag blocks to reorder; Undo (Ctrl+Z) and Redo (Ctrl+Y / Ctrl+Shift+Z); Copy (Ctrl+C) and Paste (Ctrl+V) blocks; time ruler above waveform; selected block info; Spacebar preview play/pause; zoom slider (1×–10×); draggable playhead arrow; snap cut to playhead; Fade In / Fade Out applied to the joined output; non-destructive — original files never modified; segments saved in decks.json and backups; Instant Replay clips use the same editor
- **Audio Effects** — shared controls in Edit Sound and the Sound Editor: Reverse, Normalize, Pitch shift, Echo / delay, Reverb, Radio / telephone filter, Distortion, and 8D. Choose an effect from the dropdown; Speed (0.5–2×) stays separate with its own Reset. Editor effects are per clip, support Undo/Redo, and persist in drafts. Library effects persist in backups and apply to playback and exports.
- **Category Manager** — create, rename, and delete custom sound categories; deleting a category with sounds prompts where to move them; chained operations resolve correctly
- **Sound row context menu** — right-click any sound row or pad card: Edit, Favourite/Unfavourite, Duplicate (same audio file, same trim/fade/volume/effects, no hotkey), Color… (opens Color Picker dialog), Reveal in Folder, Remove

---

## Installation

1. Download **SoundPad-Setup-1.21.1.exe** from the Releases page.
2. Run the installer. No administrator password is needed — it installs per-user to  
   `%LocalAppData%\Programs\SoundPad`.
3. Keep **Set up the virtual microphone** ticked, so Discord and games can hear SoundPad. Windows asks for administrator permission for this step only. The option is hidden if VB-CABLE is already installed.
4. Optionally tick **Create a Desktop shortcut** during setup.
5. Restart Windows if setup asks for it. Otherwise click **Launch SoundPad**, or find it in the Start Menu.

> **Windows SmartScreen warning** — SoundPad is not yet code-signed. Windows may show  
> "Windows protected your PC" on first run. See [Windows SmartScreen and Smart App Control](#windows-smartscreen-and-smart-app-control) below.

---

## Download and verify

The official download source is the **[GitHub Releases page](https://github.com/ihabg/SoundPad/releases)**.

Two release artifacts are available for each version:

| File | Description |
|---|---|
| `SoundPad-Setup-X.Y.Z.exe` | **Recommended** — installer, installs per-user to `%LocalAppData%\Programs\SoundPad` |
| `SoundPad-Portable-X.Y.Z.zip` | No install required — extract anywhere and run `SoundPad.App.exe` directly |

A SHA256 checksum file is published alongside each artifact (`.sha256`) and the hash is also included in the release notes.

### Verifying the SHA256 checksum

Open a PowerShell window in the folder where you downloaded the file and run:

```powershell
Get-FileHash .\SoundPad-Setup-X.Y.Z.exe -Algorithm SHA256
```

Compare the `Hash` field in the output to the value in `SoundPad-Setup-X.Y.Z.exe.sha256` (or the release notes). They must match exactly. A mismatch means the file was corrupted or tampered with — delete it and re-download from the official Releases page.

For the portable ZIP:

```powershell
Get-FileHash .\SoundPad-Portable-X.Y.Z.zip -Algorithm SHA256
```

---

## Windows SmartScreen and Smart App Control

**SoundPad is currently unsigned.** Because it has not yet obtained a code-signing certificate, Windows may display security warnings when you run the installer or the portable exe for the first time.

### Windows SmartScreen

If Windows shows **"Windows protected your PC"**:

1. Click **More info**
2. Click **Run anyway**

This warning appears for any recently published unsigned executable, not because the file is harmful.

### Smart App Control

Smart App Control (Windows 11 only) is stricter than SmartScreen and may block unsigned apps outright. If SoundPad is blocked:

- **Verify the SHA256 checksum** to confirm the file is authentic (see above)
- **Download only from the official GitHub Releases page**
- **Build from source** if you prefer not to run unsigned binaries — see [Building from source](#building-from-source)

Smart App Control reputation builds over time as more users run the signed release. Code signing is a planned future step that will eliminate these warnings.

> **Do not disable Windows security to run SoundPad.** If you are blocked and the SHA256 matches, the safest options are building from source or waiting for a signed release.

### Developer machines

On machines with Smart App Control enabled, running a freshly built `dotnet run` or `dotnet publish` output may also be blocked. Developer machines typically disable Smart App Control (it can only be turned off, not on, once changed — see Windows Security settings). This affects the dev build only, not end-user installs.

---

## Discord / VB-CABLE routing

SoundPad can send sounds directly into Discord (or any other voice chat) without a physical cable.

SoundPad comes with **VB-CABLE by VB-Audio** as its virtual microphone, so there is nothing else to download.

1. Keep **Set up the virtual microphone** ticked in the installer, or click **Set Up** in SoundPad → **Settings** → **Discord / Game Routing**. The portable version can do this too.
2. Restart Windows once.
3. Open SoundPad. It selects `CABLE Input` as the **Virtual Output** by itself, unless you already chose another one. Check that **Monitor Output** is your real speakers/headphones.
4. In Discord → **Voice & Video** → **Input Device**: choose `CABLE Output (VB-Audio Virtual Cable)`.
5. Press a sound hotkey — you will hear it in your headphones (Monitor Output) and Discord will hear it through CABLE.

SoundPad keeps your default Windows speakers and microphone if the new device takes their place. If the virtual microphone stops working, the same section shows a **Repair** button. Updates never touch it, and uninstalling SoundPad asks before removing it.

> **VB-CABLE** is made by VB-Audio Software: [www.vb-cable.com](https://www.vb-cable.com). It is a donationware, all participations are welcome. SoundPad includes the original package unmodified. Companies and organizations may need a [paid license](https://vb-audio.com/Services/licensing.htm).

Voicemeeter and other virtual cables still work: choose them as the **Virtual Output**.

---

## Discord / Game Routing Wizard

The **Settings** tab includes a Routing Wizard that removes the guesswork from the setup above.

- **Live status dots** show Monitor Output, Virtual Output, and Mic Passthrough state at a glance.
- If no virtual cable is selected, a warning banner appears with a **Use Recommended Setup** button that auto-selects the best detected device (VB-CABLE, Voicemeeter, etc.).
- **Test Discord Output** plays a 1.5-second tone to the virtual device, listens at the other end, and tells you whether the virtual microphone works.
- Warning banners also flag same-device conflicts (Monitor = Virtual) and mic-with-no-device conditions.

---

## Microphone passthrough

When mic passthrough is enabled, your microphone is mixed into the virtual output alongside sounds, so Discord hears both your voice and SoundPad audio without you switching inputs.

1. Connect a microphone.
2. In SoundPad → **Settings** tab:
   - Enable **Mic Passthrough**.
   - Select your microphone from the **Microphone** drop-down.
   - Adjust **Mic Volume** so your voice is at a comfortable level relative to the sounds.
3. VB-CABLE must be set as the Virtual Output (see above).
4. Discord's input must be set to `CABLE Output`.

> Passthrough adds roughly 20 ms of latency. This is intentional to keep the buffer stable  
> while still being imperceptible in voice chat.

---

## Profiles / Decks

Decks let you organize your sound library into independent sets — one deck per game, stream, or scenario.

The deck bar appears at the top of the Sound Library panel as a row of chips. Click a chip to switch to that deck. The active chip is highlighted.

| Action | How |
|---|---|
| **Create deck** | Click **+** in the deck bar, enter a name |
| **Rename deck** | Right-click a deck chip → Rename |
| **Duplicate deck** | Right-click a deck chip → Duplicate (copies all sounds and categories; hotkeys are cleared to avoid conflicts) |
| **Delete deck** | Right-click a deck chip → Delete (the last remaining deck cannot be deleted) |

**What is per-deck:**
- Sounds — adding, removing, and editing sounds only affects the active deck
- Categories — Category Manager changes apply to the active deck only
- Hotkeys — only the active deck's hotkeys are registered with Windows; the same combo can be reused across decks without conflict
- Favorites and Recent — starred sounds and play history are scoped to each deck

**What is global:**
- Stop All hotkey — stops all sounds regardless of which deck is active
- Mic passthrough — switching decks does not affect passthrough; it continues uninterrupted
- Audio device selection and performance preset

**Migration from v1.3 and earlier:**
On first launch after upgrading, SoundPad automatically migrates your existing `sounds.json` into a new **General** deck. The original `sounds.json` is renamed to a timestamped backup (e.g. `sounds.json.v1.3.bak_20260623120000`) and kept in `%AppData%\SoundPad\`. No sounds are lost.

---

## Grid / Pad View

SoundPad offers two views for the sound library, toggled by the **List** and **Grid** buttons in the toolbar.

### List View (default)

The full editing table with name, category, hotkey, volume slider, and created date columns. Best for managing, editing, and organising sounds.

### Grid View

Large clickable pads arranged in a wrap layout — ideal for quick soundboard use during a Discord session or while gaming.

Each pad shows:
- Sound name (center, bold)
- Category badge (bottom left)
- Hotkey label (top right, if assigned)
- Favorite star (top left)
- ▶ playing indicator (bottom right, while active)

**Interaction in Grid View:**
- **Click a pad** — plays the sound; click again to stop it
- **Right-click a pad** — same context menu as List View (Edit, Favourite/Unfavourite, Duplicate, Color, Reveal in Folder, Remove)
- **Active pad** — highlights with an accent-colour background and shows the ▶ indicator
- **Hotkey press** — highlights the correct pad exactly as clicking would
- **Stop All** — clears all pad highlights immediately
- **Search and category filter** — both work in Grid View and refresh the pad layout
- **Deck switching** — switching decks reloads the grid with the new deck's sounds

### Drag-and-drop reorder

Sounds can be reordered by dragging within the active deck. Reorder works in both List View and Grid View.

- **List View** — drag any row by its non-interactive area (not the Play button, Volume slider, or Hotkey button). A 2 px drop indicator line shows the insert position.
- **Grid View** — drag any pad card. A card-sized placeholder shows the insert position. The placeholder matches the current pad size.
- **Order persists** — the new order is saved to `decks.json` immediately and is reflected in both views after the drop.
- **Reorder is blocked** when a category filter other than **All** is active, the search box is non-empty, the tag filter is set to anything other than **Any Tag**, or the sort order is not **Manual order**. A message appears in the status bar explaining why.
- **Deck.Sounds list order is the source of truth.** Reorder does not change sound IDs, hotkeys, colors, categories, trim/fade settings, or file paths.
- External file-drop import (dragging audio files from File Explorer) is unaffected — it works in all views and filter states.

### Pad size

The **Pad Size** combo box appears in the toolbar when Grid View is active.

| Size | Dimensions |
|---|---|
| Small | 120 × 100 px |
| Medium | 160 × 130 px (default) |
| Large | 210 × 170 px |

The selected size is saved to `settings.json` and restored on restart.

### Compact Grid Mode

Click the **Compact** button in the toolbar (Grid View only) to toggle compact mode.

- **Compact on** — hides the category badge and favorite star; increases the sound name font size for maximum name visibility in a dense layout
- **Compact off** — full layout with category badge, favorite star, hotkey, and sound name

Compact mode is saved to `settings.json` and restored on restart.

### View persistence

The last selected view (List or Grid), pad size, and compact mode are all saved to `settings.json` and restored on restart. Old `settings.json` files without these fields default to List View, Medium pads, and compact off.

---

## Mini Mode / Floating Soundboard

Click the **Mini** button in the toolbar to open a compact floating soundboard window alongside the main app.

Mini Mode is designed for Discord and gaming use — keep it visible while the main window is minimised to the tray.

### What Mini Mode shows

Mini Mode displays every pad in the currently active deck as a compact 110 × 90 px card. Cards use the same pad color as Grid View. No search filtering or category filtering is applied — all sounds in the deck are always visible.

### Playback

- **Click a Mini pad** — plays the sound; click again while playing to stop it
- **Active state syncs both ways** — playing from Mini highlights the pad in Mini and the row/card in the main window; playing from the main window highlights the pad in Mini
- **Stop All** — click ⏹ Stop All in Mini Mode's footer, or use the main window's Stop All button or global hotkey; all highlights clear in both UIs simultaneously
- **Sound finishes naturally** — Mini pad deactivates automatically, matching the main window

### Deck and rename sync

Switching decks or renaming the active deck in the main window updates Mini Mode immediately. The header shows the active deck name and updates live.

### Window behavior

| Control | Behavior |
|---|---|
| **Drag the header** | Moves the Mini window freely |
| **📌 Pin button** | Toggles always-on-top; highlighted when active |
| **✕ Close button** | Hides Mini Mode — the app keeps running |
| **Resize edges** | Pads wrap to fill the window |
| **Reopen** | Click **Mini** in the toolbar again |

### Settings persistence

Mini Mode window size, position, and always-on-top state are saved to `settings.json` and restored on next open. If the saved position is off-screen (e.g. a secondary monitor was disconnected), the window is clamped back onto the visible screen.

### Architecture

MainWindow remains the single owner of all playback and audio state. Mini Mode is UI-only and does not create a second audio engine. All play, stop, and active-state changes go through MainWindow's existing `PlayLibraryItem`, `StopSoundById`, and `StopAllSounds` methods. Active state propagates via the `PlaybackStateChanged` event fired from `UpdateRowState`. Deck changes propagate via the `ActiveDeckChanged` event. Old `settings.json` files without Mini Mode fields load correctly — all new fields default to sensible values (`MiniAlwaysOnTop = true`, `MiniOpenOnStartup = false`, position = null).

---

## Recording and Instant Replay

Open the **Recording** tab to capture, preview, and prepare new soundboard clips.

### Instant Replay

1. Expand **Capture settings** and choose the output device playing your audio. Optionally enable **Include microphone** and select a microphone.
2. Choose a rolling buffer from **1 to 5 minutes**, then enable **Buffer system audio**.
3. Select **Last 15 seconds**, **Last 30 seconds**, **Last 60 seconds**, or **Entire buffer** and click **Save replay clip**. If the buffer is still filling, only the available audio is saved.
4. Find the clip in **Recent recordings**. It is saved locally, separately from your decks.

Pause the buffer to change devices, buffer length, or microphone settings. Global save/toggle hotkeys remain available under **Recording shortcuts**.

### Manual recording

Click **Start recording**, then **Stop and save**. Manual capture uses the same capture source and optional microphone. It runs independently of the replay buffer, preserves silent gaps, and saves automatically at **5 minutes**. Exiting the app finishes and saves an active manual recording before closing. Closing to the tray keeps it running.

### Recent recordings

- **Play / Pause** previews only through the monitor output, without sending the clip to the virtual output. A filled waveform, moving playhead, and elapsed/total timer show progress. Tap or drag the waveform to seek; pausing preserves your position. **Stop All** also stops previews.
- **Trim** opens the existing sound editor. Rename, cut, fade, or apply effects without modifying the original recording.
- **Add to soundboard** copies the recording and its edits into the active deck. Deleting that deck sound does not delete the original recording.
- **Delete** removes a recent recording and its saved audio after confirmation. Copies already added to decks are kept.
- Audio and history are stored in `%AppData%\SoundPad\Recordings`. Unadded recordings are not included in library ZIP backups; add them to a deck first.

Instant Replay and microphone capture default to OFF. Microphone audio is captured only when **Include microphone** is enabled and either the replay buffer or manual recording is running. Recordings remain local.

---

## Export as MP3

Right-click any sound in **List View** or **Grid View** and choose **Export as MP3…** to save an external MP3 file of that sound.

### What gets exported

Export renders the version you actually hear in SoundPad — not just a copy of the original file:

- **Block segments (v1.10+)** — only the kept blocks are included; removed blocks are skipped entirely
- **Trim Start / Trim End** — only the trimmed region is exported (for sounds without block data)
- **Audio Effects** — the shared effects pipeline and Speed are applied before the fade and volume stages
- **Fade In / Fade Out** — volume ramps are baked into the exported audio
- **Volume** — per-sound volume (including the perceptual power-2 curve) is applied

Even if the source file is already an MP3, SoundPad re-renders it through the edit pipeline so the exported file always reflects your edits.

### Export behavior

- A **Save As** dialog lets you choose the output file name and location.
- The default file name is the sound's display name, sanitised for Windows.
- Encoding uses the **Windows Media Foundation** built-in MP3 encoder (no external tools or bundled binaries required).
- Export bitrate: **192 kbps**.
- A safe temp-file flow is used: SoundPad encodes to a temporary file first, then replaces the final file only after a successful encode. If encoding fails, the temp file is deleted and the original final path is not touched.
- While an export is in progress, the **Export as MP3…** menu item for that sound is greyed out. It re-enables when the export finishes.
- Status bar shows **"Exporting MP3…"** while running and **"Exported MP3: filename.mp3"** on success.

### What is not affected

- The sound in the SoundPad library is **not modified**.
- No duplicate sound is added to the library.
- The original audio file on disk is **not modified**.

### Works for

- Any imported sound (MP3, WAV, OGG, FLAC, AAC, M4A)
- Instant Replay WAV clips saved from the Instant Replay feature

### Future

Export as WAV, batch export, and selectable bitrate are planned for a later version.

---

## Sound / Pad colors

Right-click any sound (in List View or Grid View) and choose **Color…** to open the Color Picker dialog.

### Color Picker dialog

| Control | Description |
|---|---|
| **Preset colors** | Click a swatch to select Default, Red, Orange, Yellow, Green, Blue, Purple, Pink, or Gray |
| **HEX input** | Type a 6-digit hex code like `#FFAA00` (the `#` prefix is optional) |
| **RGB sliders / inputs** | Drag or type R, G, B values from 0–255; the HEX box and preview swatch update live |
| **Live preview** | Swatch at the bottom of the dialog shows the selected color as you choose or type |
| **Apply** | Saves the color and closes the dialog; disabled until a valid color is chosen or entered |
| **Cancel / Escape** | Closes without changing the color |

**Preset color values:**

| Color | Hex |
|---|---|
| Default | — (removes color; row/pad returns to the standard background) |
| Red | `#E53935` |
| Orange | `#F4511E` |
| Yellow | `#F9AB00` |
| Green | `#0F9D58` |
| Blue | `#039BE5` |
| Purple | `#7B1FA2` |
| Pink | `#D81B60` |
| Gray | `#546E7A` |

**How colors appear:**
- **List View** — a 4 px vertical accent stripe on the left edge of the row. The active/playing highlight covers the row background but the stripe remains visible alongside it.
- **Grid View** — the color fills the pad card background. When the sound is active, the accent highlight replaces the color; the ▶ indicator makes the active state clear.

Colors are stored per sound as `PadColor` in `decks.json`. Old decks, settings files, and backup ZIPs without `PadColor` load correctly — missing values default to the standard appearance. Duplicating a sound copies its color. Backup export preserves colors; old backup imports without `PadColor` restore with default colors.

---

## Favorites and Recent sounds

**Favorites** — Click the star (☆) on any sound row to mark it as a favourite. Select **Favorites** in the category filter to see only starred sounds.

**Recent** — Select **Recent** in the category filter to see sounds played in the last 7 days, ordered by most recently played.

---

## Sound Library — Search, Tags, and Sort

### Search

A search box runs across the top of the Sound Library filter bar. Typing filters the library in real time — matching any of the sound's **name**, **category**, or **tags**. A **Clear** (×) button inside the search box resets it instantly.

Search works in both List View and Grid View.

### Tags

Every sound can carry a list of free-form tags. Assign tags via **Edit Sound** — the Tags field accepts a comma-separated list (e.g. `meme, voice, game`). Tags are trimmed and deduplicated case-insensitively on save.

Once any sound in the active deck has tags, a **Tag Filter** combo box appears in the filter bar. Select a tag to show only sounds that carry it; select **Any Tag** to remove the tag filter. The Tag Filter is hidden automatically when no sounds in the deck have tags.

- Tags are stored in `decks.json` and included in backup ZIPs.
- Old decks and backup ZIPs without tags load correctly — missing tags default to none.
- Duplicating a sound copies its tags. Editing the duplicate's tags does not affect the original.

### Sort

The **Sort** combo box in the filter bar controls the display order of sounds:

| Option | Order |
|---|---|
| **Manual order** (default) | The order sounds appear in the deck — drag rows or pads to reorder |
| **Name A–Z** | Alphabetical by display name |
| **Name Z–A** | Reverse alphabetical by display name |
| **Newest first** | By creation date, most recently added first |
| **Oldest first** | By creation date, oldest first |
| **Category** | Alphabetical by category, then by display name within each category |
| **Favorites first** | Starred sounds first, then alphabetical by display name |

The selected sort is saved to `settings.json` and restored on restart. Old `settings.json` files without this field default to Manual order.

**Manual order** is the only sort that allows drag-and-drop reorder. Any other sort order blocks drag reorder — the status bar explains why.

**Recent** overrides the sort box — it is always sorted by most recently played, and the Sort box is disabled while Recent is selected.

---

## Drag-and-drop import

Drag one or more audio files (MP3, WAV, OGG, FLAC, AAC, M4A) from File Explorer directly onto the Sound Library panel. SoundPad copies the files to its app-data folder and adds them to the library immediately — no dialog needed.

---

## Library backup import / export

**Export**: Settings tab → **Export Backup** → choose a save location. SoundPad creates a ZIP containing:
- `decks.json` — all decks and their sound metadata (v1.4+ format)
- `sounds.json` — flat list of all sounds across all decks (included for backward compatibility)
- `Sounds/` — all audio files

The next export suggests the same file, so your backup is replaced instead of piling up. The previous backup is only replaced after the new one is complete. SoundPad never makes backups by itself.

**Import**: Settings tab → **Import Backup** → select a `.zip` file.

- **New format (ZIP contains `decks.json`)** — decks are merged into your library by name. Sounds already in any deck (matched by ID) are skipped. New decks are created automatically. Hotkeys that conflict within the destination deck are cleared.
- **Old format (ZIP contains only `sounds.json`)** — sounds are added to the currently active deck. Sounds already in any deck (matched by ID) are skipped. Conflicting hotkeys are cleared.

Backup ZIPs are self-contained and portable — you can copy a library to another machine.

---

## Pro Sound Editor

Click **Edit** on any sound row (or right-click → Edit) to open the Pro Sound Editor.

Audio editing is **non-destructive** — the original audio file is never modified. All edits are stored in `decks.json` and preserved in library backups. Old sounds (no segment data) load and play exactly as before.

### Block timeline

The editor displays a compact CapCut-style block timeline. Each block represents a kept region of the original audio. Blocks are packed together with no gaps — this is the edited/played timeline. Removed blocks leave no visual hole; remaining blocks ripple left.

### Time ruler

A time ruler runs above the waveform canvas and shows absolute timestamps for the current view. The ruler automatically adjusts its tick spacing to match the current zoom level and scrolls in sync with the waveform so the position under the playhead is always readable.

### Tools

| Tool | Shortcut | What it does |
|---|---|---|
| **Select** | A | Click a block to select it; click the timeline to reposition the playhead |
| **Cut** | C | Click inside a block to split it into two at that point — no audio is removed |

### Cutting and removing blocks

1. Press **C** to switch to Cut mode.
2. Click anywhere inside a block — it splits into two adjacent blocks. No audio is deleted; both blocks remain in the timeline.
3. Press **A** to switch back to Select mode.
4. Click a block to select it (it highlights with a blue outline).
5. Click **Remove Block** (or press **Delete**) to delete the selected block. The remaining blocks ripple together with no visual gap.
6. Right-click any block to remove it directly.

Playback and Export as MP3 both join the remaining blocks seamlessly — removed regions are skipped automatically.

### Trimming block edges

In **Select** mode, hover near the left or right edge of any block. The cursor changes to a resize arrow. Drag to trim that block's boundary:

- **Left edge** → adjusts the block's `StartSeconds` (first block left edge also updates Trim Start)
- **Right edge** → adjusts the block's `EndSeconds` (last block right edge also updates Trim End)
- Minimum block duration: 20 ms

### Playhead

The white dashed vertical line marks the current preview start position.

- **Click the timeline** to jump the playhead to that position. A running preview continues from there.
- **Drag the white triangle handle** at the bottom of the canvas for precise positioning. A running preview pauses while dragging and continues on release.

### Snap cut to playhead

When **Snap cut to playhead** is checked (default: ON) and the Cut tool is active, moving the mouse within ~10 px of the playhead snaps the cut preview hairline to the playhead position (the hairline turns bright yellow). Clicking then splits the block exactly at the playhead. Turn Snap OFF to always cut at the exact mouse position.

### Undo / Redo

Every edit (cut, remove block, trim drag, paste, reorder, volume, fades, and effects) can be undone or redone:

- Click the **Undo** button in the editor toolbar, or press **Ctrl+Z**.
- Click the **Redo** button in the editor toolbar, or press **Ctrl+Y** / **Ctrl+Shift+Z**.

The undo/redo stacks are per-session and are not persisted after the dialog closes.

### Copy / Paste block

With a block selected in **Select** mode:

- Press **Ctrl+C** to copy the selected block.
- Press **Ctrl+V** to paste it as a new block appended to the end of the timeline.

Pasted blocks play and export in the same sequence as all other blocks. Paste is undoable.

### Block drag / reorder

In **Select** mode, drag any block horizontally to move it to a new position in the timeline. A visual placeholder shows the drop target.

- Reordering affects both playback and **Export as MP3** — audio is rendered in the reordered sequence.
- Reorder is undoable.

### Selected block info

When a block is selected, the editor toolbar shows the block's **start time**, **end time**, and **duration**. The display updates in real time as you trim block edges or reorder blocks.

### Zoom

The **Zoom** slider scales the timeline from 1× to 10×. When zoomed, the timeline scrolls horizontally. All coordinate mapping stays correct under any zoom level.

### Fade In / Fade Out

Fade In and Fade Out are applied to the full joined output:

- **Fade In** ramps from silence at the very start of the first block.
- **Fade Out** ramps to silence at the very end of the last block.
- Fades are applied identically during Preview, library playback, and Export as MP3.

### Preview

Click **Play Preview** (or press **Spacebar**) to hear all kept blocks joined together, with fades applied, starting from the playhead position. Press **Spacebar** again (or click **Pause Preview**) to pause; playing again continues from the same position. **Back to Start** returns the playhead to the beginning, and a preview that has reached the end starts over. Plays through the Monitor Output device.

### Backward compatibility

- Sounds edited before v1.10 (trim/fade only, no block data) load and play correctly without any migration.
- `decks.json` files without the `Segments` field deserialize to a single full-range block — identical playback to before.
- Library backup ZIPs preserve segment data; old backups without segments import cleanly with default (full-range) behaviour.

---

## Audio Effects

Click **Edit** on a sound, or select a clip in the **Sound Editor** tab. The shared **Effects** dropdown exposes the same controls in both places. Speed is a separate, always-visible control.

### Available effects

| Effect | Description |
|---|---|
| **Reverse** | Plays the audio backwards. Stereo L/R pairing is preserved correctly. |
| **Normalize** | Boosts (or reduces) volume so the loudest peak reaches 0 dB. Useful for quiet recordings. |
| **Pitch shift** | Changes pitch by −12 to +12 semitones while preserving duration. |
| **Echo / delay** | Four decaying repeats, 250 ms apart, with a one-second tail. |
| **Reverb** | Room ambience with a 1.5-second decay tail. |
| **Radio / telephone** | Blends in a speech-band filter. |
| **Distortion** | Adds soft-clipped crunch and grit. |
| **8D** | Moves the sound in circles around your head. Set the strength and the time per turn (2–20 seconds). Use headphones; add Reverb for a bigger space. Voice chat apps may turn your microphone into mono, which removes the movement for other people. |
| **Playback Speed** | Adjusts speed from 0.5× (half speed) to 2.0× (double speed). Pitch shifts with speed — slower sounds lower, faster sounds higher (vinyl-style). |

### How effects work

- Effects are **non-destructive** — the original audio file is never modified.
- Effects are applied in order: extract block segments → reverse → normalize → speed → pitch shift → radio filter → distortion → echo → reverb → 8D.
- The result is cached after the first render; replaying a sound with effects is instant.
- The cache is invalidated automatically when you edit and save the sound.
- Effects **stack** with all other edits: trim, block segments, fade in/out, and per-sound volume all apply on top of the effects output.
- **Reset Effects** disables effects while preserving Speed. Speed has its own Reset button that restores 1.0×.

### Persistence and portability

- Effect settings are saved in `decks.json` per sound and preserved across restarts.
- **Backup export** includes effect settings; importing a backup restores them.
- **Duplicate** copies the source sound's effect settings to the duplicate.

### Editor preview

While the Sound Editor is open, clicking **Play Preview** renders effects using the current (unsaved) control values — so you can hear exactly what the saved result will sound like before clicking Save.

### Export as MP3

**Export as MP3** applies the same effects pipeline, so the exported file matches what you hear in SoundPad.

### Vinyl-style pitch note

Speed change uses a resampling approach: playing at 2× speed also raises pitch by one octave; 0.5× lowers it by one octave. True pitch-shifting without speed change is planned for a future release.

---

## Sound Editor workspace

Open the **Sound Editor** tab, or right-click a sound and choose **Create Mix…** to open the tab with that sound on a track. The comic-themed workspace keeps its timeline, track controls, selected-clip inspector, transport, and save actions together. Add sources from your library or use **Import audio** to copy external audio into the project. **Save to soundboard** renders a new WAV sound into the deck selected when Save was clicked; the editable mix stays open. **Export WAV** saves an external audio file.

The editor supports up to 8 tracks and automatically saves its local draft (including source references, clip positions, cuts, fades, volumes, zoom, and playhead) to `%AppData%\SoundPad\Editor\draft.json`. Switching tabs or decks preserves your workspace. This draft is separate from library ZIP backups. **New mix** starts a fresh timeline and first offers to save unsaved changes as a project; Undo can restore the previous tracks. Global Stop All also stops the editor preview.

### Projects

**Save project** (**Ctrl+Shift+S**) keeps the editable mix under its name. **Projects** lists your saved mixes so you can open or delete them. Projects are only saved when you ask, in `%AppData%\SoundPad\Editor\Projects`, and saving again under the same name replaces the earlier version. They store the arrangement and refer to your sound files; they are not part of library ZIP backups. SoundPad keeps an audio file that a saved project still needs when you remove its sound from the library.

### Tracks and clips

The composer timeline is a multi-track canvas (up to 8 tracks). Each clip on the timeline references a sound from your library and can be positioned, trimmed, cut, and configured independently.

- **Add Sound** — opens a picker to add a sound from your library. It can be added to the selected track (at the playhead) or as a new track.
- **Drag clips** — drag a clip body to move it left/right within its track or up/down to a different track. Clips on the source track are automatically cleaned up when it becomes empty.
- **Trim handles** — hover near a clip's left or right edge; the cursor changes to a resize arrow. Drag to trim the clip's start or end point. Toggle handles on/off with the **Trim Handles** checkbox.

- **Mute and solo** — **M** silences a track and **S** plays only that track (or several soloed tracks). Preview, Save, and Export all follow these switches.
- **Several clips** — drag a box over empty space, **Ctrl+click** clips, or press **Ctrl+A**. Drag one of them to move them together along the timeline. Copy, Paste, Duplicate, and Delete also work on all of them.

### Tools

| Tool | Shortcut | What it does |
|---|---|---|
| **Select** | A | Click a clip to select it; click empty space to deselect |
| **Cut** | C | Click inside a clip to split it in two at that point |
| **Ripple** | R | Drag a clip and all clips after it on the same track shift together |

### Cut / Split

Press **C**, then click inside any clip to split it at that position. The left half retains the original clip's fade-in; the right half retains the fade-out. No audio is removed — cut alone just divides the clip.

**Delete Left** / **Delete Right** in the toolbar trim the selected clip to everything after or before the current playhead position.

### Clip settings

Select any clip and use the **Clip Settings** panel on the right side of the editor:

- **Volume** — 0–200 % slider with live label
- **Fade In / Fade Out** — drag the round handles at the top of the selected clip, or type seconds. A fade can cover up to half the clip
- **Apply** — commits volume and fade changes with undo support
- **Audio Settings…** — opens a detailed dialog with dB nudge buttons (+1/−1/+3/−3 dB) and fade presets (0.1 s, 0.25 s, 0.5 s)

Pasted, duplicated, and added clips use the next free space on their track, so they never cover another clip.

Per-track volume sliders appear in the left label panel and are also undoable.

### Snap guides

When **Snap** is checked, both ends of a clip, cut positions, and loop marks snap to the nearest clip edge or the playhead within 12 pixels. The snap zone is pixel-based, so it stays consistent at any zoom level.

### Zoom and navigation

Use **+** / **−** / **Fit** to zoom the timeline. **Fit** shows the whole mix, even a long one. The ruler and track canvas scroll in sync. Click or drag on the ruler to jump the playhead to that position. A running preview pauses while you hold it and continues where you let go.

### Waveform preview

Each clip renders a peak waveform in the background the first time it appears. Waveforms update automatically and follow the clip's speed, reverse, and normalize settings, as well as cuts already saved on the sound.

### Undo / Redo

Every edit (add, move, trim, cut, split, delete, volume, fade, track volume, mute, solo) is undoable:

- **Ctrl+Z** — Undo
- **Ctrl+Y** — Redo

### Preview

Click **Preview** (or press **Space**) to render the current mix from the playhead position through the Monitor Output device. Click **Stop** (or press **Space** again) to stop. Playing an unchanged mix again starts at once.

Turn on **Loop** (or press **L**) to repeat a part. **Shift+drag** on the ruler marks the part, and **Shift+click** removes the mark. Without a mark, Loop repeats the selected clips, or the whole mix if nothing is selected. The view follows the playhead during a preview unless you scroll away.

Mixes can be up to 10 minutes long. If a mix is too loud, the whole mix is turned down to avoid distortion, and the editor tells you by how much.

### Save to Library

Click **Save to Library** to render the full mix to a WAV file and add it to the active deck as a new sound. The name comes from the **Name** field in the toolbar. The saved sound can be played, edited, hotkeyed, and exported like any other library item.

---

## Category Manager

Click the **Categories** button in the toolbar to open the Category Manager.

- **Create** — add a new empty category. Useful to set one up before you have sounds for it.
- **Rename** — rename any category; all sounds in that category update automatically.
- **Delete** — delete a category. If it contains sounds, choose which remaining category to move them to. Empty categories are removed immediately.

The virtual categories **All**, **Favorites**, and **Recent** cannot be created, renamed, or deleted.

---

## Sound row context menu

Right-click any sound row (List View) or pad card (Grid View) for quick actions:

| Action | Description |
|---|---|
| **Edit** | Opens the Sound Editor for that sound |
| **Favourite / Unfavourite** | Toggles the favourite star |
| **Duplicate** | Creates a copy with the same audio file, trim/fade, volume, effects and Speed, color, and tags — no hotkey assigned |
| **Color…** | Opens the Color Picker dialog — choose a preset, enter a custom HEX or adjust RGB sliders, preview live, then Apply; Default removes the color |
| **Reveal in Folder** | Opens File Explorer with the source audio file selected |
| **Remove** | Removes the sound from the library; the audio file is not deleted |

---

## Play modes

Right-click a sound → **Play Mode**, or choose it under **Edit → Play mode**. The mode applies to hotkeys, list rows, pads, and Mini Mode.

| Mode | Behaviour |
|---|---|
| **Play once** (default) | Plays to the end; pressing again follows the global Playback Mode |
| **Loop until stopped** | Repeats, including its fades, until you press it again or use Stop All |
| **Hold to play** | Plays while the hotkey or mouse button is held and stops on release |
| **Press again to stop** | Plays once; pressing again stops it early |

Play modes are saved per sound and included in duplicates and backups.

---

## Master volumes and device changes

**Settings tab → Audio Routing** has a volume for each output:

- **What you hear** — all sounds and previews on the Monitor Output.
- **What others hear** — all sounds on the Virtual Output. The microphone keeps its own volume.

If a device is unplugged while SoundPad is running:

- **Monitor Output** moves to the default output, and playing sounds continue there.
- **Virtual Output** turns off. It never falls back to your speakers, because that could play your microphone out loud.
- **Microphone** passthrough stops. SoundPad does not switch to a different microphone by itself.

SoundPad switches back to your chosen devices when they return. Windows notifies it about device changes, so nothing runs in the background to check for them. Instant Replay capture devices are not reconnected automatically.

---

## Voice: push-to-talk and ducking

**Settings tab → Voice**

- **Auto push-to-talk** holds your talk key while a sound plays on the Virtual Output, and releases it shortly after you stop hearing the last sound. Silence at the end of a file does not hold the key. Choose the key with **Set talk key**; side mouse buttons work too. Ctrl, Alt, Shift, and Win are not offered because they would interfere with SoundPad's shortcuts.
  - The key press is simulated. Some games' anti-cheat may not allow that, so check your game's rules before using it.
  - The active window also receives the key, so a letter key can type one character in a chat box. A side mouse button or an unused key such as F13 avoids this.
  - Windows does not pass simulated keys to games running as administrator unless SoundPad also runs as administrator.
- **Lower sounds while I talk** reduces sounds on both outputs while your microphone picks up your voice. It uses the audio that microphone passthrough already captures, so passthrough must be on.

---

## Even loudness

**Settings tab → Sound Playback → Even loudness** measures how loud each sound feels (ITU-R BS.1770) and adjusts its playback to a common level. Each sound is measured once, on a low-priority background thread, and the result is saved. Quiet sounds are raised only as far as their peaks allow. Your files and volume settings are not changed.

---

## Now playing and random sound

While a sound plays, the footer shows its name and position with **Pause**, a seek bar, and **Stop**. When several sounds overlap, it controls the newest one. It is not redrawn while SoundPad is minimized or in the tray.

**Random** plays one of the sounds the current category, tag, and search show. Set a global hotkey for it under **Settings → Global Shortcuts**.

---

## MIDI controllers

1. Turn on **Settings tab → MIDI Controller** and choose your controller.
2. Right-click a sound → **MIDI Pad → Assign…**, then press a pad or key.

Pads follow each sound's play mode, including **Hold to play**, and are ignored while the soundboard is locked. If you plug in a controller later, open the controller list to find it.

---

## Active sound controls

While a sound is playing, its row highlights with an accent-coloured background and the Play button becomes a **Stop** button. Click it to stop that sound individually without affecting anything else playing.

The **Stop All** button (and its global hotkey) stops every active sound at once.

---

## Playback mode

**Settings tab → Behavior → Playback Mode**

| Mode | Behaviour |
|---|---|
| **Mix** (default) | Every Play adds a new sound to the mix — multiple sounds can play at once |
| **Interrupt previous** | Starting a new sound automatically stops the previous one |

The chosen mode persists across restarts.

---

## Audio Performance Presets

**Settings tab → Audio Performance**

| Preset | Buffer | When to use |
|---|---|---|
| **Stable** | 300 ms | Most reliable; use if you hear drop-outs on older hardware |
| **Balanced** | 100 ms | Recommended for most systems (default) |
| **Low Latency** | 60 ms | Fastest response; may crackle on slower machines |

Changing the preset recreates the audio engines and stops any playing sounds. Your mic passthrough is automatically restarted after the change.

---

## In-app updater

**Settings tab → Updates**

- **Check for Updates** — queries the GitHub Releases API immediately. If a newer version is available, an update panel appears below the Updates card.
- **Automatic check on startup** — when enabled, runs silently once per 24 hours at startup. Disabled by default; no network requests are made unless you opt in. Automatic checks only notify — they never download anything automatically.

### Update available panel

When an update is detected, a panel shows the version number, release title, and a truncated release notes excerpt. The panel offers three actions:

| Button | What it does |
|---|---|
| **Download & Install** | Downloads the installer to a safe temp path and prompts you before launching it |
| **Open Release Page** | Opens the GitHub release in your browser — always available as a fallback |
| **Later** | Dismisses the panel for this session |

### Download & Install

- The installer (`SoundPad-Setup-*.exe`) is downloaded from the official GitHub release asset, streamed in chunks with a live progress bar.
- The download is saved to `%TEMP%\SoundPad\Updates\` — never to the application directory or next to the running executable.
- You can cancel the download at any time with the **Cancel** button.
- The download must match the SHA256 checksum published with the release. If it does not match, or the release has no checksum, the file is deleted and never run.
- After a verified download, SoundPad asks: **"Install now?"** You must confirm before anything happens.
- If you click **Yes**, SoundPad launches the installer and closes itself. The installer runs normally and may trigger a Windows SmartScreen prompt (per-user install, no UAC required).
- If you click **No**, the download is kept and you can start again without re-downloading.
- If the installer cannot be launched, SoundPad stays open, shows an error with the file path, and keeps the **Open Release Page** button available.
- If the release has no matching installer asset, the **Download & Install** button is hidden and a message directs you to **Open Release Page** instead.

> **SoundPad never overwrites its own running executable.** The installer is a separate process that replaces the files after SoundPad exits normally.

---

## Custom hotkeys

1. In the **Sound Library** tab, click the hotkey badge on any sound row (e.g. `Ctrl+Alt+1`).
2. The **Hotkey Capture** dialog opens. Press the key combination you want.
3. Click **Save**. The hotkey is registered globally immediately.
4. To clear a hotkey, open the same dialog and click **Clear**.

The **Stop All Sounds** hotkey is set separately in the **Settings** tab.

---

## Tray behaviour

| Setting | Behaviour |
|---|---|
| **Minimize to Tray** off | Window minimises normally to the taskbar |
| **Minimize to Tray** on | Window hides to the tray; hotkeys keep working |
| **Close to Tray** off | Clicking ✕ exits the app |
| **Close to Tray** on | Clicking ✕ hides to the tray; hotkeys keep working |

Right-click the tray icon for **Show SoundPad**, **Stop All Sounds**, and **Exit**.

---

## Start with Windows

Toggle **Start with Windows** in the Settings tab.  
SoundPad adds or removes an entry in  
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`  
so it launches automatically when you log in — no admin rights needed.

---

## App data location

All user data (sound library, settings, imported audio files) is stored in:

```
%AppData%\SoundPad\
```

Typically: `C:\Users\<you>\AppData\Roaming\SoundPad\`

This folder is **not** touched by the installer or uninstaller, so your library survives uninstall + reinstall.

Key files written here:

| File / Folder | Contents |
|---|---|
| `decks.json` | All decks, sounds, categories, and hotkeys (v1.4+) |
| `settings.json` | Device selection, toggles, window position, active deck |
| `Sounds/` | Audio files imported into the library |
| `Logs/` | Rolling daily log files (see Performance and stability below) |

A `startup.log` file in this folder records app startup events and is overwritten on each launch — useful for diagnosing startup crashes.

---

## Performance and stability

### Rolling daily logs

SoundPad writes a dated log file to `%AppData%\SoundPad\Logs\soundpad-YYYY-MM-DD.log` on every run. The last 10 days of logs are kept; older files are pruned automatically on startup. Logs record the session header (version, OS, .NET runtime, machine name), device creation, playback and export errors, backup import/export results, and any unhandled exceptions.

The `startup.log` in `%AppData%\SoundPad\` is a separate file that captures very early startup events (before the rolling logger is ready) and is overwritten on each launch.

### Diagnostics card

**Settings tab → Diagnostics** provides two quick actions:

| Button | What it does |
|---|---|
| **Open Logs Folder** | Opens `%AppData%\SoundPad\Logs\` in File Explorer |
| **Export Diagnostics** | Saves a plain-text snapshot of the current session to your Desktop, including app version, OS version, selected audio devices (Monitor, Virtual, Mic), Instant Replay state, deck and sound counts, cache counts, and the last 50 log lines |

The diagnostics snapshot never includes sound file paths or sound display names — only counts and device names.

### Large file guard

Audio files larger than 200 MB are rejected when added to the library. A clear error message is shown in the status bar. This prevents accidental OOM crashes from loading multi-hour recordings into RAM.

### Save safety

Deck data (`decks.json`) and settings (`settings.json`) are now written through safe wrappers that catch IO errors and log them instead of crashing. Volume slider changes are debounced — the file is written once 500 ms after you stop dragging, not on every tick.

### Search debounce

Typing in the search box is debounced at 150 ms for better responsiveness on large libraries. Clearing the search box applies immediately (no debounce delay).

### Shutdown safety

Instant Replay capture is disposed on a background thread at app exit to avoid a potential STA-thread deadlock on Windows audio capture APIs.

### No audio behavior changes

v1.15.0 contains no intentional changes to audio routing, playback, or effect rendering. All features from v1.14.0 and earlier are preserved.

---

## Uninstalling

**Via Settings:** Settings → Apps → Installed apps → SoundPad → Uninstall.  
**Via Control Panel:** Control Panel → Programs → Uninstall a program → SoundPad.

The uninstaller removes the application files. Your sound library and settings in  
`%AppData%\SoundPad` are kept. Delete that folder manually if you want a clean slate.

---

## Building from source

Requirements: .NET 10 SDK, Windows 10/11.

```powershell
# Run from the repo root
dotnet build SoundPad.App/SoundPad.App.csproj

# Publish a self-contained single-file exe
.\scripts\publish-release.ps1

# Publish + build the Inno Setup installer (requires Inno Setup 6 or 7)
.\scripts\build-installer.ps1
```

---

## Code signing

SoundPad is currently **unsigned**. Windows SmartScreen will warn the first time users run  
the installer or exe. Code signing with an EV certificate is a planned future step and will  
eliminate the SmartScreen prompt entirely.
