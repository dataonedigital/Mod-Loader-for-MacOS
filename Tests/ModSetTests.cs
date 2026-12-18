using MelvorModLoader.Profiles;
using static TestSupport;

// Does choosing a character's profile require a restart? Decided by mod set, never by profile name.
static class ModSetTests
{
    public static void Run()
    {
        var doc = new ProfileDocument();
        doc.Profiles["dev"] = new ModProfile { Name = "Development", Packages = new() { "demoMod", "BackupSaver" } };
        doc.Profiles["twin"] = new ModProfile { Name = "Same mods, other name", Packages = new() { "BackupSaver", "demoMod" } };
        doc.Profiles["small"] = new ModProfile { Name = "Small", Packages = new() { "demoMod" } };
        var inventory = new Dictionary<string, ModPackage>
        {
            ["demoMod"] = new("demoMod", "/mods/demoMod", new[] { "demoMod.dll" }, "h1", Array.Empty<string>()),
            ["BackupSaver"] = new("BackupSaver", "/mods/BackupSaver", new[] { "BackupSaver.dll" }, "h2", Array.Empty<string>()),
        };
        ResolvedProfile running = ModCatalog.Resolve(doc, "dev", inventory);
        Check(!ModCatalog.NeedsRestart(doc, "dev", running), "Same profile as the running session needs no restart");
        Check(!ModCatalog.NeedsRestart(doc, "twin", running), "A different profile with the same mods needs no restart");
        Check(ModCatalog.NeedsRestart(doc, "small", running), "A profile with fewer mods needs a restart");
        Check(ModCatalog.NeedsRestart(doc, ProfileStore.None, running), "No Mods needs a restart while mods are running");
        Check(ModCatalog.NeedsRestart(doc, "missing", running), "A missing profile is treated as needing a restart, never as a match");
        ResolvedProfile bare = ModCatalog.Resolve(new ProfileDocument(), ProfileStore.None, new());
        Check(!ModCatalog.NeedsRestart(new ProfileDocument(), ProfileStore.None, bare), "No Mods to No Mods needs no restart");
        Check(ModCatalog.NeedsRestart(doc, "dev", bare), "Opening a modded profile from No Mods needs a restart");
    }
}
