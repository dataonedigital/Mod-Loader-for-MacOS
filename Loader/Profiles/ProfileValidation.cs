#if PROFILE_VALIDATION
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.MainMenu;
using GamesByMalcs.Melvor2.Saves;
using Godot;

namespace MelvorModLoader.Profiles;

// Opt-in integration fixture, compiled OUT of normal builds. It uses a synthetic
// (nonexistent) save UUID and never calls an allowed character load. This verifies
// the real game event adapter and normal Steam restart without touching characters.
internal static class ProfileValidation
{
    sealed class Run
    {
        public int Step { get; set; }
        public string OriginalConfig { get; set; } = "";
        public string Profile { get; set; } = "";
        public Guid SyntheticSave { get; set; } = Guid.NewGuid();
    }

    static string Request => Path.Combine(ProfileRuntime.DirectoryPath, "validation.request.json");
    static string Results => Path.Combine(ProfileRuntime.DirectoryPath, "validation.results.log");
    static bool s_scheduled;

    internal static void OnMenuReady()
    {
        if (s_scheduled || !File.Exists(Request)) return;
        s_scheduled = true;
        Callable.From(Execute).CallDeferred();
    }

    static void Execute()
    {
        Run run = AtomicJson.Read<Run>(Request);
        try
        {
            if (ProfileRuntime.IntegrationError != null || ProfileRuntime.SessionError != null || ProfileRuntime.Store.Error != null)
                throw new Exception("Session failed preflight.");
            if (SaveManager.HasActiveSaveId) throw new Exception("A character is active; refusing validation.");
            var menu = GameAccess.FindNode<MainMenuView>() ?? throw new Exception("No character menu.");
            var panel = GameProfileAdapter.Member<SaveSelectPanel>(menu, "SaveSelect");
            string context = GameProfileAdapter.Context();
            string key = GameProfileAdapter.Key(context, run.SyntheticSave);
            ISaveSource source = SaveManager.StoredSaves.Values.First().GetMostRecentSave().Source;
            if (run.Step == 0)
            {
                Assert(ProfileRuntime.Session.Id == ProfileStore.None && Loader.LoadedMods.Count == 0, "No Mods initializes zero external DLLs");
                run.OriginalConfig = File.ReadAllText(Path.Combine(ProfileRuntime.DirectoryPath, "profiles.json"));
                run.Profile = ProfileRuntime.Store.SaveProfile(null, "Validation — demoMod", new[] { "demoMod" });
                ProfileRuntime.Store.Assign(key, run.Profile);
                AtomicJson.Write(Request, run); // retain original config even if the guard assertion fails
                panel.SaveSelectedHandler(null, new SaveSelectedEventArgs(run.SyntheticSave, source));
                Assert(!SaveManager.HasActiveSaveId, "Real selection event blocks a mismatched Development save before activation");
                run.Step = 1;
                AtomicJson.Write(Request, run);
                ProfileRuntime.Restart(ProfileRuntime.Resolve(run.Profile), context, run.SyntheticSave);
            }
            else if (run.Step == 1)
            {
                Assert(ProfileRuntime.Session.Id == run.Profile && Loader.LoadedMods.SequenceEqual(new[] { "demoMod" }), "Steam relaunch loads only the requested demoMod profile");
                ProfileRuntime.Store.Assign(key, ProfileStore.None);
                panel.SaveSelectedHandler(null, new SaveSelectedEventArgs(run.SyntheticSave, source));
                Assert(!SaveManager.HasActiveSaveId, "Real selection event blocks No Mods while demoMod is resident");
                var backup = typeof(SaveSelectPanel).GetField("BackupSelected", BindingFlags.Instance | BindingFlags.NonPublic)!;
                ((EventHandler<BackupSaveSelectedEventArgs>)backup.GetValue(panel)!)(panel,
                    new BackupSaveSelectedEventArgs(run.SyntheticSave, source, 0));
                Assert(!SaveManager.HasActiveSaveId, "Real backup-selection event also blocks a profile mismatch");
                var creation = GameProfileAdapter.Member<GamemodeSelectionView>(menu, "GamemodeSelection");
                var create = typeof(GamemodeSelectionView).GetField("NewSaveRequested", BindingFlags.Instance | BindingFlags.NonPublic)!;
                ((EventHandler<CreateSaveEventArgs>)create.GetValue(creation)!)(creation,
                    new CreateSaveEventArgs(new NewSaveConfig()));
                Assert(!SaveManager.HasActiveSaveId, "New-character creation requires a No Mods session before allocating a save ID");
                run.Step = 2;
                AtomicJson.Write(Request, run);
                ProfileRuntime.Restart(ProfileRuntime.Resolve(ProfileStore.None), context, run.SyntheticSave);
            }
            else
            {
                Assert(ProfileRuntime.Session.Id == ProfileStore.None && Loader.LoadedMods.Count == 0, "Second Steam relaunch removes every external mod");
                Assert(!SaveManager.HasActiveSaveId, "No character was activated during round-trip validation");
                File.WriteAllText(Path.Combine(ProfileRuntime.DirectoryPath, "profiles.json"), run.OriginalConfig);
                File.WriteAllText(Path.Combine(ProfileRuntime.DirectoryPath, "profiles.json.bak"), run.OriginalConfig);
                File.Move(Request, Request + ".completed", overwrite: true);
                File.AppendAllText(Results, "PASS full native Mac restart round trip\n");
                ProfileRuntime.BeginShutdown();
                typeof(ApplicationView).GetMethod("OnQuitRequested", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, null);
            }
        }
        catch (Exception ex)
        {
            File.AppendAllText(Results, "FAIL " + ex + "\n");
            File.Move(Request, Request + ".failed", overwrite: true);
            ProfileRuntime.IntegrationError = "Integration validation stopped; inspect validation.results.log.";
            ProfileRuntime.ShowError(ProfileRuntime.IntegrationError);
        }
    }

    static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        File.AppendAllText(Results, "PASS " + message + "\n");
    }
}
#endif
