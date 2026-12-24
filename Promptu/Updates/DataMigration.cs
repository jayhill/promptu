using System;
using System.Globalization;
using System.IO;

namespace ZachJohnson.Promptu.Updates;

// Append one step per data-format change, independently of application versions.
// Steps must operate only on the supplied working copy and validate it before returning.
internal sealed record DataMigration(int Schema, Action<string> Apply)
{
    internal static readonly DataMigration[] Steps = [];

    private static string Marker(string root) => Path.Combine(root, "Config", "Promptu.schema");

    internal static int CurrentSchema(string root)
    {
        string marker = Marker(root);
        if (!File.Exists(marker)) return 0;
        if (int.TryParse(File.ReadAllText(marker).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int schema))
            return schema;
        throw new InvalidDataException("Invalid Promptu data schema. Restore Config/Promptu.schema from your backup.");
    }

    internal static void WriteSchema(string root, int version) =>
        File.WriteAllText(Marker(root), version.ToString(CultureInfo.InvariantCulture));
}
