namespace SoundPad.App.Audio;



public sealed class MixTrack
{
    public Guid          Id     { get; set; } = Guid.NewGuid();
    public string        Label  { get; set; } = "";

    
    public float         Volume { get; set; } = 1.0f;

    public bool          Muted  { get; set; }
    public bool          Solo   { get; set; }

    public List<MixClip> Clips  { get; set; } = new();

    // A solo track silences all tracks that are not solo. Mute always wins.
    public static bool IsAudible(MixTrack track, IEnumerable<MixTrack> all)
        => !track.Muted && (track.Solo || !all.Any(t => t.Solo));
}
