using System.Globalization;
using System.Net;
using System.Text.Json;

namespace FinancialInstitutions.Ingest.Source;

/// <summary>
/// Fetches the dataset from datos.gov.co (Socrata). Transient failures — network errors, timeouts,
/// HTTP 429 and 5xx — are retried with exponential backoff; any other HTTP error fails at once.
/// </summary>
public sealed class SocrataClient : ISourceClient
{
    public const int DefaultMaxAttempts = 4;
    public static readonly TimeSpan DefaultBaseDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;
    private readonly string? _appToken;
    private readonly int _maxAttempts;
    private readonly TimeSpan _baseDelay;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public SocrataClient(
        HttpClient http,
        string? appToken,
        int maxAttempts = DefaultMaxAttempts,
        TimeSpan? baseDelay = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        _http = http;
        _appToken = string.IsNullOrWhiteSpace(appToken) ? null : appToken.Trim();
        _maxAttempts = maxAttempts;
        _baseDelay = baseDelay ?? DefaultBaseDelay;
        _delay = delay ?? Task.Delay;
    }

    public async Task<SourcePayload> FetchAsync(CancellationToken cancellationToken)
    {
        var (metadataBytes, _) = await GetAsync(SourceInfo.MetadataUrl, cancellationToken);
        var (csvBytes, csvContentType) = await GetAsync(SourceInfo.DataUrl, cancellationToken);
        var (countBytes, _) = await GetAsync(SourceInfo.CountUrl, cancellationToken);

        return new SourcePayload(
            System.Text.Encoding.UTF8.GetString(metadataBytes),
            csvBytes,
            csvContentType,
            ParseCount(countBytes));
    }

    internal static long ParseCount(byte[] body)
    {
        // Shape: [{"count":"456"}]
        try
        {
            using var doc = JsonDocument.Parse(body);
            var value = doc.RootElement[0].GetProperty("count");
            var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
            return long.Parse(text!, NumberStyles.None, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or IndexOutOfRangeException
                                       or InvalidOperationException or FormatException or OverflowException or ArgumentNullException)
        {
            throw new SourceUnavailableException("The row-count query returned an unexpected body.", ex);
        }
    }

    private async Task<(byte[] Body, string? ContentType)> GetAsync(string url, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan? retryAfter = null;
            string failure;
            Exception? inner = null;

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (_appToken is not null)
                {
                    request.Headers.Add("X-App-Token", _appToken);
                }

                using var response = await _http.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                    return (body, response.Content.Headers.ContentType?.MediaType);
                }

                failure = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase} from {url}";
                if (!IsTransient(response.StatusCode))
                {
                    throw new SourceUnavailableException(failure);
                }

                retryAfter = response.Headers.RetryAfter?.Delta;
            }
            catch (HttpRequestException ex)
            {
                failure = $"Network error calling {url}: {ex.Message}";
                inner = ex;
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                failure = $"Timed out calling {url}";
                inner = ex;
            }

            if (attempt >= _maxAttempts)
            {
                throw new SourceUnavailableException($"{failure} (gave up after {attempt} attempts)", inner);
            }

            await _delay(BackoffFor(attempt, retryAfter), cancellationToken);
        }
    }

    internal TimeSpan BackoffFor(int attempt, TimeSpan? retryAfter)
    {
        if (retryAfter is { } hinted && hinted > TimeSpan.Zero)
        {
            return hinted < MaxRetryAfter ? hinted : MaxRetryAfter;
        }

        return _baseDelay * Math.Pow(2, attempt - 1);
    }

    private static bool IsTransient(HttpStatusCode status) =>
        status == HttpStatusCode.TooManyRequests || status == HttpStatusCode.RequestTimeout || (int)status >= 500;
}
