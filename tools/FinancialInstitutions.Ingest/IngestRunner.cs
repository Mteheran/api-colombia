using FinancialInstitutions.Ingest.Guards;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Normalization;
using FinancialInstitutions.Ingest.Notice;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Snapshot;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest;

/// <summary>Process exit codes. The scheduled workflow branches on these.</summary>
public enum IngestOutcome
{
    /// <summary>The source matches the committed snapshot. Nothing written.</summary>
    NoChange = 0,

    /// <summary>Unexpected error or bad arguments. Nothing written.</summary>
    Error = 1,

    /// <summary>Data changed (or the first snapshot was created). Snapshot and NOTICE dates written.</summary>
    Changed = 10,

    /// <summary>The source schema no longer matches <see cref="ColumnMap"/>. Nothing written.</summary>
    SchemaChange = 20,

    /// <summary>The source was unreachable, errored, or served an empty/truncated/inconsistent payload. Nothing written.</summary>
    SourceFailure = 30,
}

public sealed record IngestOptions(string RepoRoot, bool Bootstrap = false, bool DryRun = false)
{
    public string SnapshotDirectory => Path.Combine(RepoRoot, "data", "sources", SourceInfo.SourceSlug);
    public string NoticePath => Path.Combine(RepoRoot, "NOTICE");
}

public sealed record IngestResult(IngestOutcome Outcome, string Summary);

/// <summary>
/// One ingestion run: fetch → payload guard → parse → schema guard → normalize → count guard →
/// diff against the committed snapshot → write. Everything is computed in memory first; files are
/// written only when every guard has passed and the data actually changed.
/// </summary>
public sealed class IngestRunner(ISourceClient source, TimeProvider clock)
{
    public async Task<IngestResult> RunAsync(IngestOptions options, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var store = new SnapshotStore(options.SnapshotDirectory);

        SnapshotFiles? previous;
        try
        {
            previous = store.Load();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            return Fail(IngestOutcome.Error, "unreadable snapshot", [$"Could not read the committed snapshot: {ex.Message}"], now,
                "Fix or restore the files under `data/sources/sfc-entidades-vigiladas/` and run again.");
        }

        if (previous is null && !options.Bootstrap)
        {
            return Fail(IngestOutcome.Error, "no snapshot", [$"No snapshot found in `{store.Directory}`."], now,
                "Run with `--bootstrap` to create the first snapshot.");
        }

        if (!File.Exists(options.NoticePath))
        {
            return Fail(IngestOutcome.Error, "NOTICE missing", [$"`{options.NoticePath}` does not exist."], now,
                "The tool updates the source dates in NOTICE; restore the file.");
        }

        // 1. Fetch.
        SourcePayload payload;
        try
        {
            payload = await source.FetchAsync(cancellationToken);
        }
        catch (SourceUnavailableException ex)
        {
            return SourceFailure([ex.Message], now);
        }

        // 2. Payload guard, metadata and CSV parsing.
        var payloadProblems = AvailabilityGuard.CheckPayload(payload.RawCsv, payload.CsvContentType);
        if (payloadProblems.Count > 0)
        {
            return SourceFailure(payloadProblems, now);
        }

        DatasetMetadata metadata;
        CsvTable table;
        try
        {
            metadata = DatasetMetadata.Parse(payload.MetadataJson);
            table = CsvReader.Parse(payload.RawCsv);
        }
        catch (Exception ex) when (ex is SourceUnavailableException or CsvFormatException or System.Text.DecoderFallbackException)
        {
            return SourceFailure([ex.Message], now);
        }

        // 3. Schema guard.
        var schemaProblems = SchemaGuard.Check(ColumnMap.ExpectedSchema, metadata.Columns, table);
        if (schemaProblems.Count > 0)
        {
            return Fail(IngestOutcome.SchemaChange, "schema change", schemaProblems, now,
                "Review the new schema, update `tools/FinancialInstitutions.Ingest/Models/ColumnMap.cs` (and the model, normalizer and tests) in a reviewed PR, then re-run the workflow.");
        }

        // 4. Normalize and count guard.
        IReadOnlyList<FinancialInstitution> entities;
        try
        {
            entities = EntityNormalizer.Normalize(table);
        }
        catch (DataIntegrityException ex)
        {
            return SourceFailure([ex.Message], now);
        }

        var countProblems = AvailabilityGuard.CheckCounts(entities, payload.ReportedRowCount, previous?.Entities);
        if (countProblems.Count > 0)
        {
            return SourceFailure(countProblems, now);
        }

        // 5. Diff.
        var rawSha = SnapshotStore.Sha256Hex(payload.RawCsv);
        var newMetadata = BuildMetadata(metadata, rawSha, entities, now);

        string summary;
        if (previous is null)
        {
            summary = ChangeSummaryWriter.Bootstrap(newMetadata);
        }
        else
        {
            var rawChanged = !string.Equals(previous.Metadata.RawSha256, rawSha, StringComparison.Ordinal);
            var changes = SnapshotDiff.Compare(previous.Entities, entities, rawChanged);
            if (!changes.HasChanges)
            {
                return new IngestResult(IngestOutcome.NoChange, ChangeSummaryWriter.NoChange(previous.Metadata, now, metadata.RowsUpdatedAt));
            }

            summary = ChangeSummaryWriter.Changed(changes, previous.Metadata, newMetadata);
        }

        // 6. Write (snapshot + NOTICE dates as one batch).
        string notice;
        try
        {
            notice = NoticeUpdater.Update(
                await File.ReadAllTextAsync(options.NoticePath, cancellationToken),
                SourceInfo.SourceSlug,
                newMetadata.SourceRowsUpdatedAt is { } updated ? SnapshotSerializer.Format(updated) : "unknown",
                SnapshotSerializer.Format(now));
        }
        catch (NoticeFormatException ex)
        {
            return Fail(IngestOutcome.Error, "NOTICE markers missing", [ex.Message], now, "Restore the marker comments in NOTICE.");
        }

        if (!options.DryRun)
        {
            store.Write(
                new SnapshotFiles(payload.RawCsv, entities, newMetadata),
                new Dictionary<string, byte[]> { [options.NoticePath] = new System.Text.UTF8Encoding(false).GetBytes(notice) });
        }

        return new IngestResult(IngestOutcome.Changed, summary);
    }

