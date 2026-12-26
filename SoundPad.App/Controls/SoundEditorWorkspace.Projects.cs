using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SoundPad.App.Models;
using SoundPad.App.Services;

namespace SoundPad.App.Controls;

// Saved, named mixes. The draft stays what it was: a copy of the open mix that survives a restart.
public partial class SoundEditorWorkspace
{
    private string? _projectFile;          // File name of the saved project that is open, if any.
    private string  _savedProjectKey = ""; // Its contents when last saved, to notice changes.

    internal Func<string, MessageBoxButton, MessageBoxResult>? Ask { get; set; }

    private string ProjectsDirectory => SoundEditorProjectService.ProjectsDirectory(_draftPath);

    private MessageBoxResult AskUser(string question, MessageBoxButton buttons) => Ask is not null ? Ask(question, buttons)
        : MessageBox.Show(Window.GetWindow(this)!, question, "Sound Editor", buttons, MessageBoxImage.Question);

    private SoundEditorProject CaptureProject() => new()
    {
        Name = MixNameBox.Text,
        Tracks = DeepCopyTracks(), Sources = BuildSoundItemMap().Values.ToList(),
        Zoom = _pixelsPerSecond, PlayheadSeconds = _playheadSeconds
    };

    private static string ProjectKey(SoundEditorProject project) => project.Name.Trim() + "|" + JsonSerializer.Serialize(project.Tracks);

    private void RestoreSavedKey()
    {
        if (_projectFile is null) return;
        try
        {
            if (SoundEditorProjectService.Load(Path.Combine(ProjectsDirectory, _projectFile)) is { } saved) _savedProjectKey = ProjectKey(saved);
            else _projectFile = null;
        }
        catch (Exception ex)
        {
            _projectFile = null;
            AppLogger.Error("SoundEditor", "Could not read the saved project", ex);
        }
    }

    private bool SaveProject()
    {
        if (IsSaving) return false;
        if (!HasClips()) { StatusText.Text = "Add at least one clip before saving a project."; return false; }
        string name = MixNameBox.Text.Trim();
        if (name.Length == 0) { StatusText.Text = "Give your mix a name first."; MixNameBox.Focus(); return false; }
        string file = SoundEditorProjectService.FileNameFor(name);
        string path = Path.Combine(ProjectsDirectory, file);
        if (!string.Equals(file, _projectFile, StringComparison.OrdinalIgnoreCase) && File.Exists(path)
            && AskUser($"You already have a project named '{name}'. Replace it?", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return false;
        try
        {
            var project = CaptureProject();
            SoundEditorProjectService.Save(project, path);
            _projectFile     = file;
            _savedProjectKey = ProjectKey(project);
            FlushDraft();
            StatusText.Text = $"Project '{name}' saved. Open it again from Projects.";
            return true;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not save the project: {ex.Message}";
            AppLogger.Error("SoundEditor", "Project save failed", ex);
            return false;
        }
    }

    // Offers to save before the open mix is replaced. False means stay here.
    private bool ConfirmLeavingMix()
    {
        if (!HasClips() || ProjectKey(CaptureProject()) == _savedProjectKey) return true;
        string name = MixNameBox.Text.Trim();
        return AskUser($"Save '{(name.Length == 0 ? "Untitled Mix" : name)}' as a project first?", MessageBoxButton.YesNoCancel) switch
        {
            MessageBoxResult.Yes => SaveProject(),
            MessageBoxResult.No  => true,
            _                    => false
        };
    }

    private async Task OpenProject(string path)
    {
        if (IsSaving || !ConfirmLeavingMix()) return;
        StopAll();
        _importing = true;
        StatusText.Text = "Opening project…";
        try
        {
            var project = await Task.Run(() => SoundEditorProjectService.Load(path)) ?? throw new FileNotFoundException("The project file is missing.");
            var missing = project.Sources.Where(s => !_cachedSounds.ContainsKey(s.Id)).ToList();
            var decoded = await Task.Run(() => Decode(missing.Where(s => File.Exists(s.FilePath)).ToList()));
            if (_disposed) return;
            foreach (var (id, sound) in decoded) _cachedSounds[id] = sound;
            _undoStack.Clear();
            _redoStack.Clear();
            UpdateUndoRedoButtons();
            ReleasePreview();
            ClearLoop();
            _selectedClipId     = Guid.Empty;
            _selectedTrackIndex = project.Tracks.Count - 1;
            ApplyProject(project);
            _projectFile     = Path.GetFileName(path);
            _savedProjectKey = ProjectKey(project);
            ProjectsOverlay.Visibility = Visibility.Collapsed;
            RebuildTimeline();
            StatusText.Text = $"Opened '{project.Name}'.";
            if (_tracks.Any(t => t.Clips.Any(c => !_cachedSounds.ContainsKey(c.SoundItemId)))) AllSourcesAvailable();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not open the project: {ex.Message}";
            AppLogger.Error("SoundEditor", "Project open failed", ex);
        }
        finally { _importing = false; SaveFinished?.Invoke(); }
    }

    private void RefreshProjects()
    {
        ProjectsList.Items.Clear();
        foreach (var file in SoundEditorProjectService.List(ProjectsDirectory))
            ProjectsList.Items.Add(new ListBoxItem
            {
                Content = $"{Path.GetFileNameWithoutExtension(file.Name)}  —  {file.LastWriteTime:g}"
                    + (string.Equals(file.Name, _projectFile, StringComparison.OrdinalIgnoreCase) ? "  (open)" : ""),
                Tag = file.FullName
            });
        bool any = ProjectsList.Items.Count > 0;
        ProjectsEmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ProjectsList.Visibility      = any ? Visibility.Visible : Visibility.Collapsed;
        ProjectsList.SelectedIndex   = any ? 0 : -1;
        ProjectsList_SelectionChanged(this, null);
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject();

    private void Projects_Click(object sender, RoutedEventArgs e)
    {
        if (IsSaving) return;
        RefreshProjects();
        ProjectsOverlay.Visibility = Visibility.Visible;
        ProjectsList.Focus();
    }

    private void ProjectsClose_Click(object sender, RoutedEventArgs e) => ProjectsOverlay.Visibility = Visibility.Collapsed;

    private void ProjectsList_SelectionChanged(object sender, SelectionChangedEventArgs? e)
        => ProjectOpenButton.IsEnabled = ProjectDeleteButton.IsEnabled = ProjectsList.SelectedItem is not null;

    private async void ProjectOpen_Click(object sender, RoutedEventArgs e)
    {
        if (ProjectsList.SelectedItem is ListBoxItem { Tag: string path }) await OpenProject(path);
    }

    private void ProjectDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ProjectsList.SelectedItem is not ListBoxItem { Tag: string path }) return;
        string name = Path.GetFileNameWithoutExtension(path);
        if (AskUser($"Delete the project '{name}'? Your sounds and saved mixes stay.", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            if (string.Equals(Path.GetFileName(path), _projectFile, StringComparison.OrdinalIgnoreCase)) { _projectFile = null; _savedProjectKey = ""; }
            StatusText.Text = $"Project '{name}' moved to the Recycle Bin.";
        }
        catch (Exception ex) { StatusText.Text = $"Could not delete the project: {ex.Message}"; }
        RefreshProjects();
    }
}
