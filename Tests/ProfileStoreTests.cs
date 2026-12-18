using MelvorModLoader.Profiles;

public class ProfileStoreTests
{
    [Fact]
    public void An_unassigned_save_defaults_to_No_Mods()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        Assert.Null(store.Error);
        Assert.Equal(ProfileStore.None, store.Assignment("account:save-a"));
    }

    [Fact]
    public void Assignments_persist_and_stay_per_save()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        store.EnsureAssignments(new[] { "account:save-a", "account:save-b" });
        string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
        store.Assign("account:save-b", dev);
        var reopened = new ProfileStore(dir.Sub("config"));
        Assert.Equal(dev, reopened.Assignment("account:save-b"));
        Assert.Equal(ProfileStore.None, reopened.Assignment("account:save-a"));
    }

    [Fact]
    public void No_Mods_cannot_be_edited_or_imitated()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        Assert.ThrowsAny<Exception>(() => store.SaveProfile(ProfileStore.None, "Oops", new[] { "demoMod" }));
        Assert.ThrowsAny<Exception>(() => store.SaveProfile(null, "No Mods", new[] { "demoMod" }));
    }

    [Fact]
    public void An_assigned_profile_cannot_be_deleted_silently()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
        store.Assign("account:save-b", dev);
        Assert.ThrowsAny<Exception>(() => store.DeleteProfile(dev));
    }

    [Fact]
    public void Another_account_does_not_inherit_assignments()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
        store.Assign("account:save-b", dev);
        Assert.Equal(ProfileStore.None, store.Assignment("different-account:save-b"));
    }

    [Fact]
    public void A_package_path_outside_the_mods_folder_is_rejected()
    {
        using var dir = new TempDirectory();
        var store = new ProfileStore(dir.Sub("config"));
        Assert.ThrowsAny<Exception>(() => store.SaveProfile(null, "Traversal", new[] { "../outside" }));
    }

    [Fact]
    public void A_missing_assigned_profile_is_kept_for_explicit_repair()
    {
        using var dir = new TempDirectory();
        string config = dir.Sub("config");
        var document = new ProfileDocument();
        document.Assignments["save"] = "deleted-profile";
        AtomicJson.Write(Path.Combine(config, "profiles.json"), document);
        var store = new ProfileStore(config);
        Assert.Equal("deleted-profile", store.Assignment("save"));
        Assert.ThrowsAny<Exception>(() => ModCatalog.Resolve(store.Current, store.Assignment("save"), new()));
    }

    [Fact]
    public void A_malformed_config_is_detected_blocks_writes_and_can_be_restored()
    {
        using var dir = new TempDirectory();
        string config = dir.Sub("config");
        var store = new ProfileStore(config);
        string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
        store.Assign("account:save-b", dev);
        store.Assign("account:save-b", dev); // second write keeps the first as the last-known-good copy
        File.WriteAllText(Path.Combine(config, "profiles.json"), "{broken");
        var broken = new ProfileStore(config);
        Assert.NotNull(broken.Error);
        Assert.ThrowsAny<Exception>(() => broken.Assign("save", ProfileStore.None));
        broken.RestoreLastGood();
        Assert.Null(broken.Error);
        Assert.Equal(dev, broken.Assignment("account:save-b"));
    }
}
