using FinancialInstitutions.Ingest.Models;

namespace FinancialInstitutions.Ingest.Snapshot;

/// <summary>Contents of <c>metadata.json</c>: provenance, licence, counts and schema of one snapshot.</summary>
public sealed record SnapshotMetadata
{
    public required string DatasetId { get; init; }
    public required string DatasetName { get; init; }
    public required string Publisher { get; init; }
    public required SnapshotSourceUrls SourceUrls { get; init; }
    public required SnapshotLicense License { get; init; }
    public required DateTimeOffset? SourceRowsUpdatedAt { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
    public required string RawSha256 { get; init; }
    public required SnapshotRowCounts RowCounts { get; init; }
    public required IReadOnlyList<ColumnMapping> Columns { get; init; }
}

public sealed record SnapshotSourceUrls(string Page, string Metadata, string Data, string? Publisher);

public sealed record SnapshotLicense(string Id, string Name, string? Url);

public sealed record SnapshotRowCounts(int Total, SortedDictionary<int, int> ByEntityType, int InScope, SortedDictionary<int, int> InScopeByEntityType)
{
    public static SnapshotRowCounts From(IReadOnlyCollection<FinancialInstitution> entities)
    {
        var byType = new SortedDictionary<int, int>(entities.GroupBy(e => e.EntityTypeCode).ToDictionary(g => g.Key, g => g.Count()));
        var inScope = new SortedDictionary<int, int>(Scope.EntityTypes.ToDictionary(t => t.Code, t => byType.GetValueOrDefault(t.Code)));
        return new SnapshotRowCounts(entities.Count, byType, inScope.Values.Sum(), inScope);
    }
}

/// <summary>Contents of <c>scope.json</c>: the in-scope entity types and their entities.</summary>
public sealed record ScopeSnapshot(IReadOnlyList<ScopeEntityType> EntityTypes, IReadOnlyList<FinancialInstitution> Entities);

public sealed record ScopeEntityType(int Code, string NameEs, string NameEn, int Count);

/// <summary>A snapshot as read from, or about to be written to, disk.</summary>
public sealed record SnapshotFiles(byte[] RawCsv, IReadOnlyList<FinancialInstitution> Entities, SnapshotMetadata Metadata);
