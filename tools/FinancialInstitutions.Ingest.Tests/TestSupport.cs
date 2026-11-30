using System.Net;
using System.Text;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

/// <summary>Fixture files copied next to the test assembly. Tests never touch the network.</summary>
internal static class Fixtures
{
    public static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static byte[] Bytes(string name) => File.ReadAllBytes(PathOf(name));

    public static string Text(string name) => File.ReadAllText(PathOf(name), Encoding.UTF8);

    /// <summary>The 15-row baseline: 4 banks, 4 financing companies, 4 SEDPEs, 3 out-of-scope entities.</summary>
    public static SourcePayload Baseline() => Payload("metadata.json", "raw.csv", 15);

    /// <summary>Baseline plus one bank, minus one financing company, two fields changed.</summary>
    public static SourcePayload Changed() => Payload("metadata.json", "raw-changed.csv", 15);

    public static SourcePayload Payload(string metadata, string csv, long reportedCount, string? contentType = "text/csv") =>
        new(Text(metadata), Bytes(csv), contentType, reportedCount);
}

internal sealed class FakeSourceClient(Func<SourcePayload> next) : ISourceClient
{
    public FakeSourceClient(SourcePayload payload) : this(() => payload) { }

    public int Calls { get; private set; }

    public Task<SourcePayload> FetchAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(next());
    }
}

internal sealed class FailingSourceClient(string message) : ISourceClient
{
    public Task<SourcePayload> FetchAsync(CancellationToken cancellationToken) =>
        throw new SourceUnavailableException(message);
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Serves queued responses (or exceptions) in order and records every request.</summary>
internal sealed class ScriptedHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<HttpRequestMessage> Requests { get; } = [];

    public ScriptedHandler Respond(HttpStatusCode status, string body = "", string mediaType = "application/json", TimeSpan? retryAfter = null)
    {
        _responses.Enqueue(_ =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
            if (retryAfter is { } delay)
            {
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(delay);
            }

            return response;
        });
        return this;
    }

    public ScriptedHandler Throw(Exception exception)
    {
        _responses.Enqueue(_ => throw exception);
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (_responses.Count == 0)
        {
            throw new InvalidOperationException($"No scripted response left for {request.RequestUri}");
        }

        return Task.FromResult(_responses.Dequeue()(request));
    }
}

/// <summary>A throwaway repository root with a NOTICE file, deleted on dispose.</summary>
internal sealed class TempRepo : IDisposable
{
    public const string NoticeTemplate = """
        NOTICE

        Source: Superintendencia Financiera de Colombia
        <!-- BEGIN sfc-entidades-vigiladas dates (updated by tools/FinancialInstitutions.Ingest) -->
        Source last updated: (not yet retrieved)
        Last retrieved:      (not yet retrieved)
        <!-- END sfc-entidades-vigiladas dates -->

        Other sources follow.

        """;

    public TempRepo()
    {
        Root = Path.Combine(Path.GetTempPath(), "fi-ingest-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "NOTICE"), NoticeTemplate.Replace("\r\n", "\n"));
    }

    public string Root { get; }

    public IngestOptions Options(bool bootstrap = false, bool dryRun = false) => new(Root, bootstrap, dryRun);

    public string SnapshotFile(string name) => Path.Combine(Options().SnapshotDirectory, name);

    public string Notice => File.ReadAllText(Path.Combine(Root, "NOTICE"));

    /// <summary>Every file under the root with its bytes, for "nothing was written" assertions.</summary>
    public Dictionary<string, string> Fingerprint() =>
        Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(Root, p), p => Convert.ToBase64String(File.ReadAllBytes(p)));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}
