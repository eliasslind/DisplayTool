using System.IO;
using DisplayTool.Services;

namespace DisplayTool.Tests;

public sealed class StateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DisplayToolTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void MissingFileGivesDefaultProfiles()
    {
        var store = new StateStore(Path.Combine(_dir, "settings.json"));
        var state = store.Load();

        Assert.NotEmpty(state.Profiles);
        Assert.Null(store.LoadProblem);
    }

    [Fact]
    public void ProfilesSurviveASaveAndLoad()
    {
        var store = new StateStore(Path.Combine(_dir, "settings.json"));
        var state = new AppState
        {
            ColorEnabled = true,
            MonitorDevice = @"\\.\DISPLAY2",
            Color = new ColorSettings { Saturation = 1.8, Gamma = 1.3 },
            Profiles =
            {
                new Profile
                {
                    Name = "Stretched",
                    Color = new ColorSettings { Saturation = 2.0 },
                    Crosshair = new CrosshairSettings { Enabled = true, Color = "#FF3B30", Size = 14 },
                    Mode = new DisplayMode(1440, 1080, 144),
                },
            },
        };

        store.Save(state);
        var loaded = store.Load();

        Assert.True(loaded.ColorEnabled);
        Assert.Equal(@"\\.\DISPLAY2", loaded.MonitorDevice);
        Assert.Equal(state.Color, loaded.Color);
        var profile = Assert.Single(loaded.Profiles);
        Assert.Equal("Stretched", profile.Name);
        Assert.Equal(new DisplayMode(1440, 1080, 144), profile.Mode);
        Assert.Equal(state.Profiles[0].Crosshair, profile.Crosshair);
    }

    [Fact]
    public void CorruptFileFallsBackToDefaultsAndKeepsACopy()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ this is not json");

        var store = new StateStore(path);
        var state = store.Load();

        Assert.NotEmpty(state.Profiles);
        Assert.NotNull(store.LoadProblem);
        Assert.True(File.Exists(path + ".unreadable"));
    }
}
