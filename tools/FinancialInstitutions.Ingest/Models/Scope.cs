namespace FinancialInstitutions.Ingest.Models;

/// <summary>An SFC entity type that is in scope for the financial institutions API.</summary>
public sealed record EntityTypeDefinition(int Code, string NameEs, string NameEn);

/// <summary>
/// The licence types the financial institutions API covers. The dataset publishes only numeric
/// codes; these were identified from the legal names of every row carrying each code (all 31/18/9
/// rows match) and are pending confirmation against SFC's official entity-type codification.
/// </summary>
public static class Scope
{
    public static readonly IReadOnlyList<EntityTypeDefinition> EntityTypes =
    [
        new(1, "Establecimiento bancario", "Bank"),
        new(4, "Compañía de financiamiento", "Financing company"),
        new(128, "Sociedad especializada en depósitos y pagos electrónicos (SEDPE)", "Specialized electronic deposits and payments company (SEDPE)"),
    ];

    private static readonly HashSet<int> Codes = EntityTypes.Select(t => t.Code).ToHashSet();

    public static bool Contains(int entityTypeCode) => Codes.Contains(entityTypeCode);
}
