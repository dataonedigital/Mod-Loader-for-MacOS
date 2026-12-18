using MelvorModLoader;
using static TestSupport;

static class LogFormatTests
{
    public static void Run()
    {
        Check(LogFormat.Prefix("Development") == "[Mod Profile: Development]", "Mod log lines carry the profile prefix");
        Check(LogFormat.Summary("No Mods", Array.Empty<string>()) == "[ Mod Profile: No Mods ]  Loaded 0 mods",
            "Summary for No Mods reads: Loaded 0 mods");
        Check(LogFormat.Summary("Solo", new[] { "demoMod" }) == "[ Mod Profile: Solo ]  Loaded 1 mod: demoMod",
            "Summary uses the singular for one mod and lists it");
        Check(LogFormat.Summary("Dev", new[] { "BackupSaver", "demoMod" }) == "[ Mod Profile: Dev ]  Loaded 2 mods: BackupSaver, demoMod",
            "Summary lists every loaded mod");
    }
}
