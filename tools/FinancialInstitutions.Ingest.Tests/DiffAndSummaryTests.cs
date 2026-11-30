using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Normalization;
using FinancialInstitutions.Ingest.Notice;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Snapshot;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

public class SnapshotDiffTests
{
    internal static IReadOnlyList<FinancialInstitution> Load(string csv) =>
        EntityNormalizer.Normalize(CsvReader.Parse(Fixtures.Bytes(csv)));

    [Fact]
    public void Identical_snapshots_have_no_changes()
    {
        var changes = SnapshotDiff.Compare(Load("raw.csv"), Load("raw.csv"), rawChanged: false);

        Assert.False(changes.HasChanges);
        Assert.False(changes.HasEntityChanges);
    }

    [Fact]
    public void Detects_added_removed_and_changed_entities_by_type_and_code()
    {
        var changes = SnapshotDiff.Compare(Load("raw.csv"), Load("raw-changed.csv"), rawChanged: true);

        Assert.Equal("1:12", Assert.Single(changes.Added).Key);
        Assert.Equal("4:12", Assert.Single(changes.Removed).Key);
        Assert.Equal(["1:1", "5:6"], changes.Changed.Select(c => c.Key));

        var rep = Assert.Single(changes.Changed[0].Fields);
        Assert.Equal(new FieldChange("legalRepresentative", "JOSÉ GÓMEZ", "MARTA GÓMEZ"), rep);
        Assert.Equal("email", Assert.Single(changes.Changed[1].Fields).Property);
    }

    [Fact]
    public void Same_code_under_a_different_type_is_a_different_entity()
    {
        var before = new[] { Entity(1, 5, "A") };
        var after = new[] { Entity(4, 5, "A") };

        var changes = SnapshotDiff.Compare(before, after, rawChanged: true);

        Assert.Single(changes.Added);
        Assert.Single(changes.Removed);
        Assert.Empty(changes.Changed);
    }

    [Fact]
    public void Value_becoming_null_is_a_change()
    {
        var before = new[] { Entity(1, 1, "A") with { Website = "www.a.example" } };
        var after = new[] { Entity(1, 1, "A") with { Website = null } };

        var field = Assert.Single(Assert.Single(SnapshotDiff.Compare(before, after, false).Changed).Fields);

        Assert.Equal(new FieldChange("website", "www.a.example", null), field);
    }

    [Fact]
    public void Raw_only_change_still_counts_so_the_raw_file_stays_faithful()
    {
        var changes = SnapshotDiff.Compare(Load("raw.csv"), Load("raw.csv"), rawChanged: true);

        Assert.True(changes.HasChanges);
        Assert.False(changes.HasEntityChanges);
    }

    [Fact]
    public void Results_are_sorted_regardless_of_input_order()
    {
        var before = Array.Empty<FinancialInstitution>();
        var after = new[] { Entity(128, 1, "C"), Entity(1, 10, "B"), Entity(1, 2, "A") };

        Assert.Equal(["1:2", "1:10", "128:1"], SnapshotDiff.Compare(before, after, true).Added.Select(e => e.Key));
    }

    internal static FinancialInstitution Entity(int type, int code, string name) =>
        new() { EntityTypeCode = type, EntityCode = code, LegalName = name };
}

