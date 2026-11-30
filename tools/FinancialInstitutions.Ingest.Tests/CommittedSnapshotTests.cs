using System.Text.Json;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Normalization;
using FinancialInstitutions.Ingest.Notice;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Snapshot;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

/// <summary>
/// Checks the snapshot committed under <c>data/</c> is internally consistent, so a hand edit or a
/// bad merge is caught in CI. Runs on every PR that touches <c>data/**</c>. Reads files only.
/// </summary>
public class CommittedSnapshotTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly SnapshotStore Store = new(new IngestOptions(RepoRoot).SnapshotDirectory);

    private static SnapshotFiles Load() => Store.Load() ?? throw new InvalidOperationException($"No snapshot in {Store.Directory}");

    [Fact]
    public void Raw_csv_matches_the_recorded_sha256()
    {
        var snapshot = Load();

        Assert.Equal(snapshot.Metadata.RawSha256, SnapshotStore.Sha256Hex(snapshot.RawCsv));
    }

    [Fact]
    public void Entities_json_is_exactly_what_the_normalizer_produces_from_raw_csv()
    {
        var snapshot = Load();
        var regenerated = EntityNormalizer.Normalize(CsvReader.Parse(snapshot.RawCsv));

        Assert.Equal(
            SnapshotSerializer.SerializeEntities(regenerated),
            File.ReadAllBytes(Path.Combine(Store.Directory, SnapshotStore.EntitiesFile)));
    }

    [Fact]
    public void Scope_json_is_exactly_the_in_scope_subset()
    {
        var snapshot = Load();

        Assert.Equal(
            SnapshotSerializer.SerializeScope(snapshot.Entities),
            File.ReadAllBytes(Path.Combine(Store.Directory, SnapshotStore.ScopeFile)));
    }

    [Fact]
    public void Metadata_counts_and_columns_match_the_entities()
    {
        var snapshot = Load();
        var expected = SnapshotRowCounts.From(snapshot.Entities);

        Assert.Equal(expected.Total, snapshot.Metadata.RowCounts.Total);
        Assert.Equal(expected.ByEntityType, snapshot.Metadata.RowCounts.ByEntityType);
        Assert.Equal(expected.InScope, snapshot.Metadata.RowCounts.InScope);
        Assert.Equal(expected.InScopeByEntityType, snapshot.Metadata.RowCounts.InScopeByEntityType);
        Assert.Equal(ColumnMap.Columns, snapshot.Metadata.Columns);
        Assert.Equal(SourceInfo.DatasetId, snapshot.Metadata.DatasetId);
        Assert.Equal("CC_40_BY_SA", snapshot.Metadata.License.Id);
    }

    [Fact]
    public void Entity_json_uses_only_english_property_names()
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Store.Directory, SnapshotStore.EntitiesFile)));

        Assert.All(doc.RootElement.EnumerateArray(), e =>
            Assert.Equal(ColumnMap.Columns.Select(c => c.Property), e.EnumerateObject().Select(p => p.Name)));
    }

    [Fact]
    public void Notice_carries_the_snapshot_dates_between_markers()
    {
        var notice = File.ReadAllText(Path.Combine(RepoRoot, "NOTICE"));
        var metadata = Load().Metadata;

        Assert.Contains(NoticeUpdater.BeginMarker(SourceInfo.SourceSlug), notice);
        Assert.Contains($"Last retrieved:      {SnapshotSerializer.Format(metadata.RetrievedAt)}", notice);
        if (metadata.SourceRowsUpdatedAt is { } updated)
        {
            Assert.Contains($"Source last updated: {SnapshotSerializer.Format(updated)}", notice);
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NOTICE")) && Directory.Exists(Path.Combine(dir.FullName, "data")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate the repository root from " + AppContext.BaseDirectory);
    }
}
