using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TS3PackageFusion;

/// <summary>Niveau de certitude d'une mise à jour détectée.</summary>
public enum UpdateConfidence { Probable, Confident }

/// <summary>Un package qui paraît être une version plus ancienne d'un autre package de la liste.</summary>
public sealed record PackageUpdate(PackageDocument Older, PackageDocument Newer, UpdateConfidence Confidence, double SharedRatio, string Reason)
{
    public string SharedText => SharedRatio <= 0 ? L.T("aucune ressource commune", "no shared resources") : L.T($"{SharedRatio * 100:N0} % de ressources communes", $"{SharedRatio * 100:N0} % shared resources");
    public override string ToString() => L.T($"{Newer.Name} remplace {Older.Name} — {Reason}, {SharedText}", $"{Newer.Name} replaces {Older.Name} — {Reason}, {SharedText}");
}

/// <summary>
/// Repère les packages portant le même nom une fois les versions et suffixes de copie retirés.
/// Les noms simplement proches et les ressources communes ne suffisent pas à établir une mise à jour.
/// </summary>
public static class UpdateDetector
{
    // « v2 », « V 1.0 », « version 3 », « 1.1.2 » : ce qui distingue deux versions d'un même nom.
    private static readonly Regex VersionToken = new(
        @"(?<![a-z0-9])v(?:er|ersion)?[ ._-]?(\d+(?:[._-]\d+)*)(?![a-z0-9])|(?<![a-z0-9._-])(\d+(?:[._]\d+)+)(?![a-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // mots qui ne disent rien de l'identité du mod
    private static readonly Regex NoiseWord = new(
        @"\b(updated?|update|final|latest|fixed|copy|copie|nouveau|nouvelle|maj)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // suffixes de doublon : « (1) », « - 2 », « .package.package »
    private static readonly Regex DuplicateSuffix = new(@"\((\d+)\)\s*$|[ _-]+\d+\s*$", RegexOptions.Compiled);

    public static List<PackageUpdate> Find(IReadOnlyList<PackageDocument> packages)
    {
        var updates = new List<PackageUpdate>();
        if (packages.Count < 2) return updates;

        var items = packages.Select(package => new
        {
            Package = package,
            Name = Canonical(package.Name),
            Version = ParseVersion(package.Name),
            Keys = new HashSet<ResourceKey>(package.Entries.Select(e => e.Key))
        }).Where(item => item.Name.Length >= 4 && item.Version is not null).ToArray();

        foreach (var group in items.GroupBy(item => item.Name))
        {
            var members = group.ToArray();
            if (members.Length < 2) continue;
            var newest = members[0];
            foreach (var candidate in members.Skip(1))
                if (CompareVersions(candidate.Version, newest.Version) > 0) newest = candidate;
            foreach (var older in members)
            {
                // Equal or unversioned files cannot be ordered reliably by date or import order.
                if (CompareVersions(older.Version, newest.Version) >= 0) continue;
                updates.Add(new PackageUpdate(older.Package, newest.Package, UpdateConfidence.Probable,
                    SharedRatio(older.Keys, newest.Keys),
                    L.T($"version {Format(newest.Version)} au lieu de {Format(older.Version)}", $"version {Format(newest.Version)} instead of {Format(older.Version)}")));
            }
        }
        return updates.OrderBy(update => update.Newer.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static double SharedRatio(HashSet<ResourceKey> first, HashSet<ResourceKey> second)
    {
        var smaller = Math.Min(first.Count, second.Count);
        if (smaller == 0) return 0;
        return (double)first.Count(second.Contains) / smaller;
    }

    private static int CompareVersions(int[]? first, int[]? second)
    {
        if (first is null || second is null) return 0;
        for (var i = 0; i < Math.Max(first.Length, second.Length); i++)
        {
            var a = i < first.Length ? first[i] : 0;
            var b = i < second.Length ? second[i] : 0;
            if (a != b) return a.CompareTo(b);
        }
        return 0;
    }

    private static string Format(int[]? version) => version is null ? "?" : string.Join(".", version);

    /// <summary>Numéro de version lu dans le nom de fichier (le dernier rencontré, celui qui qualifie le mod).</summary>
    public static int[]? ParseVersion(string fileName)
    {
        var name = StripExtensions(fileName);
        int[]? result = null;
        foreach (Match match in VersionToken.Matches(name))
        {
            var digits = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            var parts = digits.Split('.', '_', '-').Select(part => int.TryParse(part, out var value) ? value : 0).ToArray();
            if (parts.Length > 0) result = parts;
        }
        return result;
    }

    /// <summary>Nom réduit à l'identité du mod : sans extension, version, mot creux ni ponctuation.</summary>
    public static string Canonical(string fileName)
    {
        var name = StripExtensions(fileName).ToLowerInvariant();
        name = VersionToken.Replace(name, " ");
        name = NoiseWord.Replace(name, " ");
        name = DuplicateSuffix.Replace(name, " ");
        var builder = new StringBuilder(name.Length);
        foreach (var character in name) if (char.IsLetterOrDigit(character)) builder.Append(character);
        return builder.ToString();
    }

    private static string StripExtensions(string fileName)
    {
        var name = fileName;
        // certains mods arrivent en « Mod.package.package »
        while (name.EndsWith(".package", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sims3pack", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);
        return name;
    }

}
