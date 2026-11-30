namespace FinancialInstitutions.Ingest.Source;

/// <summary>Fixed facts about the upstream dataset: "Entidades vigiladas por la Superfinanciera".</summary>
public static class SourceInfo
{
    public const string DatasetId = "sr9n-792w";
    public const string SourceSlug = "sfc-entidades-vigiladas";
    public const string Host = "https://www.datos.gov.co";

    public const string PageUrl = Host + "/Hacienda-y-Cr-dito-P-blico/Entidades-vigiladas-por-la-Superfinanciera/" + DatasetId;
    public const string MetadataUrl = Host + "/api/views/" + DatasetId + ".json";

    // $order=:id makes the CSV byte-stable between requests; the limit is far above the ~456 rows so
    // the full dataset arrives in one response, and the row count is cross-checked against CountUrl.
    public const string DataUrl = Host + "/resource/" + DatasetId + ".csv?$limit=50000&$order=:id";
    public const string CountUrl = Host + "/resource/" + DatasetId + ".json?$select=count(*)";

    public const string AppTokenEnvironmentVariable = "SOCRATA_APP_TOKEN";
}