public class ChangeSummaryWriterTests
{
    private static SnapshotMetadata Metadata(IReadOnlyList<FinancialInstitution> entities, string sha) =>
        IngestRunner.BuildMetadata(DatasetMetadata.Parse(Fixtures.Text("metadata.json")), sha, entities,
            new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Changed_summary_puts_in_scope_changes_first_and_shows_counts()
    {
        var before = SnapshotDiffTests.Load("raw.csv");
        var after = SnapshotDiffTests.Load("raw-changed.csv");
        var changes = SnapshotDiff.Compare(before, after, true);

        var md = ChangeSummaryWriter.Changed(changes, Metadata(before, "old"), Metadata(after, "new"));

        var inScope = md.IndexOf("### In scope", StringComparison.Ordinal);
        var other = md.IndexOf("### Other supervised entities", StringComparison.Ordinal);
        Assert.True(inScope > 0 && other > inScope);

        var inScopeSection = md[inScope..other];
        Assert.Contains("**Added (1)**", inScopeSection);
        Assert.Contains("**Removed (1)**", inScopeSection);
        Assert.Contains("`legalRepresentative`: `JOSÉ GÓMEZ` → `MARTA GÓMEZ`", inScopeSection);
        Assert.Contains("`email`", md[other..]);

        Assert.Contains("| Bank (`1`) | 4 | 5 |", md);
        Assert.Contains("| Financing company (`4`) | 4 | 3 |", md);
        Assert.Contains("| **In scope** | **12** | **12** |", md);
        Assert.Contains("CC BY-SA 4.0", md);
        Assert.Contains("2026-11-27T13:00:04Z", md);
    }

    [Fact]
    public void Pipes_in_values_are_escaped_in_tables()
    {
        var before = SnapshotDiffTests.Load("raw.csv");
        var after = SnapshotDiffTests.Load("raw-changed.csv");

        var md = ChangeSummaryWriter.Changed(SnapshotDiff.Compare(before, after, true), Metadata(before, "a"), Metadata(after, "b"));

        Assert.Contains("BANCO DIGITAL \\| NUEVO S.A.", md);
    }

    [Fact]
    public void Raw_only_change_is_explained()
    {
        var entities = SnapshotDiffTests.Load("raw.csv");

        var md = ChangeSummaryWriter.Changed(SnapshotDiff.Compare(entities, entities, true), Metadata(entities, "a"), Metadata(entities, "b"));

        Assert.Contains("no normalized value changed", md);
        Assert.Equal(2, md.Split("No changes.").Length - 1);
    }

    [Fact]
    public void Bootstrap_summary_lists_current_counts_only()
    {
        var md = ChangeSummaryWriter.Bootstrap(Metadata(SnapshotDiffTests.Load("raw.csv"), "sha"));

        Assert.Contains("initial snapshot", md);
        Assert.Contains("| Bank (`1`) | 4 |", md);
        Assert.Contains("| All supervised entities | 15 |", md);
    }

    [Fact]
    public void Failure_summary_lists_problems_and_says_nothing_was_written()
    {
        var md = ChangeSummaryWriter.Failure("schema change", ["one", "two"], DateTimeOffset.UnixEpoch, "Do this.");

        Assert.Contains("Nothing was written", md);
        Assert.Contains("- one\n", md.Replace("\r\n", "\n"));
        Assert.Contains("Do this.", md);
    }

    [Fact]
    public void Long_summaries_are_capped_below_the_github_body_limit()
    {
        var huge = string.Join("\n", Enumerable.Range(0, 20_000).Select(i => $"line {i}"));

        var capped = ChangeSummaryWriter.Cap(huge);

        Assert.True(capped.Length <= ChangeSummaryWriter.MaxLength);
        Assert.Contains("Summary truncated", capped);
        Assert.Equal("short", ChangeSummaryWriter.Cap("short"));
    }

    [Theory]
    [InlineData(null, "—")]
    [InlineData("a|b", "a\\|b")]
    [InlineData("a\nb", "a b")]
    public void Cell_escaping(string? input, string expected)
    {
        Assert.Equal(expected, ChangeSummaryWriter.Cell(input));
    }
}

public class NoticeUpdaterTests
{
    [Fact]
    public void Replaces_only_the_lines_between_the_markers()
    {
        var notice = TempRepo.NoticeTemplate.Replace("\r\n", "\n");

        var updated = NoticeUpdater.Update(notice, SourceInfo.SourceSlug, "2026-11-27T13:00:04Z", "2026-11-29T21:40:00Z");

        Assert.Contains("Source last updated: 2026-11-27T13:00:04Z\nLast retrieved:      2026-11-29T21:40:00Z\n<!-- END", updated);
        Assert.StartsWith("NOTICE\n\nSource: Superintendencia Financiera de Colombia\n<!-- BEGIN", updated);
        Assert.EndsWith("Other sources follow.\n", updated);
        Assert.DoesNotContain("not yet retrieved", updated);
    }

    [Fact]
    public void Is_idempotent()
    {
        var once = NoticeUpdater.Update(TempRepo.NoticeTemplate, SourceInfo.SourceSlug, "a", "b");

        Assert.Equal(once, NoticeUpdater.Update(once, SourceInfo.SourceSlug, "a", "b"));
    }

    [Fact]
    public void Preserves_crlf_files()
    {
        var crlf = TempRepo.NoticeTemplate.Replace("\r\n", "\n").Replace("\n", "\r\n");

        var updated = NoticeUpdater.Update(crlf, SourceInfo.SourceSlug, "a", "b");

        Assert.Contains("Source last updated: a\r\nLast retrieved:      b\r\n", updated);
    }

    [Theory]
    [InlineData("no markers at all")]
    [InlineData("<!-- END sfc-entidades-vigiladas dates -->\n<!-- BEGIN sfc-entidades-vigiladas dates -->\n")]
    [InlineData("<!-- BEGIN sfc-entidades-vigiladas dates --><!-- END sfc-entidades-vigiladas dates -->")]
    public void Missing_or_malformed_markers_throw(string notice)
    {
        Assert.Throws<NoticeFormatException>(() => NoticeUpdater.Update(notice, SourceInfo.SourceSlug, "a", "b"));
    }
}
