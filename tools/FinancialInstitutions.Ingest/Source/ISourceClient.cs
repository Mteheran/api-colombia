namespace FinancialInstitutions.Ingest.Source;

/// <summary>Everything one ingestion run needs from the source, fetched up front.</summary>
/// <param name="MetadataJson">Body of the Socrata view metadata endpoint.</param>
/// <param name="RawCsv">CSV bytes exactly as served.</param>
/// <param name="CsvContentType">Media type of the CSV response, if the server sent one.</param>
/// <param name="ReportedRowCount">Row count reported by the <c>count(*)</c> query.</param>
public sealed record SourcePayload(string MetadataJson, byte[] RawCsv, string? CsvContentType, long ReportedRowCount);

public interface ISourceClient
{
    /// <exception cref="SourceUnavailableException">The source could not be reached or answered with an error.</exception>
    Task<SourcePayload> FetchAsync(CancellationToken cancellationToken);
}

/// <summary>The source is down, answered with an error, or served something unusable.</summary>
public sealed class SourceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
