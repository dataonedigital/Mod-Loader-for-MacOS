using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace MelvorModLoader;

/// <summary>Starts Godot's managed game code, then the loader.</summary>
internal static class Bootstrap
{
    const string GameAssembly = "GamesByMalcs.Melvor2";

    public const string ProductName = "Mod Loader for MacOS";

    public static string LoaderDir = string.Empty;
    public static string GameRoot = string.Empty;
    public static string GameDataDir = string.Empty;
    public static string ModsDir = string.Empty;
    public static AssemblyLoadContext Alc = null!;

    static readonly List<string> ProbeDirs = new();
    static readonly HashSet<string> AllowedModFiles = new(StringComparer.Ordinal);

    public static string Version =>
        typeof(Bootstrap).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";

    /// <summary>~/Library/Application Support/MelvorModLoader on macOS. Kept for mod compatibility.</summary>
    public static string SupportDir()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length == 0) home = Environment.GetEnvironmentVariable("HOME") ?? string.Empty;
        return Path.Combine(home, "Library", "Application Support", "MelvorModLoader");
    }

    public static void Run(nint godotDllHandle, nint outManagedCallbacks, nint unmanagedCallbacks, int unmanagedCallbacksSize)
    {
        Assembly self = typeof(Bootstrap).Assembly;
        LoaderDir = Path.GetDirectoryName(Path.GetFullPath(self.Location))!;
        GameRoot = Path.GetDirectoryName(LoaderDir)!;
        ModsDir = PickModsDir();
        Log.StartNewSession(GameRoot);
        Log.Write($"{ProductName} {Version} starting (.NET {Environment.Version})");

        GameDataDir = LocateGameData();
        Log.Write($"Game data folder: {GameDataDir} ({RuntimeInformation.ProcessArchitecture})");

        Alc = AssemblyLoadContext.GetLoadContext(self)!;
        ProbeDirs.Add(GameDataDir);
        Alc.Resolving += Resolve;

        StartGodot(godotDllHandle, outManagedCallbacks, unmanagedCallbacks, unmanagedCallbacksSize);
        Log.Write("Game started");

        // Safe mode: create an empty file named "safe-mode" in ~/Library/Application Support/MelvorModLoader
        // to start the game with mods, Mod Viewer and the banner turned off.
        if (File.Exists(Path.Combine(SupportDir(), "safe-mode")))
        {
            Log.Write("Safe mode: mods and Mod Viewer are off. Delete the safe-mode file to turn them back on.");
            return;
        }

        Log.Stage("starting the loader");
        Loader.Begin();
    }

    // The same steps, in the same order, Godot generates as the entry point of every C# game,
    // with the game's assembly registered as the one holding its scripts. Kept out of line so
    // game types resolve lazily. Godot 4.8 (game 0.11.9) added Marshaling.Initialize: it reads
    // the engine's String/Array memory layout, and without it every string the engine hands to
    // C# is read at the wrong offsets (the game aborts right after the splash screen).
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void StartGodot(nint godotDllHandle, nint outManagedCallbacks, nint unmanagedCallbacks, int unmanagedCallbacksSize)
    {
        Godot.NativeInterop.NativeFuncs.Initialize(unmanagedCallbacks, unmanagedCallbacksSize);
        Log.Stage("native functions initialized");
        Godot.NativeInterop.Marshaling.Initialize();
        Log.Stage("marshaling initialized");
        DllImportResolver resolver = new Godot.NativeInterop.GodotDllImportResolver(godotDllHandle).OnResolveDllImport;
        NativeLibrary.SetDllImportResolver(typeof(Godot.GodotObject).Assembly, resolver);
        Log.Stage("import resolver set");
        Godot.Bridge.ManagedCallbacks.Create(outManagedCallbacks);
        Log.Stage("managed callbacks created");
        Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(typeof(GamesByMalcs.Melvor2.Game).Assembly);
        Log.Stage("game scripts registered");
    }

    static string PickModsDir()
    {
        string? custom = Environment.GetEnvironmentVariable("MACOS_MODLOADER_MODS")
                         ?? Environment.GetEnvironmentVariable("MELVOR_MODLOADER_MODS");
        if (!string.IsNullOrWhiteSpace(custom))
        {
            try { return Path.GetFullPath(custom!); } catch { return custom!; }
        }

        if (OperatingSystem.IsMacOS())
        {
            string mods = Path.Combine(SupportDir(), "mods");
            try { Directory.CreateDirectory(mods); } catch { }
            if (Directory.Exists(mods)) return mods;
        }

        return Path.Combine(GameRoot, "mods");
    }

    static string LocateGameData()
    {
        var roots = new List<string> { GameRoot };
        string parent = Path.GetDirectoryName(GameRoot) ?? string.Empty;
        if (parent.Length > 0)
        {
            roots.Add(Path.Combine(parent, "Resources"));
            roots.Add(Path.Combine(parent, "MacOS"));
        }

        // A universal game app has one data folder per architecture. Loading the other
        // architecture's assembly fails with FileLoadException, so prefer our own.
        string preferred = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "_arm64",
            Architecture.X64 => "_x86_64",
            _ => string.Empty,
        };

        string? fallback = null;
        string? universal = null;
        bool foundTopLevel = false;
        foreach (string root in roots)
        {
            if (!Directory.Exists(root)) continue;

            foreach (string candidate in GameDataDirs(root))
            {
                if (!File.Exists(Path.Combine(candidate, GameAssembly + ".dll"))) continue;
                foundTopLevel = true;
                if (preferred.Length > 0 && candidate.EndsWith(preferred, StringComparison.OrdinalIgnoreCase))
                    return candidate;
                if (candidate.Contains("_universal", StringComparison.OrdinalIgnoreCase))
                    universal ??= candidate;
                fallback ??= candidate;
            }
        }

        // Newer exports can move the data folder or give it a different suffix. Only scan
        // the app tree when the usual locations did not contain the game assembly.
        if (!foundTopLevel)
        {
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string candidate in GameDataDirsDeep(root))
                {
                    if (!File.Exists(Path.Combine(candidate, GameAssembly + ".dll"))) continue;
                    foundTopLevel = true;
                    if (preferred.Length > 0 && candidate.EndsWith(preferred, StringComparison.OrdinalIgnoreCase))
                        return candidate;
                    if (candidate.Contains("_universal", StringComparison.OrdinalIgnoreCase))
                        universal ??= candidate;
                    fallback ??= candidate;
                }
            }
        }

        if (universal != null)
        {
            Log.Write($"Using the universal game data folder ({RuntimeInformation.ProcessArchitecture}): {universal}");
            return universal;
        }

        if (fallback != null)
        {
            if (preferred.Length > 0)
                Log.Write($"Game data folder does not match this process ({RuntimeInformation.ProcessArchitecture}): {fallback}");
            return fallback;
        }

        throw new DirectoryNotFoundException(
            $"The game's data folder was not found ({GameAssembly}.dll). Install the loader into the game folder.");
    }

    static IEnumerable<string> GameDataDirs(string root)
    {
        string[] dirs;
        try { dirs = Directory.GetDirectories(root, "data_*"); }
        catch { yield break; }
        foreach (string dir in dirs) yield return dir;
    }

    static IEnumerable<string> GameDataDirsDeep(string root)
    {
        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(root, "data_GamesByMalcs.Melvor2*", SearchOption.AllDirectories);
        }
        catch
        {
            yield break;
        }

        foreach (string dir in dirs) yield return dir;
    }

    public static void AddProbeDir(string directory)
    {
        if (!ProbeDirs.Contains(directory)) ProbeDirs.Add(directory);
    }

    internal static void AllowModFiles(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            string full = Path.GetFullPath(file);
            string name = Path.GetFileName(full);
            if (name is "MelvorModLoader.dll" or "GodotSharp.dll" or "GamesByMalcs.Melvor2.dll")
                throw new InvalidDataException("A mod package must not bundle game/loader assemblies: " + full);
            AllowedModFiles.Add(full);
            AddProbeDir(Path.GetDirectoryName(full)!);
        }
    }

    static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        foreach (string directory in ProbeDirs)
        {
            string path = Path.Combine(directory, name.Name + ".dll");
            if (File.Exists(path) && (directory == GameDataDir || AllowedModFiles.Contains(Path.GetFullPath(path))))
                return context.LoadFromAssemblyPath(path);
        }

        return null;
    }
}
