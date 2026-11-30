using FinancialInstitutions.Ingest.Models;

namespace FinancialInstitutions.Ingest.Snapshot;

public sealed record FieldChange(string Property, string? OldValue, string? NewValue);

public sealed record EntityChange(FinancialInstitution Before, FinancialInstitution After, IReadOnlyList<FieldChange> Fields)
{
    public string Key => After.Key;
}

public sealed record ChangeSet(
    IReadOnlyList<FinancialInstitution> Added,
    IReadOnlyList<FinancialInstitution> Removed,
    IReadOnlyList<EntityChange> Changed,
    bool RawChanged)
{
    public bool HasEntityChanges => Added.Count > 0 || Removed.Count > 0 || Changed.Count > 0;

    /// <summary>
    /// True when anything in the snapshot would change. A byte change in <c>raw.csv</c> with no
    /// normalized difference (e.g. whitespace the normalizer trims) still counts, so the committed
    /// raw file and its SHA-256 always match what the source served.
    /// </summary>
    public bool HasChanges => HasEntityChanges || RawChanged;
}

/// <summary>
/// Compares two snapshots keyed by <c>EntityTypeCode:EntityCode</c>. Results are sorted by entity
/// type and code; field changes follow the property order of <see cref="FinancialInstitution"/>.
/// </summary>
public static class SnapshotDiff
{
    private static readonly (string Property, Func<FinancialInstitution, string?> Get)[] ComparedFields =
    [
        ("legalName", e => e.LegalName),
        ("address", e => e.Address),
        ("cityName", e => e.CityName),
        ("taxId", e => e.TaxId),
        ("legalRepresentativeTitle", e => e.LegalRepresentativeTitle),
        ("legalRepresentative", e => e.LegalRepresentative),
        ("email", e => e.Email),
        ("website", e => e.Website),
    ];

    public static ChangeSet Compare(
        IReadOnlyCollection<FinancialInstitution> previous,
        IReadOnlyCollection<FinancialInstitution> current,
        bool rawChanged)
    {
        var before = previous.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var after = current.ToDictionary(e => e.Key, StringComparer.Ordinal);

        var added = current.Where(e => !before.ContainsKey(e.Key));
        var removed = previous.Where(e => !after.ContainsKey(e.Key));

        var changed = new List<EntityChange>();
        foreach (var entity in current)
        {
            if (!before.TryGetValue(entity.Key, out var old))
            {
                continue;
            }

            var fields = ComparedFields
                .Where(f => !string.Equals(f.Get(old), f.Get(entity), StringComparison.Ordinal))
                .Select(f => new FieldChange(f.Property, f.Get(old), f.Get(entity)))
                .ToList();

            if (fields.Count > 0)
            {
                changed.Add(new EntityChange(old, entity, fields));
            }
        }

        return new ChangeSet(
            Normalization.EntityNormalizer.Sort(added),
            Normalization.EntityNormalizer.Sort(removed),
            changed.OrderBy(c => c.After.EntityTypeCode).ThenBy(c => c.After.EntityCode).ToList(),
            rawChanged);
    }
}
