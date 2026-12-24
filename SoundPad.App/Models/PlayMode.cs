namespace SoundPad.App.Models;

// Stored as a number in decks.json, so the values must not change.
public enum PlayMode
{
    Once   = 0,
    Loop   = 1, // repeats until pressed again or stopped
    Hold   = 2, // plays while the key or mouse button is held
    Toggle = 3  // plays once; pressing again stops it
}

public static class PlayModes
{
    public static readonly (PlayMode Mode, string Label)[] All =
    [
        (PlayMode.Once,   "Play once"),
        (PlayMode.Loop,   "Loop until stopped"),
        (PlayMode.Hold,   "Hold to play"),
        (PlayMode.Toggle, "Press again to stop"),
    ];

    public static string Label(PlayMode mode)
        => All.FirstOrDefault(m => m.Mode == mode).Label ?? All[0].Label;
}
