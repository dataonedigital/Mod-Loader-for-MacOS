using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using GamesByMalcs.Melvor2.MainMenu;
using GamesByMalcs.Melvor2.Platforms;
using GamesByMalcs.Melvor2.Saves;
using Godot;

namespace MelvorModLoader.Profiles;

// Version-specific game integration is deliberately isolated from profile policy.
internal sealed class GameProfileAdapter
{
    readonly SceneTree _tree;
    readonly List<Func<bool>> _checks = new();
    readonly Dictionary<SaveHeaderView, OptionButton> _badges = new();
    readonly Dictionary<SaveHeaderView, string> _signatures = new();
    readonly Dictionary<SaveHeaderView, string[]> _ids = new();
    Guid? _autoTarget;
    int _autoPolls;
    public void AutoContinue(Guid save) { _autoTarget = save; _autoPolls = 0; }
    MainMenuView? _menu;
    bool _failed;

    public GameProfileAdapter(SceneTree tree)
    {
        _tree = tree;
        tree.NodeAdded += Observe;
        Visit(tree.Root);
    }

    void Visit(Node node)
    {
        Observe(node);
        foreach (Node child in node.GetChildren()) Visit(child);
    }

    void Observe(Node node)
    {
        if (node is not MainMenuView menu) return;
        // No input can be processed by this view until its handlers are guarded.
        menu.ProcessMode = Node.ProcessModeEnum.Disabled;
        if (menu.IsNodeReady()) Attach(menu);
        else menu.Ready += () => Attach(menu);
    }

    void Attach(MainMenuView menu)
    {
        if (ReferenceEquals(menu, _menu)) return;
        _menu = menu;
        _checks.Clear();
        _failed = false;
        try
        {
            var panel = Member<SaveSelectPanel>(menu, "SaveSelect");
            var creation = Member<GamemodeSelectionView>(menu, "GamemodeSelection");
            var normal = new EventGate<SaveSelectedEventArgs>(panel, "SlotSelected", menu,
                "SaveSelectSlotSelectedHandler", args => Guard(args.Id));
            var backup = new EventGate<BackupSaveSelectedEventArgs>(panel, "BackupSelected", menu,
                "SaveSelectBackupSelectedHandler", args => Guard(args.Id));
            var create = new EventGate<CreateSaveEventArgs>(creation, "NewSaveRequested", menu,
                "GamemodeSelectionNewSaveRequestedHandler", _ => GuardNew());
            _checks.Add(() => normal.IsIntact);
            _checks.Add(() => backup.IsIntact);
            _checks.Add(() => create.IsIntact);
            menu.QuitRequested += (_, _) => ProfileRuntime.BeginShutdown();
            // Resolve account identity now, before enabling any character entry controls.
            _ = Context();
            RefreshAssignments();
            AddManageButton(menu);
            menu.ProcessMode = Node.ProcessModeEnum.Inherit;
            Log.Stage("profile save guards armed (normal, other revisions, backups, creation)");
            ProfileRuntime.MenuReady();
        }
        catch (Exception ex) { Fail(ex); }
    }

    bool Guard(Guid id)
    {
        try
        {
            if (!Healthy()) return false;
            return ProfileRuntime.AllowSave(Context(), id);
        }
        catch (Exception ex) { ProfileRuntime.ShowError(ex.Message); return false; }
    }

    bool GuardNew()
    {
        try { return Healthy() && ProfileRuntime.AllowNew(Context()); }
        catch (Exception ex) { ProfileRuntime.ShowError(ex.Message); return false; }
    }

    bool Healthy()
    {
        if (_failed) return false;
        if (_checks.Count != 3 || _checks.Any(check => !check()))
        {
            Fail(new NotSupportedException("The game's save-selection event wiring changed. Restart without optional mods; character entry is blocked."));
            return false;
        }
        return true;
    }

