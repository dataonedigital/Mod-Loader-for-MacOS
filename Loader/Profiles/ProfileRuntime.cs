using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.MainMenu;
using Godot;

namespace MelvorModLoader.Profiles;

internal static class ProfileRuntime
{
    public static string DirectoryPath => Path.Combine(Bootstrap.SupportDir(), "profiles");
    public static ProfileStore Store { get; private set; } = null!;
    public static ResolvedProfile Session { get; private set; } = null!;
    public static string? SessionError { get; set; }
    public static string? IntegrationError { get; set; }
    public static string? PendingTarget { get; private set; }
    public static string? StartupNotice { get; private set; }
    public static bool Ready { get; private set; }
    static RestartTicket? s_ticket;
    static ProfileWindow s_window = null!;
    static GameProfileAdapter s_adapter = null!;
    static SceneTree s_tree = null!;
    static int s_frames;
    static bool s_restarting;
    static bool s_shuttingDown;
    static LoadingOverlay? s_overlay;
    public static LoaderSettings Settings { get; private set; } = new();
    static (string Nonce, DateTime Deadline, MainMenuView Menu, MethodInfo Quit)? s_handover;
    static int s_handoverFrames;
    static string ReadyPath => Path.Combine(DirectoryPath, "handover-ready.json");

    internal static void BeginShutdown() => s_shuttingDown = true;

    public static void Initialize(SceneTree tree)
    {
        s_tree = tree;
        Store = new ProfileStore(DirectoryPath);
        Settings = LoaderSettings.Load(DirectoryPath, out string? settingsProblem);
        if (settingsProblem != null) Log.Write(settingsProblem);
        s_ticket = RestartTicket.Consume(DirectoryPath, DateTimeOffset.UtcNow, out string? notice);
        StartupNotice = notice;
        Session = ModCatalog.Resolve(new ProfileDocument(), ProfileStore.None, new());
        try
        {
            if (Store.Error != null) throw new InvalidDataException(Store.Error);
            if (s_ticket != null)
            {
                Session = Resolve(s_ticket.ProfileId);
                if (Session.Fingerprint != s_ticket.Fingerprint)
                    throw new InvalidDataException("The requested profile's mod files changed before restart. No optional mods were loaded.");
                PendingTarget = s_ticket.SaveId.HasValue ? GameProfileAdapter.Key(s_ticket.Context, s_ticket.SaveId.Value) : null;
            }
        }
        catch (Exception ex)
        {
            Session = ModCatalog.Resolve(new ProfileDocument(), ProfileStore.None, new());
            SessionError = ex.Message;
        }
        Log.Write($"Profile session: {Session.Name} ({Session.Id}), {Session.Packages.Length} package(s), fingerprint {Session.Fingerprint}");
        s_window = new ProfileWindow(tree);
        Ready = true;
        s_adapter = new GameProfileAdapter(tree);
        if (s_ticket != null && SessionError == null)
        {
            s_overlay = new LoadingOverlay(tree, $"Loading mod profile: {Session.Name}…", "Starting the game with this profile's mods.");
            if (s_ticket.SaveId.HasValue) s_adapter.AutoContinue(s_ticket.SaveId.Value);
            if (s_ticket.Handover) ApplyWindow(s_ticket);
        }
        tree.ProcessFrame += Poll;
    }

    public static ResolvedProfile Resolve(string id) => ModCatalog.Resolve(Store.Current, id,
        id == ProfileStore.None ? new() : ModCatalog.Scan(Bootstrap.ModsDir));