    internal static SnapshotMetadata BuildMetadata(DatasetMetadata source, string rawSha, IReadOnlyList<FinancialInstitution> entities, DateTimeOffset retrievedAt) => new()
    {
        DatasetId = source.Id,
        DatasetName = source.Name,
        Publisher = source.Publisher,
        SourceUrls = new SnapshotSourceUrls(SourceInfo.PageUrl, SourceInfo.MetadataUrl, SourceInfo.DataUrl, source.AttributionLink),
        License = new SnapshotLicense(source.LicenseId, source.LicenseName, source.LicenseUrl),
        SourceRowsUpdatedAt = source.RowsUpdatedAt,
        RetrievedAt = retrievedAt,
        RawSha256 = rawSha,
        RowCounts = SnapshotRowCounts.From(entities),
        Columns = ColumnMap.Columns,
    };

    private static IngestResult SourceFailure(IEnumerable<string> problems, DateTimeOffset now) =>
        Fail(IngestOutcome.SourceFailure, "source failure", problems, now,
            "The last good snapshot is kept. If datos.gov.co is down this usually clears on the next scheduled run; if it persists, check the dataset page and its row count by hand.");

    private static IngestResult Fail(IngestOutcome outcome, string title, IEnumerable<string> problems, DateTimeOffset now, string guidance) =>
        new(outcome, ChangeSummaryWriter.Failure(title, problems, now, guidance));
}
