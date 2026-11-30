# Schema proposal: curated classification layer (Month 2)

> **Status: DRAFT, open for public review.** Comment on the tracking issue or open a PR against
> this file. Nothing here is implemented yet. The field names follow API Colombia's conventions
> (English, camelCase in JSON, PascalCase in C# models) so they can become API properties in
> Month 3 without renaming.

## 1. Why a curated layer

The SFC register (`data/sources/sfc-entidades-vigiladas/`) is authoritative, but it describes
legal entities, not what people recognise:

- `legalName` holds the whole registered name with its clauses, e.g. *"BANCOLOMBIA S.A. podrá
  girar también con la denominación social Banco de Colombia S.A., pudiendo identificar…"*.
- It doesn't say which entities are digital-only, which are licensed but not yet operating, or
  what each type code means.

The curated layer adds that knowledge **next to** the register, keyed by the same
`entityTypeCode` + `entityCode`, without modifying the generated snapshot. Every curated value
cites an official source.

## 2. Files

```
data/financial-institutions/
├── entity-types.json        labels for the in-scope SFC entity-type codes
└── institutions.json        one record per in-scope entity (58 at the 2026-11-29 snapshot)
```

Both are hand-maintained through reviewed PRs and licensed CC BY-SA 4.0 like the rest of `data/`.
A test will check that every `institutions.json` record matches an entity in `scope.json`, and
that every in-scope entity has a record. A new entity in a refresh PR then shows up as a failing
check and a "classify this entity" task.

## 3. `entity-types.json`

| Field | Type | Required | Definition |
|---|---|---|---|
| `code` | integer | yes | SFC `tipo_entidad` code |
| `nameEs` | string | yes | Official Spanish name of the licence type |
| `nameEn` | string | yes | English name used in the API |
| `shortNameEs` | string | no | Common abbreviation, e.g. "CF", "SEDPE" |
| `legalBasis` | string | yes | Law or decree that creates the licence type |
| `source` | Source | yes | Where the code ↔ name mapping is confirmed (SFC codification) |

Proposed values (pending confirmation of the code mapping, see LICENSING.md open question 5):

| code | nameEs | nameEn |
|---|---|---|
| 1 | Establecimiento bancario | Bank |
| 4 | Compañía de financiamiento | Financing company |
| 128 | Sociedad especializada en depósitos y pagos electrónicos (SEDPE) | Specialized electronic deposits and payments company (SEDPE) |

## 4. `institutions.json`

| Field | Type | Required | Definition |
|---|---|---|---|
| `entityTypeCode` | integer | yes | Join key with the snapshot |
| `entityCode` | integer | yes | Join key with the snapshot |
| `brandName` | string \| null | yes | The name the entity uses with the public, as in its own branding. `null` if it has none distinct from its legal name |
| `displayName` | string | yes | Short, human-readable name for lists and UIs |
| `isDigital` | boolean \| null | yes | Digital-only model (see rules). `null` = not yet determined |
| `operatingStatus` | enum | yes | `operating`, `licensed-not-operating`, `in-liquidation`, `unknown` |
| `sources` | Source[] | yes | At least one source per non-null curated field |
| `notes` | string \| null | no | Free text for reviewers; not exposed by the API |
| `lastReviewedOn` | date (`YYYY-MM-DD`) | yes | When a person last checked this record |

`Source` = `{ "field": "<property name>", "url": "<https URL>", "accessedOn": "YYYY-MM-DD", "publisher": "<who>" }`

Example (illustrative values, not verified):

```json
{
  "entityTypeCode": 1,
  "entityCode": 69,
  "brandName": "Revolut",
  "displayName": "Revolut",
  "isDigital": true,
  "operatingStatus": "licensed-not-operating",
  "sources": [
    { "field": "operatingStatus", "url": "https://www.superfinanciera.gov.co/...", "accessedOn": "2026-12-15", "publisher": "Superintendencia Financiera de Colombia" },
    { "field": "brandName", "url": "https://www.revolut.com/es-CO/", "accessedOn": "2026-12-15", "publisher": "Revolut Bank Colombia S.A." }
  ],
  "notes": null,
  "lastReviewedOn": "2026-12-15"
}
```

## 5. Decision rules

### `brandName`

1. If `legalName` contains an authorised alternative name (*"podrá utilizar la sigla X"*,
   *"podrá identificarse como X"*, *"o X"*), and the entity's official website uses X, then
   `brandName` = X.
2. Otherwise use the name on the entity's official website header or logo, if it differs from
   the legal name once "S.A.", "BIC", "Compañía de Financiamiento" etc. are removed.
3. **Products are not brands of the entity.** A wallet or app run by a bank (for example a
   product of a bank) is not the bank's `brandName`. Products may get their own field in a later
   proposal.
4. Keep the brand's own capitalisation ("Lulo Bank", not "LULO BANK").
5. If none of the above applies, `brandName` = `null`.

### `displayName`

1. `brandName` if it is not null.
2. Otherwise the legal name with legal-form suffixes removed ("S.A.", "S.A.S.", "BIC"), the
   clauses after the first comma or "podrá…" dropped, and converted to title case while keeping
   accents. Example: *"BANCO W S.A."* → *"Banco W"*.
3. It must be unique among in-scope entities. On a collision, append the entity type in
   parentheses.

### `isDigital`

`true` only when **all** hold, each backed by a source:

1. The entity serves retail customers mainly through an app or website.
2. It has no network of physical branches open to the public. Corporate offices, a single
   service point, and third-party cash-in/cash-out points (corresponsales) don't count as
   branches.
3. The entity describes itself as digital (website, filings, SFC communications).

`false` when the entity operates a branch network for retail customers. `null` when the evidence
is incomplete. **Note:** SEDPEs are digital by the nature of their licence. Whether to set them
all to `true` by rule, or still require evidence per entity, is an open question for review.

### `operatingStatus`

| Value | Rule |
|---|---|
| `operating` | In the register and offering products to the public (evidence: active website with products, or SFC reports) |
| `licensed-not-operating` | In the register, but SFC authorised constitution or operation recently and no products are offered yet. A register entry still full of "Pendiente" values is a hint, not proof |
| `in-liquidation` | An SFC resolution ordering or approving liquidation, or the legal name contains "en liquidación" |
| `unknown` | Not yet reviewed |

An entity that disappears from the register is removed from `institutions.json` in the same PR
that removes it from the snapshot. Its history stays in git.

## 6. Out of scope for this proposal

- Products and apps (wallets, cards), interest rates and fees: these change often, and the
  project avoids volatile data.
- Interledger / Open Payments wallet addresses: a later proposal, once institutions publish them.
- Entities outside the three licence types.

## 7. Questions for reviewers

1. Is the three-file split (snapshot / entity types / institutions) right, or should the entity
   types live in code?
2. Should `isDigital` be a boolean, or an enum (`digital-only`, `hybrid`, `traditional`)?
3. SEDPEs: `isDigital = true` by rule, or evidence per entity?
4. Do we need `operatingStatus` values for mergers or licence revocations, or does removal from
   the register cover them?
5. Should `sources[].url` be archived (e.g. Wayback Machine) when it's added, so citations survive
   website changes?
