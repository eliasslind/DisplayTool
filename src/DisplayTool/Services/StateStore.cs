using System.IO;
using System.Text.Json;

namespace DisplayTool.Services;

/// <summary>Saves settings and profiles as JSON in %APPDATA%\DisplayTool\settings.json.</summary>
public sealed class StateStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public StateStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayTool", "settings.json");
    }

    public string FilePath { get; }

    /// <summary>Set when the saved file couldn't be read and was moved aside.</summary>
    public string? LoadProblem { get; private set; }

    public AppState Load()
    {
        if (!File.Exists(FilePath)) return AppState.CreateDefault();

        try
        {
            var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath), Options);
            if (state is null) return AppState.CreateDefault();
            state.Color = (state.Color ?? new ColorSettings()).Clamped();
            state.Crosshair ??= new CrosshairSettings();
            state.Profiles ??= new List<Profile>();
            return state;
        }
        catch (JsonException)
        {
            string backup = FilePath + ".unreadable";
            try { File.Copy(FilePath, backup, overwrite: true); } catch (IOException) { }
            LoadProblem = $"Your saved settings couldn't be read, so defaults are in use. The old file was kept as {backup}.";
            return AppState.CreateDefault();
        }
        catch (IOException ex)
        {
            LoadProblem = $"Couldn't read saved settings: {ex.Message}";
            return AppState.CreateDefault();
        }
    }

    public void Save(AppState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, Options));
        File.Move(temp, FilePath, overwrite: true);
    }
}
