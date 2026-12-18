using MelvorModLoader.Profiles;

public class LoaderSettingsTests
{
    [Fact]
    public void Seamless_switching_is_off_by_default()
    {
        using var dir = new TempDirectory();
        LoaderSettings settings = LoaderSettings.Load(dir.Sub("settings"), out string? problem);
        Assert.False(settings.SeamlessSwitching);
        Assert.Null(problem);
    }

    [Fact]
    public void The_seamless_setting_persists()
    {
        using var dir = new TempDirectory();
        new LoaderSettings { SeamlessSwitching = true }.Save(dir.Sub("settings"));
        Assert.True(LoaderSettings.Load(dir.Sub("settings"), out _).SeamlessSwitching);
    }

    [Fact]
    public void Broken_settings_fall_back_to_off_and_say_why()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(dir.Sub("settings"));
        File.WriteAllText(Path.Combine(dir.Sub("settings"), "settings.json"), "not json");
        LoaderSettings settings = LoaderSettings.Load(dir.Sub("settings"), out string? problem);
        Assert.False(settings.SeamlessSwitching);
        Assert.NotNull(problem);
    }
}
