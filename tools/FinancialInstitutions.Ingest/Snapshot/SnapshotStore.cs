using System.Security.Cryptography;

namespace FinancialInstitutions.Ingest.Snapshot;

/// <summary>
/// Reads and writes the committed snapshot in <c>data/sources/sfc-entidades-vigiladas/</c>.
/// Writes go to temporary files first and are moved into place only once every file is ready,
/// so a crash mid-write does not leave a half-updated snapshot.
/// </summary>
public sealed class SnapshotStore(string directory)
{
    public const string RawFile = "raw.csv";
    public const string EntitiesFile = "entities.json";
    public const string ScopeFile = "scope.json";
    public const string MetadataFile = "metadata.json";

    public string Directory { get; } = directory;

    public bool Exists => File.Exists(Path.Combine(Directory, EntitiesFile)) && File.Exists(Path.Combine(Directory, MetadataFile));

    public SnapshotFiles? Load()
    {
        if (!Exists)
        {
            return null;
        }

        var rawPath = Path.Combine(Directory, RawFile);
        return new SnapshotFiles(
            File.Exists(rawPath) ? File.ReadAllBytes(rawPath) : [],
            SnapshotSerializer.DeserializeEntities(File.ReadAllBytes(Path.Combine(Directory, EntitiesFile))),
            SnapshotSerializer.DeserializeMetadata(File.ReadAllBytes(Path.Combine(Directory, MetadataFile))));
    }

    /// <summary>Writes the four snapshot files plus any extra files (e.g. NOTICE) as one batch.</summary>
    public void Write(SnapshotFiles snapshot, IReadOnlyDictionary<string, byte[]>? extraFiles = null)
    {
        System.IO.Directory.CreateDirectory(Directory);

        var files = new Dictionary<string, byte[]>
        {
            [Path.Combine(Directory, RawFile)] = snapshot.RawCsv,
            [Path.Combine(Directory, EntitiesFile)] = SnapshotSerializer.SerializeEntities(snapshot.Entities),
            [Path.Combine(Directory, ScopeFile)] = SnapshotSerializer.SerializeScope(snapshot.Entities),
            [Path.Combine(Directory, MetadataFile)] = SnapshotSerializer.SerializeMetadata(snapshot.Metadata),
        };

        foreach (var (path, bytes) in extraFiles ?? new Dictionary<string, byte[]>())
        {
            files[path] = bytes;
        }

        var staged = new List<(string Temp, string Final)>();
        try
        {
            foreach (var (path, bytes) in files)
            {
                var temp = path + ".tmp";
                File.WriteAllBytes(temp, bytes);
                staged.Add((temp, path));
            }

            foreach (var (temp, final) in staged)
            {
                File.Move(temp, final, overwrite: true);
            }
        }
        finally
        {
            foreach (var (temp, _) in staged.Where(s => File.Exists(s.Temp)))
            {
                File.Delete(temp);
            }
        }
    }

    public static string Sha256Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
