using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Godot;
using MelvorModLoader.Profiles;

namespace MelvorModLoader;

/// <summary>Loads mod DLLs and raises their per-frame event.</summary>
public static class Loader
{
    // Mod Viewer reaches into this field to find a mod's frame handler; keep the name and shape.
    static readonly List<(ModContext Owner, Action Handler)> s_frame = new();
    static readonly List<string> s_loaded = new();
    static SceneTree s_tree = null!;

    public static string Version => Bootstrap.Version;
    public static IReadOnlyList<string> LoadedMods => s_loaded;

    internal static void Begin() => Callable.From(Start).CallDeferred();

    static void Start()
    {
        try
        {
            s_tree = (SceneTree)Engine.GetMainLoop();
            Log.Stage("scene tree ready");
            ProfileRuntime.Initialize(s_tree);
            Hotkeys.Start();
            Log.Stage("hotkeys ready");
            LoadMods();
            Log.Stage("mods loaded");
            s_tree.ProcessFrame += EveryFrame;
            ShowBanner();
            Log.Stage("banner shown");

        }
        catch (Exception error)
        {
            Log.Write("Loader ERROR: " + error);
        }
    }

    static void LoadMods()
    {
        Log.ProfileName = ProfileRuntime.Session.Name;
        var files = ProfileRuntime.Session.Packages.SelectMany(package => package.EntryDlls).ToList();
        files.Sort(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (ProfileRuntime.SessionError != null) return;
            if (ProfileRuntime.Resolve(ProfileRuntime.Session.Id).Fingerprint != ProfileRuntime.Session.Fingerprint)
                throw new IOException("Profile files changed before loading. Restart required.");
            Bootstrap.AllowModFiles(ProfileRuntime.Session.Packages.SelectMany(package =>
                package.EntryDlls.Length == 1 && package.Directory == Bootstrap.ModsDir
                    ? package.EntryDlls
                    : Directory.GetFiles(package.Directory, "*.dll", SearchOption.AllDirectories)));
        }
        catch (Exception error)
        {
            ProfileRuntime.SessionError = "Mod preflight failed: " + error.Message;
            Log.Write(ProfileRuntime.SessionError);
            return;
        }

        foreach (string file in files)
        {
            try
            {
                Assembly assembly = Bootstrap.Alc.LoadFromAssemblyPath(file);
                foreach (Type type in assembly.GetTypes().Where(t =>
                             typeof(IMod).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface))
                {
                    string name = assembly.GetName().Name ?? Path.GetFileNameWithoutExtension(file);
                    var mod = (IMod)Activator.CreateInstance(type)!;
                    mod.OnLoad(new ModContext(name, Path.GetDirectoryName(file)!, s_tree));
                    s_loaded.Add(name);
                    Log.Write($"{LogFormat.Prefix(ProfileRuntime.Session.Name)} Loaded mod: {name} ({Path.GetFileName(file)})");
                }
            }
            catch (Exception error)
            {
                Exception shown = error is ReflectionTypeLoadException { LoaderExceptions.Length: > 0 } many
                    ? many.LoaderExceptions[0]!
                    : error;
                Log.Write($"{LogFormat.Prefix(ProfileRuntime.Session.Name)} FAILED mod: {Path.GetFileName(file)} -> {shown}");
                ProfileRuntime.SessionError = "A selected mod failed to initialize. Restart with a corrected profile before opening a character.";
            }
        }

        Log.Write(LogFormat.Rule);
        Log.Write(LogFormat.Summary(ProfileRuntime.Session.Name, s_loaded));
        if (ProfileRuntime.SessionError != null) Log.Write($"{LogFormat.Prefix(ProfileRuntime.Session.Name)} ERROR: {ProfileRuntime.SessionError}");
        Log.Write(LogFormat.Rule);
    }

    internal static void AddFrameHandler(ModContext owner, Action handler) => s_frame.Add((owner, handler));
    internal static void RemoveFrameHandler(Action handler) => s_frame.RemoveAll(entry => entry.Handler == handler);

    static void EveryFrame()
    {
        // Offline progress runs on the game's own thread with the tree paused.
        if (s_tree.Paused) return;

        try { Hotkeys.OnFrame(s_tree); }
        catch (Exception error) { Log.Write("Hotkeys: " + error.Message); }

        for (int i = 0; i < s_frame.Count; i++)
        {
            try
            {
                s_frame[i].Handler();
            }
            catch (Exception error)
            {
                s_frame[i].Owner.Log("Frame handler stopped after an error: " + error);
                s_frame.RemoveAt(i--);
            }
        }
    }

    static void ShowBanner()
    {
        var layer = new CanvasLayer { Layer = 128, Name = "ModLoaderForMacOSBanner" };
        var blue = new Color(0.42f, 0.72f, 1f);
        var label = new Label
        {
            Text = $"{ProfileRuntime.Session.Name} · {s_loaded.Count} external mod(s) · Profiles: F1",
            Modulate = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", blue);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        label.AddThemeConstantOverride("outline_size", 4);
        layer.AddChild(label);
        s_tree.Root.AddChild(layer);
        label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 12);

        Tween fade = label.CreateTween();
        fade.TweenInterval(13.5);
        fade.TweenProperty(label, "modulate:a", 0f, 1.5);
        fade.TweenCallback(Callable.From(layer.QueueFree));
    }

    internal static void ShowError(string message)
    {
        try
        {
            if (s_tree == null)
            {
                Log.Write("Loader ERROR: " + message);
                return;
            }

            var layer = new CanvasLayer { Layer = 129, Name = "ModLoaderForMacOSError" };
            var red = new Color(1f, 0.45f, 0.45f);
            var label = new Label
            {
                Text = message,
                Modulate = Colors.White,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            label.AddThemeFontSizeOverride("font_size", 16);
            label.AddThemeColorOverride("font_color", red);
            label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
            label.AddThemeConstantOverride("outline_size", 4);
            layer.AddChild(label);
            s_tree.Root.AddChild(layer);
            label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft,
                Control.LayoutPresetMode.Minsize, 12);

            Tween fade = label.CreateTween();
            fade.TweenInterval(25.0);
            fade.TweenProperty(label, "modulate:a", 0f, 1.5);
            fade.TweenCallback(Callable.From(layer.QueueFree));
        }
        catch (Exception error)
        {
            Log.Write($"Loader ERROR: {message} (could not show it: {error.Message})");
        }
    }
}
