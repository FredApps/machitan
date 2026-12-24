using System;
using System.Globalization;
using System.IO;

namespace Machitan.Core;

/// <summary>
/// Keeps a timestamped copy of a file that could not be read, in the data folder, named
/// name.unreadable-yyyyMMdd-HHmmss.json. No copy is made when the newest one already holds
/// the same bytes, so a bad file that stays in place adds nothing on each launch.
/// </summary>
internal static class UnreadableCopy
{
    /// <summary>
    /// Copies the file into the data folder unless the newest copy has the same bytes. Returns
    /// the new copy's file name, or null when none was made.
    /// </summary>
    internal static string? KeepIfNew(string file)
    {
        string prefix = Path.GetFileNameWithoutExtension(file) + ".unreadable-";
        byte[] current = File.ReadAllBytes(file);

        string? newest = null;
        foreach (string copy in Directory.GetFiles(AppPaths.DataFolder, prefix + "*.json"))
        {
            // The stamp sorts as text, so the newest copy has the greatest name.
            if (newest is null || string.CompareOrdinal(Path.GetFileName(copy), Path.GetFileName(newest)) > 0)
            {
                newest = copy;
            }
        }

        if (newest is not null && File.ReadAllBytes(newest).AsSpan().SequenceEqual(current))
        {
            return null;
        }

        string name = prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json";
        File.Copy(file, Path.Combine(AppPaths.DataFolder, name), overwrite: true);
        return name;
    }
}