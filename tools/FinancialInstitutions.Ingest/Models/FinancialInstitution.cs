namespace FinancialInstitutions.Ingest.Models;

/// <summary>
/// One entity supervised by the Superintendencia Financiera de Colombia, normalized from the
/// <c>sr9n-792w</c> dataset. Property names are English and follow the conventions of the API's
/// own models; <see cref="ColumnMap"/> records which Spanish source column each one comes from.
/// </summary>
public sealed record FinancialInstitution
{
    /// <summary>SFC entity-type code (<c>tipo_entidad</c>), e.g. 1 = bank, 4 = financing company, 128 = SEDPE.</summary>
    public required int EntityTypeCode { get; init; }

    /// <summary>Entity code within its type (<c>cod_entidad</c>). Unique only together with <see cref="EntityTypeCode"/>.</summary>
    public required int EntityCode { get; init; }

    /// <summary>Registered legal name as published (<c>razon_social</c>), including any clauses about permitted acronyms.</summary>
    public required string LegalName { get; init; }

    /// <summary>Registered address (<c>direccion</c>).</summary>
    public string? Address { get; init; }

    /// <summary>City name as published (<c>ciudad</c>). Free text; not yet resolved to an API City id.</summary>
    public string? CityName { get; init; }

    /// <summary>Tax identification number (NIT) as published, check digit included (<c>numeroidentificacion</c>). Kept as text.</summary>
    public string? TaxId { get; init; }

    /// <summary>Title of the legal representative (<c>nombrepublicocargo</c>), e.g. "Presidente".</summary>
    public string? LegalRepresentativeTitle { get; init; }

    /// <summary>Name of the legal representative (<c>representante_legal</c>).</summary>
    public string? LegalRepresentative { get; init; }

    /// <summary>Main contact email (<c>emailprincipal</c>).</summary>
    public string? Email { get; init; }

    /// <summary>Website as published (<c>uripaginaweb</c>); not normalized to a full URL.</summary>
    public string? Website { get; init; }

    /// <summary>Stable key used for change detection: <c>"{EntityTypeCode}:{EntityCode}"</c>.</summary>
    public string Key => $"{EntityTypeCode}:{EntityCode}";
}
