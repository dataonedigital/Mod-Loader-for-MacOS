using MelvorModLoader;

public class LogFormatTests
{
    [Fact]
    public void Mod_log_lines_carry_the_profile_prefix() =>
        Assert.Equal("[Mod Profile: Development]", LogFormat.Prefix("Development"));

    [Fact]
    public void The_summary_for_No_Mods_reads_loaded_zero_mods() =>
        Assert.Equal("[ Mod Profile: No Mods ]  Loaded 0 mods", LogFormat.Summary("No Mods", Array.Empty<string>()));

    [Fact]
    public void The_summary_uses_the_singular_for_one_mod_and_lists_it() =>
        Assert.Equal("[ Mod Profile: Solo ]  Loaded 1 mod: demoMod", LogFormat.Summary("Solo", new[] { "demoMod" }));

    [Fact]
    public void The_summary_lists_every_loaded_mod() =>
        Assert.Equal("[ Mod Profile: Dev ]  Loaded 2 mods: BackupSaver, demoMod", LogFormat.Summary("Dev", new[] { "BackupSaver", "demoMod" }));
}
