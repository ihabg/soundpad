using System.IO;
using System.Text.Json;
using SoundPad.App.Models;

namespace SoundPad.App.Services;

internal static class SoundEditorProjectService
{
    internal static string DraftPath => Path.Combine(AppPaths.AppDataDir, "Editor", "draft.json");

    internal static string ProjectsDirectory(string draftPath) => Path.Combine(Path.GetDirectoryName(draftPath)!, "Projects");

    internal static List<FileInfo> List(string directory) => Directory.Exists(directory)
        ? new DirectoryInfo(directory).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).ToList() : [];

    internal static string FileNameFor(string projectName)
    {
        string name = string.Concat(projectName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
        if (name.Length > 80) name = name[..80].TrimEnd(' ', '.');
        // Windows reserves some names, for example "con", whatever the extension is.
        if (name.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(name, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            name = "_" + name;
        return name + ".json";
    }

    // Whether the draft or a saved project needs this audio file.
    internal static bool UsesSourceFile(string audioPath, string? draftPath = null)
    {
        draftPath ??= DraftPath;
        string full = Path.GetFullPath(audioPath);
        foreach (string path in List(ProjectsDirectory(draftPath)).Select(f => f.FullName).Prepend(draftPath))
        {
            try
            {
                if (Load(path)?.Sources.Any(s => string.Equals(Path.GetFullPath(s.FilePath), full, StringComparison.OrdinalIgnoreCase)) == true)
                    return true;
            }
            catch (Exception ex) { AppLogger.Error("SoundEditor", $"Could not read {Path.GetFileName(path)}", ex); }
        }
        return false;
    }

    internal static SoundEditorProject? Load(string? path = null)
    {
        path ??= DraftPath;
        if (!File.Exists(path)) return null;
        var project = JsonSerializer.Deserialize<SoundEditorProject>(File.ReadAllText(path))
            ?? throw new InvalidDataException("The editor draft is empty.");
        if (project.Tracks is null || project.Sources is null || project.Tracks.Count > 8)
            throw new InvalidDataException("The editor draft has invalid tracks or sources.");
        if (project.Tracks.Any(t => t is null || t.Clips is null || !float.IsFinite(t.Volume)
            || t.Clips.Any(c => c is null || !double.IsFinite(c.StartOffsetSeconds) || c.StartOffsetSeconds < 0
                || !float.IsFinite(c.Volume) || !double.IsFinite(c.FadeInSeconds) || !double.IsFinite(c.FadeOutSeconds))))
            throw new InvalidDataException("The editor draft contains invalid clip values.");
        return project;
    }

    internal static void Save(SoundEditorProject project, string? path = null)
    {
        path ??= DraftPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(project, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }
}
