using MelvorModLoader.Profiles;

public class ModCatalogTests
{
    static (ProfileStore Store, string Dev, string Mods, string Demo) Fixture(TempDirectory dir)
    {
        var store = new ProfileStore(dir.Sub("config"));
        string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
        string mods = dir.Sub("mods");
        string demo = Path.Combine(mods, "demoMod");
        Directory.CreateDirectory(demo);
        File.WriteAllText(Path.Combine(demo, "demoMod.dll"), "fixture version one");
        return (store, dev, mods, demo);
    }

    [Fact]
    public void Mod_Viewer_is_not_a_selectable_package()
    {
        using var dir = new TempDirectory();
        var (_, _, mods, _) = Fixture(dir);
        string viewer = Path.Combine(mods, "ModViewer");
        Directory.CreateDirectory(viewer);
        File.WriteAllText(Path.Combine(viewer, "ModViewer.dll"), "excluded fixture");
        Dictionary<string, ModPackage> inventory = ModCatalog.Scan(mods);
        Assert.Single(inventory);
        Assert.DoesNotContain("ModViewer", inventory.Keys);
    }

    [Fact]
    public void No_Mods_selects_no_DLLs_even_when_mods_are_installed()
    {
        using var dir = new TempDirectory();
        var (store, _, mods, _) = Fixture(dir);
        Assert.Empty(ModCatalog.Resolve(store.Current, ProfileStore.None, ModCatalog.Scan(mods)).Packages);
    }

    [Fact]
    public void A_profile_rename_does_not_change_the_fingerprint()
    {
        using var dir = new TempDirectory();
        var (store, dev, mods, _) = Fixture(dir);
        string before = ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint;
        store.SaveProfile(dev, "Renamed development", new[] { "demoMod" });
        Assert.Equal(before, ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint);
    }

    [Fact]
    public void Changed_mod_bytes_change_the_fingerprint()
    {
        using var dir = new TempDirectory();
        var (store, dev, mods, demo) = Fixture(dir);
        string before = ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint;
        File.WriteAllText(Path.Combine(demo, "demoMod.dll"), "fixture version two");
        Assert.NotEqual(before, ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint);
    }

    [Fact]
    public void Ordinary_mod_settings_writes_do_not_change_the_fingerprint()
    {
        using var dir = new TempDirectory();
        var (store, dev, mods, demo) = Fixture(dir);
        File.WriteAllText(Path.Combine(demo, "settings.json"), "user setting");
        string before = ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint;
        File.WriteAllText(Path.Combine(demo, "settings.json"), "new user setting");
        Assert.Equal(before, ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint);
    }

    [Fact]
    public void A_declared_missing_dependency_blocks_the_profile()
    {
        using var dir = new TempDirectory();
        var (store, dev, mods, demo) = Fixture(dir);
        File.WriteAllText(Path.Combine(demo, "loader-profile.json"), "{\"requires\":[\"MissingDependency\"]}");
        Assert.ThrowsAny<Exception>(() => ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)));
    }

    [Fact]
    public void A_nested_symlink_is_rejected()
    {
        using var dir = new TempDirectory();
        var (_, _, mods, demo) = Fixture(dir);
        Directory.CreateSymbolicLink(Path.Combine(demo, "linked-subfolder"), dir.Path);
        Assert.ThrowsAny<Exception>(() => ModCatalog.Scan(mods));
    }

    [Fact]
    public void A_missing_selected_package_never_falls_back_silently()
    {
        using var dir = new TempDirectory();
        var (store, dev, mods, demo) = Fixture(dir);
        Directory.Delete(demo, true);
        Assert.ThrowsAny<Exception>(() => ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)));
    }

    // Does choosing a character's profile need a different mod set than the running one?
    static ProfileDocument NeedsRestartDocument() => new()
    {
        Profiles =
        {
            ["dev"] = new ModProfile { Name = "Development", Packages = new() { "demoMod", "BackupSaver" } },
            ["twin"] = new ModProfile { Name = "Same mods, other name", Packages = new() { "BackupSaver", "demoMod" } },
            ["small"] = new ModProfile { Name = "Small", Packages = new() { "demoMod" } },
        },
    };
    static ResolvedProfile Running(ProfileDocument doc) => ModCatalog.Resolve(doc, "dev", new Dictionary<string, ModPackage>
    {
        ["demoMod"] = new("demoMod", "/mods/demoMod", new[] { "demoMod.dll" }, "h1", Array.Empty<string>()),
        ["BackupSaver"] = new("BackupSaver", "/mods/BackupSaver", new[] { "BackupSaver.dll" }, "h2", Array.Empty<string>()),
    });

    [Fact]
    public void The_running_profile_needs_no_restart()
    {
        ProfileDocument doc = NeedsRestartDocument();
        Assert.False(ModCatalog.NeedsRestart(doc, "dev", Running(doc)));
    }

    [Fact]
    public void A_profile_with_the_same_mods_and_another_name_needs_no_restart()
    {
        ProfileDocument doc = NeedsRestartDocument();
        Assert.False(ModCatalog.NeedsRestart(doc, "twin", Running(doc)));
    }

    [Fact]
    public void A_profile_with_fewer_mods_needs_a_restart()
    {
        ProfileDocument doc = NeedsRestartDocument();
        Assert.True(ModCatalog.NeedsRestart(doc, "small", Running(doc)));
    }

    [Fact]
    public void No_Mods_needs_a_restart_while_mods_are_running()
    {
        ProfileDocument doc = NeedsRestartDocument();
        Assert.True(ModCatalog.NeedsRestart(doc, ProfileStore.None, Running(doc)));
    }

    [Fact]
    public void A_missing_profile_is_never_treated_as_a_match()
    {
        ProfileDocument doc = NeedsRestartDocument();
        Assert.True(ModCatalog.NeedsRestart(doc, "missing", Running(doc)));
    }

    [Fact]
    public void No_Mods_to_No_Mods_needs_no_restart_and_a_modded_profile_needs_one()
    {
        var empty = new ProfileDocument();
        ResolvedProfile bare = ModCatalog.Resolve(empty, ProfileStore.None, new());
        Assert.False(ModCatalog.NeedsRestart(empty, ProfileStore.None, bare));
        Assert.True(ModCatalog.NeedsRestart(NeedsRestartDocument(), "dev", bare));
    }
}
