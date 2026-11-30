using System.Text;
using System.Text.Json;
using FinancialInstitutions.Ingest.Snapshot;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

/// <summary>End-to-end runs against a temporary repository and a fake source.</summary>
public sealed class IngestRunnerTests : IDisposable
{
    private static readonly DateTimeOffset FirstRun = new(2026, 11, 29, 21, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondRun = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly TempRepo _repo = new();
    private readonly FixedClock _clock = new(FirstRun);

    public void Dispose() => _repo.Dispose();

    private Task<IngestResult> Run(ISourceClient source, bool bootstrap = false, bool dryRun = false) =>
        new IngestRunner(source, _clock).RunAsync(_repo.Options(bootstrap, dryRun));

    private async Task Bootstrap()
    {
        var result = await Run(new FakeSourceClient(Fixtures.Baseline()), bootstrap: true);
        Assert.Equal(IngestOutcome.Changed, result.Outcome);
        _clock.Now = SecondRun;
    }

    [Fact]
    public async Task Bootstrap_writes_the_four_snapshot_files_and_notice_dates()
    {
        var result = await Run(new FakeSourceClient(Fixtures.Baseline()), bootstrap: true);

        Assert.Equal(IngestOutcome.Changed, result.Outcome);
        Assert.Contains("initial snapshot", result.Summary);

        Assert.Equal(Fixtures.Bytes("raw.csv"), File.ReadAllBytes(_repo.SnapshotFile("raw.csv")));

        var metadata = SnapshotSerializer.DeserializeMetadata(File.ReadAllBytes(_repo.SnapshotFile("metadata.json")));
        Assert.Equal("sr9n-792w", metadata.DatasetId);
        Assert.Equal("CC_40_BY_SA", metadata.License.Id);
        Assert.Equal(FirstRun, metadata.RetrievedAt);
        Assert.Equal(SnapshotStore.Sha256Hex(Fixtures.Bytes("raw.csv")), metadata.RawSha256);
        Assert.Equal(15, metadata.RowCounts.Total);
        Assert.Equal(12, metadata.RowCounts.InScope);
        Assert.Equal(SourceInfo.DataUrl, metadata.SourceUrls.Data);

        using var scope = JsonDocument.Parse(File.ReadAllBytes(_repo.SnapshotFile("scope.json")));
        Assert.Equal(12, scope.RootElement.GetProperty("entities").GetArrayLength());

        Assert.Equal(15, SnapshotSerializer.DeserializeEntities(File.ReadAllBytes(_repo.SnapshotFile("entities.json"))).Count);

        Assert.Contains("Source last updated: 2026-11-27T13:00:04Z", _repo.Notice);
        Assert.Contains("Last retrieved:      2026-11-29T21:40:00Z", _repo.Notice);
        Assert.Contains("Other sources follow.", _repo.Notice);
        Assert.Empty(Directory.EnumerateFiles(_repo.Root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Without_a_snapshot_bootstrap_is_required()
    {
        var before = _repo.Fingerprint();
        var source = new FakeSourceClient(Fixtures.Baseline());

        var result = await Run(source);

        Assert.Equal(IngestOutcome.Error, result.Outcome);
        Assert.Contains("--bootstrap", result.Summary);
        Assert.Equal(0, source.Calls);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Unchanged_source_writes_nothing_even_when_time_moves_on()
    {
        await Bootstrap();
        var before = _repo.Fingerprint();

        var result = await Run(new FakeSourceClient(Fixtures.Baseline()));

        Assert.Equal(IngestOutcome.NoChange, result.Outcome);
        Assert.Contains("Nothing was written", result.Summary);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Source_reupload_with_a_new_timestamp_but_same_data_is_not_a_change()
    {
        await Bootstrap();
        var before = _repo.Fingerprint();
        var bumped = Fixtures.Baseline() with
        {
            MetadataJson = Fixtures.Text("metadata.json").Replace("1795784404", "1796389204"),
        };

        Assert.Equal(IngestOutcome.NoChange, (await Run(new FakeSourceClient(bumped))).Outcome);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Changed_source_updates_snapshot_notice_and_reports_the_diff()
    {
        await Bootstrap();

        var result = await Run(new FakeSourceClient(Fixtures.Changed()));

        Assert.Equal(IngestOutcome.Changed, result.Outcome);
        Assert.Contains("**Added (1)**", result.Summary);
        Assert.Contains("MARTA GÓMEZ", result.Summary);

        Assert.Equal(Fixtures.Bytes("raw-changed.csv"), File.ReadAllBytes(_repo.SnapshotFile("raw.csv")));
        var metadata = SnapshotSerializer.DeserializeMetadata(File.ReadAllBytes(_repo.SnapshotFile("metadata.json")));
        Assert.Equal(SecondRun, metadata.RetrievedAt);
        Assert.Equal(5, metadata.RowCounts.InScopeByEntityType[1]);
        Assert.Equal(3, metadata.RowCounts.InScopeByEntityType[4]);
        Assert.Contains("Last retrieved:      2026-12-07T12:00:00Z", _repo.Notice);
    }

    [Fact]
    public async Task Raw_bytes_changing_without_data_change_refreshes_the_snapshot()
    {
        await Bootstrap();
        var crlf = Encoding.UTF8.GetBytes(Fixtures.Text("raw.csv").Replace("\"\n\"", "\"\r\n\""));

        var result = await Run(new FakeSourceClient(Fixtures.Baseline() with { RawCsv = crlf }));

        Assert.Equal(IngestOutcome.Changed, result.Outcome);
        Assert.Contains("no normalized value changed", result.Summary);
        Assert.Equal(crlf, File.ReadAllBytes(_repo.SnapshotFile("raw.csv")));
    }

    [Fact]
    public async Task Dry_run_reports_but_writes_nothing()
    {
        await Bootstrap();
        var before = _repo.Fingerprint();

        var result = await Run(new FakeSourceClient(Fixtures.Changed()), dryRun: true);

        Assert.Equal(IngestOutcome.Changed, result.Outcome);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Theory]
    [InlineData("metadata-renamed-column.json")]
    [InlineData("metadata-type-changed.json")]
    public async Task Schema_change_fails_with_its_own_exit_code_and_writes_nothing(string metadata)
    {
        await Bootstrap();
        var before = _repo.Fingerprint();

        var result = await Run(new FakeSourceClient(Fixtures.Payload(metadata, "raw-changed.csv", 15)));

        Assert.Equal(IngestOutcome.SchemaChange, result.Outcome);
        Assert.Equal(20, (int)result.Outcome);
        Assert.Contains("ColumnMap.cs", result.Summary);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Unreachable_source_keeps_the_last_snapshot()
    {
        await Bootstrap();
        var before = _repo.Fingerprint();

        var result = await Run(new FailingSourceClient("HTTP 503 Service Unavailable (gave up after 4 attempts)"));

        Assert.Equal(IngestOutcome.SourceFailure, result.Outcome);
        Assert.Equal(30, (int)result.Outcome);
        Assert.Contains("HTTP 503", result.Summary);
        Assert.Contains("last good snapshot is kept", result.Summary);
        Assert.Equal(before, _repo.Fingerprint());
    }

    public static TheoryData<string> BadPayloads => new()
    {
        "empty",
        "html",
        "truncated-mid-quote",
        "fewer-rows-than-reported",
        "header-only",
        "big-drop",
        "bad-metadata",
        "duplicate-key",
    };

    [Theory]
    [MemberData(nameof(BadPayloads))]
    public async Task Bad_payloads_are_source_failures_and_write_nothing(string kind)
    {
        await Bootstrap();
        var before = _repo.Fingerprint();
        var csv = Fixtures.Text("raw.csv");
        var lines = csv.Split('\n');
        var baseline = Fixtures.Baseline();

        var payload = kind switch
        {
            "empty" => baseline with { RawCsv = [] },
            "html" => baseline with { RawCsv = Fixtures.Bytes("error-page.html"), CsvContentType = "text/html" },
            "truncated-mid-quote" => baseline with { RawCsv = Encoding.UTF8.GetBytes(csv[..(csv.Length / 2)] + "\"partial") },
            "fewer-rows-than-reported" => baseline with { RawCsv = Encoding.UTF8.GetBytes(string.Join('\n', lines.Where(l => !l.StartsWith("\"5\""))) ) },
            "header-only" => baseline with { RawCsv = Encoding.UTF8.GetBytes(lines[0] + "\n"), ReportedRowCount = 0 },
            "big-drop" => baseline with { RawCsv = Encoding.UTF8.GetBytes(string.Join('\n', lines.Where(l => !l.StartsWith("\"128\""))) ), ReportedRowCount = 11 },
            "bad-metadata" => baseline with { MetadataJson = "<html>maintenance</html>" },
            "duplicate-key" => baseline with { RawCsv = Encoding.UTF8.GetBytes(csv + lines[2] + "\n"), ReportedRowCount = 16 },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var result = await Run(new FakeSourceClient(payload));

        Assert.Equal(IngestOutcome.SourceFailure, result.Outcome);
        Assert.Contains("Nothing was written", result.Summary);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Missing_notice_markers_fail_before_anything_is_written()
    {
        await Bootstrap();
        File.WriteAllText(Path.Combine(_repo.Root, "NOTICE"), "NOTICE without markers\n");
        var before = _repo.Fingerprint();

        var result = await Run(new FakeSourceClient(Fixtures.Changed()));

        Assert.Equal(IngestOutcome.Error, result.Outcome);
        Assert.Equal(before, _repo.Fingerprint());
    }

    [Fact]
    public async Task Missing_notice_file_is_an_error()
    {
        File.Delete(Path.Combine(_repo.Root, "NOTICE"));

        var result = await Run(new FakeSourceClient(Fixtures.Baseline()), bootstrap: true);

        Assert.Equal(IngestOutcome.Error, result.Outcome);
        Assert.False(Directory.Exists(_repo.Options().SnapshotDirectory));
    }

    [Fact]
    public async Task Corrupt_committed_snapshot_is_an_error()
    {
        await Bootstrap();
        File.WriteAllText(_repo.SnapshotFile("entities.json"), "{ not json");

        var result = await Run(new FakeSourceClient(Fixtures.Baseline()));

        Assert.Equal(IngestOutcome.Error, result.Outcome);
        Assert.Contains("unreadable snapshot", result.Summary);
    }

    [Fact]
    public void Exit_codes_are_stable()
    {
        Assert.Equal(0, (int)IngestOutcome.NoChange);
        Assert.Equal(1, (int)IngestOutcome.Error);
        Assert.Equal(10, (int)IngestOutcome.Changed);
        Assert.Equal(20, (int)IngestOutcome.SchemaChange);
        Assert.Equal(30, (int)IngestOutcome.SourceFailure);
    }
}