    public void Poll()
    {
        foreach (SaveHeaderView old in _badges.Keys.Where(x => !GodotObject.IsInstanceValid(x)).ToArray()) _badges.Remove(old);
        if (_menu == null || !GodotObject.IsInstanceValid(_menu) || !Healthy()) return;
        try { RefreshAssignments(); TryAutoContinue(); }
        catch (Exception ex) { Fail(ex); }
    }
    static void AddManageButton(MainMenuView menu)
    {
        if (menu.GetNodeOrNull("LoaderManageLayer") != null) return;
        var layer = new CanvasLayer { Name = "LoaderManageLayer", Layer = 50 };
        menu.AddChild(layer);
        var button = new Button { Name = "LoaderManageProfiles", Text = "Mod Profiles", TooltipText = "Create and edit mod profiles (F1)" };
        layer.AddChild(button);
        button.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        button.OffsetLeft = -180; button.OffsetRight = -16; button.OffsetTop = 16; button.OffsetBottom = 52;
        button.Pressed += () => ProfileRuntime.ShowAssignments();
    }
    // After a profile restart, press Play on the requested character, but only if exactly one card matches.
    void TryAutoContinue()
    {
        if (_autoTarget is not Guid target) return;
        SaveHeaderView[] views = Descendants(_menu!).OfType<SaveHeaderView>().Where(v => Member<Guid>(v, "SaveId") == target).ToArray();
        if (views.Length == 1)
        {
            BaseButton play = Member<BaseButton>(views[0], "LoadButton");
            _autoTarget = null;
            if (play.Disabled) { ProfileRuntime.AutoContinueFinished(false); return; }
            Log.Write($"Opening requested character {target} after profile restart.");
            ProfileRuntime.AutoContinueFinished(true);
            play.EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (views.Length > 1 || ++_autoPolls > 40)
        {
            _autoTarget = null;
            Log.Write($"Automatic character open skipped ({views.Length} matching cards).");
            ProfileRuntime.AutoContinueFinished(false);
        }
    }

    void RefreshAssignments()
    {
        if (ProfileRuntime.Store.Error != null) return;
        string context = Context();
        ProfileRuntime.Store.EnsureAssignments(SaveManager.StoredSaves.Keys.Select(id => Key(context, id)));
        foreach (SaveHeaderView view in Descendants(_menu!).OfType<SaveHeaderView>())
        {
            Guid id = Member<Guid>(view, "SaveId");
            if (id == Guid.Empty) continue;
            string profile = ProfileRuntime.Store.Assignment(Key(context, id));
            if (!_badges.TryGetValue(view, out OptionButton? select))
            {
                var play = Member<BaseButton>(view, "LoadButton");
                var row = play.GetParent();
                Log.Write("Profile card controls attached to " + row.GetType().Name);
                select = new OptionButton { Name = "LoaderSaveProfile", CustomMinimumSize = new Vector2(220, 30) };
                row.AddChild(select);
                OptionButton picker = select;
                // SaveHeaderView objects are pooled: read identity when picked, never capture an old UUID.
                select.ItemSelected += index => Picked(view, picker, (int)index);
                _badges.Add(view, select);
            }
            if (select.GetPopup().Visible) continue;
            string[] ids = ProfileRuntime.SortedProfileIds();
            bool target = ProfileRuntime.PendingTarget == Key(context, id);
            bool restart = ProfileRuntime.NeedsRestart(profile);
            string signature = string.Join("|", ids.Select(x => x + ":" + ProfileRuntime.Store.Current.Profiles[x].Name)) + $"#{profile}#{target}#{restart}";
            if (_signatures.TryGetValue(view, out string? old) && old == signature) continue;
            _signatures[view] = signature;
            _ids[view] = ids;
            select.Clear();
            foreach (string pid in ids)
            {
                string label = ProfileRuntime.Store.Current.Profiles[pid].Name;
                if (pid == profile) label = (target ? "▶ " : "") + "Mod profile: " + label + (restart ? " (restart)" : "");
                select.AddItem(label);
            }
            int index = Array.IndexOf(ids, profile);
            if (index < 0) { select.AddItem("Mod profile: missing"); select.SetItemDisabled(ids.Length, true); index = ids.Length; }
            select.AddSeparator();
            select.AddItem("Manage profiles…");
            select.Select(index);
            select.TooltipText = restart ? "This profile needs a different mod set. The game restarts when you press Play." : "Mod profile for this character.";
        }
    }
    void Picked(SaveHeaderView view, OptionButton select, int index)
    {
        try
        {
            _signatures.Remove(view);
            if (index == select.ItemCount - 1) { ProfileRuntime.ShowAssignments(); return; }
            string[] ids = _ids[view];
            if (index >= ids.Length) return;
            ProfileRuntime.Store.Assign(Key(Context(), Member<Guid>(view, "SaveId")), ids[index]);
        }
        catch (Exception ex) { ProfileRuntime.ShowError(ex.Message); }
    }
    void Fail(Exception error)
    {
        _failed = true;
        if (_menu != null && GodotObject.IsInstanceValid(_menu)) _menu.ProcessMode = Node.ProcessModeEnum.Disabled;
        ProfileRuntime.IntegrationError = "Save-selection compatibility check failed: " + error.Message;
        Log.Write(ProfileRuntime.IntegrationError);
        ProfileRuntime.ShowError(ProfileRuntime.IntegrationError);
    }

    internal static IEnumerable<Node> Descendants(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            yield return child;
            foreach (Node nested in Descendants(child)) yield return nested;
        }
    }

    internal static T Member<T>(object target, string name)
    {
        for (Type? t = target.GetType(); t != null; t = t.BaseType)
        {
            PropertyInfo? property = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null) return (T)property.GetValue(target)!;
        }
        throw new NotSupportedException("Missing game member: " + name);
    }

    public static string Context()
    {
        string root = PlatformManager.CurrentPlatform.SavePath.RootPath;
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("The game's account save path is not ready.");
        // The local/Steam save path is the primary storage context. When signed in
        // to Melvor Cloud, add its user ID so another cloud login cannot inherit assignments.
        string account = "local";
        Type auth = typeof(SaveManager).Assembly.GetType("A.u")
            ?? throw new NotSupportedException("Cloud account adapter is unavailable.");
        var active = auth.GetMethod("C", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)
            ?? throw new NotSupportedException("Cloud login-state adapter is unavailable.");
        if ((bool)active.Invoke(null, null)!)
        {
            object state = auth.GetMethod("A", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)!.Invoke(null, null)!;
            string? user = null;
            for (Type? type = state.GetType(); type != null; type = type.BaseType)
                foreach (FieldInfo field in type.GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    object? value = field.GetValue(state);
                    Type sessionType = field.FieldType;
                    if (sessionType.FullName == "A.W" && value != null)
                    {
                        MethodInfo getSession = sessionType.GetMethod("A", Type.EmptyTypes)!;
                        sessionType = getSession.ReturnType;
                        value = getSession.Invoke(value, null);
                    }
                    if (sessionType.FullName == "Nakama.ISession" && value != null)
                        user = sessionType.GetProperty("UserId")?.GetValue(value) as string ?? user;
                }
            if (string.IsNullOrWhiteSpace(user)) throw new NotSupportedException("Cannot identify the active cloud account. Character entry is blocked.");
            account = "cloud:" + user;
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + account)));
    }

    public static string Key(string context, Guid id) => context + ":" + id.ToString("D");
}
