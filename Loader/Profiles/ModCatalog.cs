using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Reflection;

namespace MelvorModLoader.Profiles;

internal sealed record ModPackage(string Key, string Directory, string[] EntryDlls, string Hash, string[] Requires);
internal sealed record ResolvedProfile(string Id, string Name, ModPackage[] Packages, string Fingerprint);

internal static class ModCatalog
{
    public static bool ValidKey(string key) => !string.IsNullOrWhiteSpace(key) && key != "." && key != ".." &&
        key.IndexOfAny(new[] { '/', '\\', ':', '\0' }) < 0 && !Path.IsPathRooted(key);

    public static Dictionary<string, ModPackage> Scan(string root)
    {
        var packages = new Dictionary<string, ModPackage>(StringComparer.Ordinal);
        if (!System.IO.Directory.Exists(root)) return packages;
        AssertNotLink(root);
        foreach (string dir in System.IO.Directory.GetDirectories(root).OrderBy(x => x, StringComparer.Ordinal))
        {
            string key = Path.GetFileName(dir);
            AssertNotLink(dir);
            string[] dlls = System.IO.Directory.GetFiles(dir, "*.dll").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (dlls.Length == 0) continue;
            // Mod Viewer can move DLLs and disable frame handlers behind our back.
            // The built-in Profiles UI replaces it; arbitrary package names cannot bypass this check.
            if (dlls.Any(IsModViewer)) continue;
            packages.Add(key, Package(key, dir, dlls, PackageFiles(dir)));
        }
        foreach (string file in System.IO.Directory.GetFiles(root, "*.dll").OrderBy(x => x, StringComparer.Ordinal))
        {
            if (IsModViewer(file)) continue;
            string key = Path.GetFileName(file);
            if (!packages.TryAdd(key, Package(key, root, new[] { file }, new[] { file }, readManifest: false)))
                throw new InvalidDataException("Ambiguous mod package: " + key);
        }
        return packages;
    }

    static bool IsModViewer(string file)
    {
        if (Path.GetFileName(file).Equals("ModViewer.dll", StringComparison.OrdinalIgnoreCase)) return true;
        try { return AssemblyName.GetAssemblyName(file).Name?.Equals("ModViewer", StringComparison.OrdinalIgnoreCase) == true; }
        catch (BadImageFormatException) { return false; }
    }

    static IEnumerable<string> PackageFiles(string directory)
    {
        foreach (string entry in System.IO.Directory.EnumerateFileSystemEntries(directory))
        {
            AssertNotLink(entry);
            if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0)
            {
                foreach (string file in PackageFiles(entry)) yield return file;
            }
            else yield return entry;
        }
    }

    static ModPackage Package(string key, string dir, string[] dlls, IEnumerable<string> files, bool readManifest = true)
    {
        if (!ValidKey(key)) throw new InvalidDataException("Invalid package name: " + key);
        var hashes = new List<string>();
        foreach (string file in files.OrderBy(x => x, StringComparer.Ordinal))
        {
            AssertNotLink(file);
            string extension = Path.GetExtension(file).ToLowerInvariant();
            if (extension is not (".dll" or ".dylib" or ".so") && Path.GetFileName(file) != "loader-profile.json") continue;
            hashes.Add(Path.GetRelativePath(dir, file) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
        }
        string[] requires = Array.Empty<string>();
        string manifest = Path.Combine(dir, "loader-profile.json");
        if (readManifest && File.Exists(manifest))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            if (json.RootElement.TryGetProperty("requires", out var list))
                requires = list.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
            if (requires.Any(x => !ValidKey(x))) throw new InvalidDataException("Invalid dependency manifest: " + key);
        }
        return new(key, dir, dlls, Digest(string.Join("\n", hashes)), requires);
    }

    public static ResolvedProfile Resolve(ProfileDocument doc, string id, Dictionary<string, ModPackage> inventory)
    {
        if (!doc.Profiles.TryGetValue(id, out ModProfile? profile))
            throw new InvalidDataException("The assigned profile is missing. Choose another profile explicitly.");
        var keys = profile.Packages.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var packages = keys.Select(key => inventory.TryGetValue(key, out var package) ? package
            : throw new InvalidDataException("Selected mod is missing or unavailable: " + key)).ToArray();
        foreach (ModPackage package in packages)
            foreach (string dependency in package.Requires)
                if (!keys.Contains(dependency, StringComparer.Ordinal))
                    throw new InvalidDataException($"{package.Key} requires {dependency}. Add it to the profile.");
        // Flat DLLs share a physical folder. Do not let an excluded flat DLL be resolved
        // as an undeclared dependency from the root mods folder.
        return new(id, profile.Name, packages, Digest(string.Join("\n", packages.Select(p => p.Key + ":" + p.Hash))));
    }

    /// <summary>
    /// True when opening a character that uses <paramref name="profileId"/> needs a different mod set than the
    /// running session. Compares the packages, not the profile name, so two profiles with the same mods never restart.
    /// </summary>
    public static bool NeedsRestart(ProfileDocument doc, string profileId, ResolvedProfile session)
    {
        if (!doc.Profiles.TryGetValue(profileId, out ModProfile? profile)) return true;
        return !new HashSet<string>(profile.Packages, StringComparer.Ordinal)
            .SetEquals(session.Packages.Select(package => package.Key));
    }
    static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static void AssertNotLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked mod files/folders are not supported: " + path);
    }
}
