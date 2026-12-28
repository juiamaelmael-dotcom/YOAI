namespace OfflineAIAssistant.Data;

/// <summary>Finds the numbered .sql files embedded in this library (for example 001_initial.sql).</summary>
public static class EmbeddedMigrations
{
    private const string Marker = ".Migrations.";

    public static IReadOnlyList<Migration> Load()
    {
        var assembly = typeof(EmbeddedMigrations).Assembly;
        var migrations = new List<Migration>();

        foreach (var resourceName in assembly.GetManifestResourceNames())
        {
            var index = resourceName.LastIndexOf(Marker, StringComparison.Ordinal);
            if (index < 0 || !resourceName.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var fileName = resourceName[(index + Marker.Length)..];   // e.g. "001_initial.sql"
            var underscore = fileName.IndexOf('_');
            if (underscore <= 0 || !int.TryParse(fileName[..underscore], out var version))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new StreamReader(stream);
            migrations.Add(new Migration(version, Path.GetFileNameWithoutExtension(fileName), reader.ReadToEnd()));
        }

        return migrations.OrderBy(m => m.Version).ToList();
    }
}