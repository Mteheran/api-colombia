using System.Net;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

/// <summary>Exercises the HTTP client against a scripted handler: no real network traffic.</summary>
public class SocrataClientTests
{
    private readonly List<TimeSpan> _delays = [];

    private SocrataClient Client(ScriptedHandler handler, string? token = null, int attempts = 4) =>
        new(new HttpClient(handler), token, attempts, TimeSpan.FromSeconds(1), (d, _) =>
        {
            _delays.Add(d);
            return Task.CompletedTask;
        });

    private static ScriptedHandler HappyPath(ScriptedHandler? handler = null) => (handler ?? new ScriptedHandler())
        .Respond(HttpStatusCode.OK, Fixtures.Text("metadata.json"))
        .Respond(HttpStatusCode.OK, Fixtures.Text("raw.csv"), "text/csv")
        .Respond(HttpStatusCode.OK, """[{"count":"15"}]""");

    [Fact]
    public async Task Fetches_metadata_csv_and_count_from_the_documented_urls()
    {
        var handler = HappyPath();

        var payload = await Client(handler).FetchAsync(CancellationToken.None);

        Assert.Equal(
            [SourceInfo.MetadataUrl, SourceInfo.DataUrl, SourceInfo.CountUrl],
            handler.Requests.Select(r => Uri.UnescapeDataString(r.RequestUri!.ToString())));
        Assert.Equal(Fixtures.Bytes("raw.csv"), payload.RawCsv);
        Assert.Equal("text/csv", payload.CsvContentType);
        Assert.Equal(15, payload.ReportedRowCount);
        Assert.Contains("sr9n-792w", payload.MetadataJson);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task Sends_the_app_token_only_when_configured()
    {
        var withToken = HappyPath();
        var without = HappyPath();

        await Client(withToken, "  secret-token ").FetchAsync(CancellationToken.None);
        await Client(without, "   ").FetchAsync(CancellationToken.None);

        Assert.All(withToken.Requests, r => Assert.Equal("secret-token", r.Headers.GetValues("X-App-Token").Single()));
        Assert.All(without.Requests, r => Assert.False(r.Headers.Contains("X-App-Token")));
    }

    [Fact]
    public async Task Retries_transient_failures_with_exponential_backoff()
    {
        var handler = new ScriptedHandler()
            .Respond(HttpStatusCode.ServiceUnavailable)
            .Throw(new HttpRequestException("connection reset"))
            .Throw(new TaskCanceledException("timeout"));
        HappyPath(handler);

        var payload = await Client(handler).FetchAsync(CancellationToken.None);

        Assert.Equal(15, payload.ReportedRowCount);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _delays);
    }

    [Fact]
    public async Task Honours_retry_after_on_429_capped_at_a_minute()
    {
        var handler = new ScriptedHandler()
            .Respond(HttpStatusCode.TooManyRequests, retryAfter: TimeSpan.FromSeconds(7))
            .Respond(HttpStatusCode.TooManyRequests, retryAfter: TimeSpan.FromMinutes(10));
        HappyPath(handler);

        await Client(handler).FetchAsync(CancellationToken.None);

        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60)], _delays);
    }

    [Fact]
    public async Task Gives_up_after_the_configured_attempts()
    {
        var handler = new ScriptedHandler()
            .Respond(HttpStatusCode.BadGateway)
            .Respond(HttpStatusCode.BadGateway)
            .Respond(HttpStatusCode.BadGateway);

        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() => Client(handler, attempts: 3).FetchAsync(CancellationToken.None));

        Assert.Contains("HTTP 502", ex.Message);
        Assert.Contains("after 3 attempts", ex.Message);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Does_not_retry_permanent_errors(HttpStatusCode status)
    {
        var handler = new ScriptedHandler().Respond(status);

        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() => Client(handler).FetchAsync(CancellationToken.None));

        Assert.Contains($"HTTP {(int)status}", ex.Message);
        Assert.Single(handler.Requests);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_swallowed_as_a_retry()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new ScriptedHandler().Throw(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client(handler).FetchAsync(cts.Token));
        Assert.Empty(_delays);
    }

    [Theory]
    [InlineData("""[{"count":"456"}]""", 456)]
    [InlineData("""[{"count":456}]""", 456)]
    public void Parses_count_as_string_or_number(string body, long expected)
    {
        Assert.Equal(expected, SocrataClient.ParseCount(System.Text.Encoding.UTF8.GetBytes(body)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"total":"1"}]""")]
    [InlineData("""[{"count":"many"}]""")]
    [InlineData("<html>")]
    public void Unexpected_count_body_is_a_source_failure(string body)
    {
        Assert.Throws<SourceUnavailableException>(() => SocrataClient.ParseCount(System.Text.Encoding.UTF8.GetBytes(body)));
    }

    [Fact]
    public void Rejects_zero_attempts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SocrataClient(new HttpClient(), null, maxAttempts: 0));
    }
}
