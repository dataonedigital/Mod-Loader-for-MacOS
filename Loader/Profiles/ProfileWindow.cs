using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Saves;
using Godot;

namespace MelvorModLoader.Profiles;

// Loader-owned UI: still available when no external DLLs (including Mod Viewer) load.
internal sealed class ProfileWindow
{
    readonly SceneTree _tree;
    Window? _window;
    VBoxContainer _body = null!;
    string _editing = ProfileStore.None;
    string? _message;

    public ProfileWindow(SceneTree tree) { _tree = tree; }

    public void Toggle()
    {
        if (_window is { Visible: true }) _window.Hide();
        else ShowManager();
    }

    public void ShowManager(string? message = null, Guid? focus = null)
    {
        _message = message;
        EnsureWindow();
        Rebuild();
        _window!.PopupCentered(new Vector2I(900, 680));
    }

    void EnsureWindow()
    {
        if (_window != null && GodotObject.IsInstanceValid(_window)) return;
        _window = new Window
        {
            Title = "Mod Profiles", Size = new Vector2I(900, 680), MinSize = new Vector2I(650, 450),
            Transient = true, WrapControls = false,
        };
        _window.CloseRequested += () => _window.Hide();
        _tree.Root.AddChild(_window);
        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 16);
        _window.AddChild(margin);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        margin.AddChild(scroll);
        _body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_body);
    }

    void Rebuild()
    {
        foreach (Node child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }
        ResolvedProfile session = ProfileRuntime.Session;
        Label(_body, $"Active session: {session.Name} · {Loader.LoadedMods.Count} external {(Loader.LoadedMods.Count == 1 ? "mod" : "mods")} loaded", 20);
        Label(_body, "A different mod set needs a restart. No Mods loads zero external DLLs; profile controls remain available.");
        var seamless = new CheckBox
        {
            Text = "Seamless profile switching (experimental)", ButtonPressed = ProfileRuntime.Settings.SeamlessSwitching,
            TooltipText = "Opens a second copy of the game and closes this one once it is ready, instead of closing first. Falls back to the normal restart if anything fails.",
        };
        seamless.Toggled += on => Try(() => { ProfileRuntime.Settings.SeamlessSwitching = on; ProfileRuntime.Settings.Save(ProfileRuntime.DirectoryPath); });
        _body.AddChild(seamless);
        string? error = ProfileRuntime.Store.Error ?? ProfileRuntime.IntegrationError ?? ProfileRuntime.SessionError ?? _message;
        if (error != null)
        {
            Label label = Label(_body, error);
            label.Modulate = new Color(1f, 0.7f, 0.45f);
        }
        if (ProfileRuntime.Store.Error != null)
        {
            AddButton(_body, "Restore last-known-good profile configuration", () =>
            {
                ProfileRuntime.Store.RestoreLastGood();
                _message = "Configuration restored. Restart with the required profile before playing.";
                Refresh();
            });
            AddFooter();
            return;
        }

        Label(_body, "Assign a profile to each character with the dropdown on its card. Unassigned and new characters use No Mods.");
        _body.AddChild(new HSeparator());
        BuildPanels();
        _body.AddChild(new HSeparator());
        Label(_body, "Edit profiles", 18);
        BuildEditor();
        AddFooter();
    }

    // One button per window registered by the mods loaded in this session, like Mod Viewer's list.
    void BuildPanels()
    {
        Label(_body, "Mod windows in this session", 18);
        ModWindow[] panels = Hotkeys.Windows.Where(x => x.Mod != "MelvorModLoader").OrderBy(x => x.Mod, StringComparer.OrdinalIgnoreCase).ToArray();
        if (panels.Length == 0)
        {
            Label(_body, "The loaded mods have no windows.");
            return;
        }
        Label(_body, GameAccess.CurrentGame == null
            ? "Most mod windows need a character open. Open one, then press its key or click its button here."
            : "Click a button to show or hide that mod's window, or press the key shown.");
        foreach (ModWindow panel in panels)
            AddButton(_body, $"{panel.Mod} · {panel.Title}   [{panel.KeyLabel}]", () => { _window!.Hide(); panel.Press(); });
    }
    void BuildEditor()
    {
        var toolbar = new HBoxContainer();
        _body.AddChild(toolbar);
        string[] ids = SortedProfileIds();
        if (!ids.Contains(_editing)) _editing = ProfileStore.None;
        var select = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (string id in ids) select.AddItem(ProfileRuntime.Store.Current.Profiles[id].Name);
        select.Select(Array.IndexOf(ids, _editing));
        select.ItemSelected += index => { _editing = ids[(int)index]; Refresh(); };
        toolbar.AddChild(select);
        AddButton(toolbar, "New profile", () =>
        {
            string name = "New profile";
            int suffix = 2;
            while (ProfileRuntime.Store.Current.Profiles.Values.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                name = "New profile " + suffix++;
            _editing = ProfileRuntime.Store.SaveProfile(null, name, Array.Empty<string>());
            Refresh();
        });
        ModProfile profile = ProfileRuntime.Store.Current.Profiles[_editing];
        var name = new LineEdit { Text = profile.Name, PlaceholderText = "Profile name", MaxLength = 80, Editable = _editing != ProfileStore.None };
        _body.AddChild(name);
        if (_editing == ProfileStore.None)
        {
            Label(_body, "No Mods is built in. Its mod list is permanently empty.");
            return;
        }
        var choices = new Dictionary<string, CheckBox>(StringComparer.Ordinal);
        bool inventoryHealthy = true;
        try
        {
            Dictionary<string, ModPackage> inventory = ModCatalog.Scan(Bootstrap.ModsDir);
            foreach (string key in inventory.Keys.Union(profile.Packages).OrderBy(x => x, StringComparer.Ordinal))
            {
                bool exists = inventory.TryGetValue(key, out var package);
                var check = new CheckBox
                {
                    Text = key + (exists ? "" : " (missing/unavailable)"), ButtonPressed = profile.Packages.Contains(key),
                    TooltipText = exists ? package!.Directory : "Remove this selection or reinstall the package.",
                };
                choices.Add(key, check);
                _body.AddChild(check);
            }
            if (inventory.Count == 0) Label(_body, "No optional mod packages found.");
        }
        catch (Exception ex) { Label(_body, "Mod inventory error: " + ex.Message); inventoryHealthy = false; }
        Label(_body, "Mod Viewer is excluded: its enable/disable controls conflict with profiles. Use this window and the mod-panel buttons instead.\nDependencies are checked when declared in loader-profile.json; older mods may have undeclared requirements.");
        var actions = new HBoxContainer();
        _body.AddChild(actions);
        Button save = AddButton(actions, "Save profile", () =>
        {
            string[] packages = choices.Where(pair => pair.Value.ButtonPressed).Select(pair => pair.Key).ToArray();
            // Validate a draft before committing, so missing dependencies don't silently persist.
            var draft = new ProfileDocument();
            draft.Profiles["draft"] = new ModProfile { Name = name.Text, Packages = packages.ToList() };
            _ = ModCatalog.Resolve(draft, "draft", ModCatalog.Scan(Bootstrap.ModsDir));
            ProfileRuntime.Store.SaveProfile(_editing, name.Text, packages);
            _message = "Profile saved. Running mods stay unchanged until a required restart.";
            Refresh();
        });
        save.Disabled = !inventoryHealthy;
        AddButton(actions, "Delete profile", () =>
        {
            ProfileRuntime.Store.DeleteProfile(_editing);
            _editing = ProfileStore.None;
            Refresh();
        });
    }

    public void OfferRestart(ResolvedProfile desired, string context, Guid? id)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Restart with " + desired.Name + "?",
            DialogText = $"Current session: {ProfileRuntime.Session.Name}\nRequired: {desired.Name}\n" +
                "Packages: " + (desired.Packages.Length == 0 ? "none" : string.Join(", ", desired.Packages.Select(p => p.Key))) +
                "\n\nThe character has not been opened. Restart through Steam to change mods.\n" +
                (id.HasValue ? "The character opens automatically after the restart." : "After restart, create the new character again. New characters use No Mods.") +
                (ProfileRuntime.SessionError != null ? "\n\nSession error: " + ProfileRuntime.SessionError : ""),
        };
        _tree.Root.AddChild(dialog);
        dialog.GetOkButton().Text = "Restart & Continue";
        dialog.Confirmed += () => Try(() => { ProfileRuntime.Restart(desired, context, id); dialog.QueueFree(); });
        dialog.Canceled += () => dialog.QueueFree();
        dialog.PopupCentered(new Vector2I(650, 300));
    }

    void AddFooter()
    {
        var row = new HBoxContainer();
        _body.AddChild(row);
        AddButton(row, "Refresh", Refresh);
        AddButton(row, "Open mods folder", () => OS.ShellOpen(Bootstrap.ModsDir));
        AddButton(row, "Open log", () => OS.ShellOpen(Log.FilePath));
        AddButton(row, "Close", () => _window!.Hide());
    }

    string[] SortedProfileIds() => ProfileRuntime.Store.Current.Profiles.Keys
        .OrderBy(id => id == ProfileStore.None ? 0 : 1)
        .ThenBy(id => ProfileRuntime.Store.Current.Profiles[id].Name, StringComparer.OrdinalIgnoreCase).ToArray();

    void Refresh() => Callable.From(Rebuild).CallDeferred();

    void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { _message = ex.Message; Log.Write("Profiles UI: " + ex); Refresh(); }
    }

    Button AddButton(Node parent, string text, Action action)
    {
        var button = new Button { Text = text };
        button.Pressed += () => Try(action);
        parent.AddChild(button);
        return button;
    }

    static Label Label(Node parent, string text, int size = 14)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", size);
        parent.AddChild(label);
        return label;
    }
}
