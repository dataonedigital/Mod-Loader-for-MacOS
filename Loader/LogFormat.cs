using System.Collections.Generic;
using System.Linq;
namespace MelvorModLoader;

/// <summary>Text shapes for profile-aware log lines. Kept free of game types so tests can cover them.</summary>
internal static class LogFormat
{
    public const string Rule = "============================================================";

    /// <summary>Prefix for every line a mod or the mod loader writes about a mod.</summary>
    public static string Prefix(string profile) => $"[Mod Profile: {profile}]";

    /// <summary>One-line startup summary: the profile and every mod loaded for it.</summary>
    public static string Summary(string profile, IReadOnlyList<string> mods) =>
        $"[ Mod Profile: {profile} ]  Loaded {mods.Count} {(mods.Count == 1 ? "mod" : "mods")}"
        + (mods.Count > 0 ? ": " + string.Join(", ", mods) : "");
}
