using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CreatureManager;

internal static class CreatureModifierDefaults
{
    internal const string VersionFile = "modifier-defaults-version.txt";
    private const string Pending = "pending-v2 ";
    private const string TimestampFormat = "yyyyMMdd-HHmmss-fffffff";

    // Only a local world host installs defaults. A completed install can be used read-only.
    internal static bool Install(string activePath, Func<string> buildDefaults, out string? backup)
    {
        backup = null;
        string directory = Path.GetDirectoryName(activePath)!;
        string marker = Path.Combine(directory, VersionFile);
        if (File.Exists(activePath) && VersionNumber(ReadMarker(marker)) >= 2) return false;

        // Keep the lock at a stable path across processes, including after an interrupted upgrade.
        string cache = Directory.CreateDirectory(Path.Combine(directory, "cache")).FullName;
        using var lease = new FileStream(Path.Combine(cache, "modifier-defaults.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        lease.Lock(0, 1);
        string state = ReadMarker(marker);
        int version = VersionNumber(state);
        if (version >= 2)
        {
            if (File.Exists(activePath)) return false;
            if (version > 2) throw new InvalidDataException($"Restoring modifier.yml requires defaults version {version}.");
            Publish(activePath, buildDefaults(), replace: false);
            return true;
        }

        if (version == 1)
        {
            string token = "new";
            if (File.Exists(activePath))
            {
                DateTime utc = DateTime.UtcNow;
                do
                {
                    token = utc.ToString(TimestampFormat, CultureInfo.InvariantCulture);
                    utc = utc.AddTicks(1);
                } while (File.Exists(BackupPath(directory, token)));
            }
            state = Pending + token;
            Publish(marker, state, File.Exists(marker));
        }
        if (!state.StartsWith(Pending, StringComparison.Ordinal))
            throw new InvalidDataException($"Unrecognized state in {marker}.");

        string pendingToken = state.Substring(Pending.Length);
        if (pendingToken != "new")
        {
            if (!DateTime.TryParseExact(pendingToken, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new InvalidDataException($"Invalid pending backup timestamp in {marker}.");
            backup = BackupPath(directory, pendingToken);
        }

        if (backup != null && !File.Exists(backup))
        {
            // Replace preserves the original bytes, including empty, malformed or non-UTF8 YAML.
            // If the original disappeared, Replace fails and the pending journal is retained.
            Publish(activePath, buildDefaults(), replace: true, backup: backup);
        }
        else if (!File.Exists(activePath))
        {
            Publish(activePath, buildDefaults(), replace: false);
        }
        // A pending backup and an active file mean the swap completed. Preserve subsequent edits.
        Publish(marker, "2", replace: true);
        return true;
    }

    private static string ReadMarker(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch (FileNotFoundException) { return "1"; }
    }

    private static int VersionNumber(string state) =>
        int.TryParse(state, NumberStyles.None, CultureInfo.InvariantCulture, out int version) ? version : 0;

    private static string BackupPath(string directory, string token) =>
        Path.Combine(directory, $"modifier.v1.{token}.yml.bak");

    private static void Publish(string path, string contents, bool replace, string? backup = null)
    {
        // The lock owns these same-directory staging paths. A retry can discard an incomplete stage.
        string stage = path + ".cm-v2.tmp";
        File.Delete(stage);
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(contents);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (replace) File.Replace(stage, path, backup);
            else File.Move(stage, path);
        }
        finally { File.Delete(stage); }
    }
}