    static void ApplyWindow(RestartTicket ticket)
    {
        try
        {
            if (ticket.WindowWidth is not int w || ticket.WindowHeight is not int h || ticket.WindowX is not int x || ticket.WindowY is not int y) return;
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(w, h));
            DisplayServer.WindowSetPosition(new Vector2I(x, y));
        }
        catch (Exception ex) { Log.Write("Handover: could not copy the window position: " + ex.Message); }
    }
    // New copy: tell the old copy it can close. Written once the menu and guards are up.
    static void SignalHandoverReady()
    {
        if (s_ticket is not { Handover: true } ticket) return;
        try
        {
            AtomicJson.Write(ReadyPath, new { Nonce = ticket.Nonce, Pid = System.Environment.ProcessId });
            Log.Write("Handover: new copy ready; old copy may close.");
        }
        catch (Exception ex) { Log.Write("Handover: could not signal ready: " + ex.Message); }
    }
    // Old copy: close only after the new copy confirms, or give up and stay.
    static void CheckHandover()
    {
        if (s_handover is not { } h || ++s_handoverFrames % 30 != 0) return;
        try
        {
            if (File.Exists(ReadyPath) && File.ReadAllText(ReadyPath).Contains(h.Nonce, StringComparison.Ordinal))
            {
                File.Delete(ReadyPath);
                s_handover = null;
                s_shuttingDown = true;
                Log.Write("Handover: new copy confirmed; closing this copy.");
                h.Quit.Invoke(h.Menu, null);
                return;
            }
        }
        catch (Exception ex) { Log.Write("Handover: confirmation check failed: " + ex.Message); }
        if (DateTime.UtcNow < h.Deadline) return;
        s_handover = null;
        s_restarting = false;
        s_overlay?.Hide();
        s_overlay = null;
        try { File.Delete(Path.Combine(DirectoryPath, "restart.json")); } catch { /* ticket expires on its own */ }
        Log.Write("Handover: the new copy did not confirm in time. Staying in this copy.");
        s_window.ShowManager("The new copy of the game did not start in time, so this one stays open. If a second window appeared, close it.");
    }
    static void Poll()
    {
        if (s_handover != null) { CheckHandover(); return; }
        if (s_tree.Paused || s_restarting || s_shuttingDown) return;
        if (++s_frames % 15 == 0) s_adapter.Poll();
    }

    public static void MenuReady()
    {
        try
        {
            if (s_ticket != null && s_ticket.Context != GameProfileAdapter.Context())
                SessionError = "The account/storage context changed during restart. Return to No Mods before playing.";
            if (StartupNotice != null || SessionError != null || Store.Error != null)
                s_overlay?.Hide();
            if (StartupNotice != null || SessionError != null || Store.Error != null)
                ShowError(Store.Error ?? SessionError ?? StartupNotice!);
            else if (s_ticket != null && !s_ticket.SaveId.HasValue)
            {
                s_overlay?.Hide();
                s_window.ShowManager("Restart complete. Create the new character again. New characters use No Mods.");
            }
#if PROFILE_VALIDATION
            ProfileValidation.OnMenuReady();
#endif
        }
        catch (Exception ex) { IntegrationError = ex.Message; ShowError(ex.Message); }
        SignalHandoverReady();
    }

    public static bool AllowSave(string context, Guid id)
    {
        if (s_restarting) return false;
        if (IntegrationError != null) throw new InvalidOperationException(IntegrationError);
        if (Store.Error != null) throw new InvalidDataException(Store.Error);
        string key = GameProfileAdapter.Key(context, id);
        Store.EnsureAssignments(new[] { key });
        string profile = Store.Assignment(key);
        ResolvedProfile desired = Resolve(profile);
        if (SessionError == null && desired.Fingerprint == Session.Fingerprint)
        {
            Log.Write($"Profile guard allowed save {id}: {desired.Name}");
            return true;
        }
        s_window.OfferRestart(desired, context, id);
        return false;
    }

    public static bool AllowNew(string context)
    {
        if (s_restarting) return false;
        if (IntegrationError != null || Store.Error != null) throw new InvalidOperationException(IntegrationError ?? Store.Error);
        ResolvedProfile desired = Resolve(ProfileStore.None);
        if (SessionError == null && desired.Fingerprint == Session.Fingerprint) return true;
        s_window.OfferRestart(desired, context, null);
        return false;
    }

    public static void AutoContinueFinished(bool opened)
    {
        if (opened) s_overlay?.HideAfter(3);
        else
        {
            s_overlay?.Hide();
            s_window.ShowManager("Restart complete, but the character could not be opened automatically. Press Play on its card.");
        }
        s_overlay = opened ? s_overlay : null;
    }
    public static string[] SortedProfileIds() => Store.Current.Profiles.Keys
        .OrderBy(id => id == ProfileStore.None ? 0 : 1)
        .ThenBy(id => Store.Current.Profiles[id].Name, StringComparer.OrdinalIgnoreCase).ToArray();
    // Cheap check for the card label: does this profile's mod set differ from the running one?
    public static bool NeedsRestart(string id)
    {
        return SessionError != null || ModCatalog.NeedsRestart(Store.Current, id, Session);
    }
    public static void ToggleManager() => s_window.Toggle();
    public static void ShowAssignments(Guid? focus = null) => s_window.ShowManager(null, focus);
    public static void ShowError(string error)
    {
        Log.Write("Profiles: " + error);
        s_window.ShowManager(error);
    }

    public static void Restart(ResolvedProfile requested, string context, Guid? saveId)
    {
        if (s_restarting) return;
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Steam restart is currently implemented for macOS only.");
        if (GameAccess.CurrentGame != null) throw new InvalidOperationException("Save and return to character selection before restarting.");
        if (context != GameProfileAdapter.Context()) throw new InvalidOperationException("The account changed. Choose the character again.");
        ResolvedProfile current = Resolve(requested.Id);
        if (current.Fingerprint != requested.Fingerprint) throw new InvalidOperationException("Mod files changed. Review the profile again.");
        MainMenuView menu = GameAccess.FindNode<MainMenuView>() ?? throw new InvalidOperationException("Return to character selection first.");
        MethodInfo quit = typeof(ApplicationView).GetMethod("OnQuitRequested", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new NotSupportedException("Normal game exit is unavailable.");
        var ticket = new RestartTicket { ProfileId = requested.Id, Fingerprint = requested.Fingerprint, Context = context, SaveId = saveId };
        if (Settings.SeamlessSwitching && DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Windowed)
        {
            try { StartHandover(ticket, requested, saveId, menu, quit); return; }
            catch (Exception ex)
            {
                Log.Write("Handover unavailable, using the classic restart: " + ex.Message);
                s_overlay?.Hide();
                s_overlay = null;
                s_handover = null;
                s_restarting = false;
                ticket.Handover = false;
            }
        }
        AtomicJson.Write(Path.Combine(DirectoryPath, "restart.json"), ticket);
        string helper = Path.Combine(DirectoryPath, "restart-helper.sh");
        File.WriteAllText(helper, """
            #!/bin/sh
            parent_pid="$1"
            support="$2"
            exec >> "$support/restart-helper.log" 2>&1
            tries=0
            while kill -0 "$parent_pid" 2>/dev/null; do
                tries=$((tries + 1))
                if [ "$tries" -ge 120 ]; then
                    echo 'Game did not exit; relaunch cancelled. Quit normally and launch through Steam.'
                    exit 1
                fi
                sleep 1
            done
            sleep 2
            /usr/bin/open 'steam://rungameid/3218350'
            """ + "\n");
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        start.ArgumentList.Add(helper);
        start.ArgumentList.Add(System.Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(DirectoryPath);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("Restart helper did not start.");
            s_restarting = true;
            s_overlay = new LoadingOverlay(s_tree, $"Loading mod profile: {requested.Name}…", saveId.HasValue ? "Saving and restarting. The character opens automatically." : "Restarting the game.");
            Log.Write($"Restart requested for profile {requested.Name}; waiting for normal game exit.");
            quit.Invoke(menu, null);
        }
        catch
        {
            s_restarting = false;
            s_overlay?.Hide();
            s_overlay = null;
            File.Delete(Path.Combine(DirectoryPath, "restart.json"));
            throw;
        }
    }
    static void StartHandover(RestartTicket ticket, ResolvedProfile requested, Guid? saveId, MainMenuView menu, MethodInfo quit)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Handover is macOS only.");
        string executable = OS.GetExecutablePath();
        string app = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(executable)!, "..", ".."));
        if (!app.EndsWith(".app", StringComparison.Ordinal) || !Directory.Exists(app)) throw new FileNotFoundException("Game app not found: " + app);
        Vector2I position = DisplayServer.WindowGetPosition(), size = DisplayServer.WindowGetSize();
        ticket.Handover = true;
        ticket.WindowX = position.X; ticket.WindowY = position.Y; ticket.WindowWidth = size.X; ticket.WindowHeight = size.Y;
        AtomicJson.Write(Path.Combine(DirectoryPath, "restart.json"), ticket);
        try { File.Delete(ReadyPath); } catch { /* a stale marker has a different nonce */ }
        var start = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
        foreach (string arg in new[] { "-n", "--env", "SteamAppId=3218350", "--env", "SteamGameId=3218350", app }) start.ArgumentList.Add(arg);
        using Process process = Process.Start(start) ?? throw new IOException("Could not start the new copy.");
        if (!process.WaitForExit(10000) || process.ExitCode != 0) throw new IOException("The new copy did not launch.");
        s_restarting = true;
        s_overlay = new LoadingOverlay(s_tree, $"Loading mod profile: {requested.Name}…", saveId.HasValue ? "The character opens automatically." : "Starting the game.");
        s_handover = (ticket.Nonce, DateTime.UtcNow.AddSeconds(60), menu, quit);
        s_handoverFrames = 0;
        Log.Write($"Handover started for profile {requested.Name}; waiting for the new copy.");
    }
}
