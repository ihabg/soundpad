using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using SoundPad.App.Models;
using SoundPad.App.Services;

// Verified updates, safe backups and saved play modes.
internal static class SafetyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Updates(check, directory);
            Backups(check, directory);
            Hotkeys(check);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void Updates(Action<bool, string> check, string directory)
    {
        const string Name = "SoundPad-Setup-9.0.0.exe";
        string Asset(string n) => $$"""{"name":"{{n}}","browser_download_url":"https://test/{{n}}"}""";
        string Release(params string[] names) => $$"""{"tag_name":"v9.0.0","assets":[{{string.Join(",", names.Select(Asset))}}]}""";
        var release = UpdateCheckService.ParseRelease(Release("release-manifest.json", Name + ".sha256", Name), "1.19.0");
        check(release is { Status: UpdateStatus.UpdateAvailable, InstallerAssetUrl: "https://test/" + Name, InstallerChecksumUrl: "https://test/" + Name + ".sha256" },
            "Update check finds the installer together with its checksum");

        byte[] installer = RandomNumberGenerator.GetBytes(300_000);
        string hash = Convert.ToHexString(SHA256.HashData(installer));
        string Download(string checksum, string? checksumUrl = "https://test/sum")
        {
            using var http = new HttpClient(new FakeServer(url => url.EndsWith("sum") ? new StringContent(checksum) : new ByteArrayContent(installer)));
            return UpdateDownloadService.DownloadAsync(http, directory, "https://test/file", checksumUrl, Name, null, default).GetAwaiter().GetResult();
        }
        bool Refuses(string checksum, string? url = "https://test/sum")
        {
            try { Download(checksum, url); return false; }
            catch (InvalidDataException) { return Directory.GetFiles(directory).Length == 0; }
        }
        check(Refuses($"{new string('0', 64)}  {Name}"), "An installer that does not match its checksum is deleted and refused");
        check(Refuses("not a hash") && Refuses($"{hash}  Other.exe") && Refuses("", null), "Missing, damaged, or mismatched checksums are refused");
        string path = Download($"\uFEFF{hash}  {Name}\r\n");
        check(File.ReadAllBytes(path).SequenceEqual(installer), "A verified installer is kept unchanged");
        File.Delete(path);
    }

    private static void Backups(Action<bool, string> check, string directory)
    {
        string audio = Path.Combine(directory, "tone.wav"), zip = Path.Combine(directory, "SoundPad-Backup.zip");
        File.WriteAllBytes(audio, RandomNumberGenerator.GetBytes(2000));
        var deck = new Deck { Sounds = [new SoundItem { DisplayName = "Tone", FilePath = audio, PlayMode = PlayMode.Loop }] };
        LibraryBackupService.Export([deck], zip);
        LibraryBackupService.Export([deck], zip);
        check(Directory.GetFiles(directory).Length == 2, "Exporting to the same file replaces the backup and leaves nothing behind");
        using (var archive = ZipFile.OpenRead(zip))
        using (var reader = new StreamReader(archive.GetEntry("decks.json")!.Open()))
            check(JsonSerializer.Deserialize<List<Deck>>(reader.ReadToEnd())![0].Sounds[0].PlayMode == PlayMode.Loop, "Backups keep each sound's play mode");
        byte[] previous = File.ReadAllBytes(zip);
        bool failed = false;
        using (new FileStream(audio, FileMode.Open, FileAccess.Read, FileShare.None))
            try { LibraryBackupService.Export([deck], zip); } catch (IOException) { failed = true; }
        check(failed && File.ReadAllBytes(zip).SequenceEqual(previous) && Directory.GetFiles(directory).Length == 2,
            "A failed export keeps the previous backup intact");
    }

    private static void Hotkeys(Action<bool, string> check)
    {
        var manager = new FakeHotkeyManager();
        HotkeyBinding Key(uint key) => new() { Modifiers = 6, Key = key };
        new HotkeyService(manager).ReregisterAll([new SoundItem { Hotkey = Key(49) }, new SoundItem { Hotkey = Key(50), PlayMode = PlayMode.Toggle }], null);
        check(manager.Registered.Values.Single(v => v.Key == 50).Modifiers == (6 | 0x4000) && manager.Registered.Values.Single(v => v.Key == 49).Modifiers == 6,
            "Holding the key of a toggled sound does not switch it on and off");
        manager = new FakeHotkeyManager();
        var service = new HotkeyService(manager); int random = 0; service.RandomSoundTriggered += () => random++;
        service.ReregisterAll([], null, randomSoundHotkey: Key(51));
        manager.Raise(manager.Registered.Single(r => r.Value.Key == 51).Key);
        service.ReregisterAll([], null, locked: true, randomSoundHotkey: Key(51));
        check(random == 1 && manager.Registered.Count == 0, "The random sound shortcut works and is released by the soundboard lock");
        check(JsonSerializer.Deserialize<SoundItem>("{}")!.PlayMode == PlayMode.Once, "Existing sounds without a play mode still play once");
    }

    private sealed class FakeServer(Func<string, HttpContent> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = respond(request.RequestUri!.ToString()) });
    }
}
