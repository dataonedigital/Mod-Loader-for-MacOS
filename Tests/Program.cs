using MelvorModLoader.Profiles;
using static TestSupport;

var source = new Selection();
var target = new GameTarget();
source.Selected += target.Load;
bool allow = false;
var gate = new EventGate<EventArgs>(source, "Selected", target, nameof(GameTarget.Load), _ => allow);
source.Select();
Check(target.Loads == 0, "Denied selection never reaches original game handler");
allow = true;
source.Select();
Check(target.Loads == 1, "Allowed selection reaches original handler exactly once");
source.Selected += target.Load;
Check(!gate.IsIntact, "Unexpected event subscription is detected");
bool rejected = false;
try { _ = new EventGate<EventArgs>(new Selection(), "Selected", target, "Load", _ => true); }
catch (NotSupportedException) { rejected = true; }
Check(rejected, "Unbound/changed game integration is rejected");

string temporary = Path.Combine(Path.GetTempPath(), "melvor-profiles-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
try
{
    string config = Path.Combine(temporary, "config");
    var store = new ProfileStore(config);
    Check(store.Error == null && store.Assignment("account:save-a") == ProfileStore.None, "Existing/unassigned save defaults to No Mods");
    store.EnsureAssignments(new[] { "account:save-a", "account:save-b" });
    string dev = store.SaveProfile(null, "Development", new[] { "demoMod" });
    store.Assign("account:save-b", dev);
    var reopened = new ProfileStore(config);
    Check(reopened.Assignment("account:save-b") == dev && reopened.Assignment("account:save-a") == ProfileStore.None,
        "Per-save assignments persist without changing other saves");
    Throws(() => store.SaveProfile(ProfileStore.None, "Oops", new[] { "demoMod" }), "No Mods cannot be edited");
    Throws(() => store.SaveProfile(null, "No Mods", new[] { "demoMod" }), "A modded profile cannot impersonate the No Mods name");
    Throws(() => store.DeleteProfile(dev), "Assigned profile cannot be deleted silently");
    Check(store.Assignment("different-account:save-b") == ProfileStore.None, "Another account does not inherit save assignments");

    string mods = Path.Combine(temporary, "mods");
    string demo = Path.Combine(mods, "demoMod");
    Directory.CreateDirectory(demo);
    File.WriteAllText(Path.Combine(demo, "demoMod.dll"), "fixture version one");
    string ignored = Path.Combine(mods, "ModViewer");
    Directory.CreateDirectory(ignored);
    File.WriteAllText(Path.Combine(ignored, "ModViewer.dll"), "excluded fixture");
    Dictionary<string, ModPackage> inventory = ModCatalog.Scan(mods);
    Check(inventory.Count == 1 && !inventory.ContainsKey("ModViewer"), "Mod Viewer is excluded from selectable packages");
    ResolvedProfile first = ModCatalog.Resolve(store.Current, dev, inventory);
    Check(ModCatalog.Resolve(store.Current, ProfileStore.None, inventory).Packages.Length == 0,
        "No Mods selects no DLLs even when mods are installed");
    store.SaveProfile(dev, "Renamed development", new[] { "demoMod" });
    Check(ModCatalog.Resolve(store.Current, dev, inventory).Fingerprint == first.Fingerprint, "Profile rename does not require restart");
    File.WriteAllText(Path.Combine(demo, "demoMod.dll"), "fixture version two");
    Check(ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint != first.Fingerprint,
        "Changed mod bytes require a fresh process");
    File.WriteAllText(Path.Combine(demo, "settings.json"), "user setting");
    string beforeSettings = ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint;
    File.WriteAllText(Path.Combine(demo, "settings.json"), "new user setting");
    Check(ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)).Fingerprint == beforeSettings,
        "Ordinary mod settings writes do not trigger restart loops");
    File.WriteAllText(Path.Combine(demo, "loader-profile.json"), "{\"requires\":[\"MissingDependency\"]}");
    Throws(() => ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)), "Declared missing dependency blocks profile");
    File.Delete(Path.Combine(demo, "loader-profile.json"));
    string linked = Path.Combine(demo, "linked-subfolder");
    Directory.CreateSymbolicLink(linked, config);
    Throws(() => ModCatalog.Scan(mods), "Nested symlink cannot escape a package during dependency discovery");
    Directory.Delete(linked);
    Directory.Delete(demo, true);
    Throws(() => ModCatalog.Resolve(store.Current, dev, ModCatalog.Scan(mods)), "Missing selected DLL never silently falls back");
    Throws(() => store.SaveProfile(null, "Traversal", new[] { "../outside" }), "Paths outside mod packages are rejected");

    var document = new ProfileDocument();
    document.Assignments["save"] = "deleted-profile";
    AtomicJson.Write(Path.Combine(config, "profiles.json"), document);
    var dangling = new ProfileStore(config);
    Check(dangling.Assignment("save") == "deleted-profile", "Missing assigned profile is retained for explicit repair");
    Throws(() => ModCatalog.Resolve(dangling.Current, dangling.Assignment("save"), new()), "Missing profile blocks play");

    File.WriteAllText(Path.Combine(config, "profiles.json"), "{broken");
    var broken = new ProfileStore(config);
    Check(broken.Error != null, "Malformed config is detected");
    Throws(() => broken.Assign("save", ProfileStore.None), "Malformed config blocks writes instead of losing assignments");
    broken.RestoreLastGood();
    Check(broken.Error == null && broken.Assignment("account:save-b") == dev, "Explicit last-good recovery restores assignments");

    string restart = Path.Combine(temporary, "restart");
    var ticket = new RestartTicket { ProfileId = dev, Context = new string('A',64), Fingerprint = new string('B',64), SaveId = Guid.NewGuid() };
    AtomicJson.Write(Path.Combine(restart, "restart.json"), ticket);
    Check(RestartTicket.Consume(restart, DateTimeOffset.UtcNow, out _)?.SaveId == ticket.SaveId, "Restart retains exact requested save identity");
    Check(RestartTicket.Consume(restart, DateTimeOffset.UtcNow, out _) == null, "Restart request is consumed once; no crash loop");
    ticket.CreatedUtc = DateTimeOffset.UtcNow.AddHours(-1);
    AtomicJson.Write(Path.Combine(restart, "restart.json"), ticket);
    Check(RestartTicket.Consume(restart, DateTimeOffset.UtcNow, out var expired) == null && expired != null,
        "Expired restart is rejected");
    File.WriteAllText(Path.Combine(restart, "restart.json"), "broken");
    Check(RestartTicket.Consume(restart, DateTimeOffset.UtcNow, out var malformed) == null && malformed != null &&
        !File.Exists(Path.Combine(restart, "restart.json")), "Broken restart request is quarantined once");
}
finally { Directory.Delete(temporary, true); }
ModSetTests.Run();
LogFormatTests.Run();
HandoverTests.Run();
Console.WriteLine("All profile regression checks passed.");

sealed class Selection
{
    public event EventHandler<EventArgs>? Selected;
    public void Select() => Selected?.Invoke(this, EventArgs.Empty);
}

sealed class GameTarget
{
    public int Loads;
    public void Load(object? sender, EventArgs args) => Loads++;
}
