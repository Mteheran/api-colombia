# Licensing review: data sources

> **DRAFT: pending maintainer review.**
> This is a working document written to support the Open Payments Colombia project (Interledger
> Foundation Local Impact Mini-Grant, Nov 2026 – Apr 2027). It records what was checked, how, and
> what is still open. **It is not legal advice.** Decisions marked "open" need a maintainer, and
> where noted possibly a lawyer, before the related feature ships.

Last reviewed: 2026-11-29

## 1. Summary

| Source | Licence | How verified | Status |
|---|---|---|---|
| SFC: Entidades vigiladas por la Superfinanciera (`sr9n-792w`) | CC BY-SA 4.0 | `licenseId: CC_40_BY_SA` in the datos.gov.co view metadata | Verified |
| MEN: SNIES Instituciones de Educación Superior (`n5yy-8nav`) | CC BY-SA 4.0 | datos.gov.co catalog API | Verified, **see open question 6** |
| SGC: Volcanes | unknown | not reviewed | To verify |
| Canales de televisión de Colombia | unknown | source not identified | To verify |
| DANE via `marcovega/colombia-json` | unknown | not reviewed | To verify |
| Pueblos patrimonio / Patrimonio inmaterial | unknown | upstream not recorded | To verify |
| Other seed data (2023–2026 migrations) | unknown | upstream not recorded | To verify |

The repository applies the split described in [`README.md`](README.md): code under MIT,
everything under `data/` under CC BY-SA 4.0.

## 2. SFC: Entidades vigiladas por la Superfinanciera

**What it is.** The register of entities supervised by the Superintendencia Financiera de
Colombia: one row per entity (456 rows on 2026-11-29), 10 columns, updated weekly.

**Licence evidence.** `https://www.datos.gov.co/api/views/sr9n-792w.json` declares:

- `license.name`: "Creative Commons Attribution | Share Alike 4.0 International"
- `licenseId`: `CC_40_BY_SA`
- `license.termsLink`: `http://creativecommons.org/licenses/by-sa/4.0/legalcode`
- `attribution`: "Superintendencia Financiera de Colombia - SUPERFINANCIERA, Bogotá D.C."
- `provenance`: `official`

The tool records the licence id, name and URL in every `metadata.json`, so a licence change at
the source shows up in the refresh PR diff.

**What CC BY-SA 4.0 requires of us** (CC BY-SA 4.0 §3):

1. **Attribution**: identify the creator, keep the licence notice and link, and say if we modified it.
   Done in [`/NOTICE`](../NOTICE) and `metadata.json`.
2. **ShareAlike**: adapted material we share must use CC BY-SA 4.0 or a compatible licence.
   Done: `data/` is CC BY-SA 4.0.
3. **No additional restrictions**: we can't add terms or technical measures that stop reuse.
   The API is free and unauthenticated, so nothing applies today.

**Our transformations** (these make `entities.json` and `scope.json` "Adapted Material"):
trimming, placeholder → `null`, typing codes, renaming columns to English, sorting, and
filtering to three entity types. `raw.csv` is an unmodified copy.

## 3. Open questions

These need a maintainer decision. Items 1–3 must be settled before the Month 3 endpoints ship.

1. **Attribution in API responses (Month 3).** CC BY-SA asks for attribution "in any reasonable
   manner based on the medium". For an API, options include:
   (a) a `source` / `license` object in each financial-institution response,
   (b) response headers (e.g. `Link: <…>; rel="license"`),
   (c) attribution in Swagger and the docs site only.
   Option (a) or (b) plus (c) seems the safest reading. Which one do we adopt?
2. **Licence of the API's JSON output.** Are responses of the future `FinancialInstitution`
   endpoints themselves CC BY-SA 4.0 (likely yes, as they are adapted material)? How do we say so
   in Swagger, `docs/public/openapi.json` and the docs site, while the rest of the API's data has
   no declared licence?
3. **Personal data: legal representatives.** `representante_legal` names natural persons. The
   SFC publishes it officially, but republishing it in a high-traffic API is a separate act under
   Colombia's personal data law (Ley 1581 de 2012 and Decreto 1377 de 2013). Today the snapshot
   keeps it, because it is part of the public register and changes in it are useful signals.
   **Should the Month 3 API expose it, omit it, or expose only the title?** This may need legal
   input.
4. **Curated layer (Month 2).** Contributors will add brand names, a digital/neobank flag and an
   operating status. Is that curated data a separate work we could license differently, or does
   it count as adapted from the SFC data and so fall under ShareAlike? The default assumption is
   that it stays CC BY-SA 4.0 under `data/`.
5. **Entity-type labels.** The dataset only publishes numeric codes. The labels for 1 / 4 / 128 were
   identified from the legal names of every row with each code. They should be confirmed against
   SFC's official entity-type codification, and that document cited.
6. **Existing SNIES data is CC BY-SA 4.0 too.** `HigherEducationInstitution` (API 1.4.0) is derived
   from a CC BY-SA 4.0 dataset but lives in an EF migration/SQL script, outside `data/`, and the API
   does not show attribution for it. Should it move under the same treatment (attribution in
   responses and docs, CC BY-SA notice) as the financial institutions data?
7. **Unverified sources.** SGC, the TV channel list, DANE/`colombia-json`, the heritage
   spreadsheets and the older migrations need their licences checked. Until then NOTICE lists them
   as "to verify".
8. **Contributor terms.** Should contributions to `data/` carry an explicit statement (e.g. in the
   PR template) that the contributor licenses them under CC BY-SA 4.0, and that values come from
   an official, citable source?

## 4. Method

- Licences were read from the publisher's own machine-readable metadata (datos.gov.co view and
  catalog APIs) on 2026-11-29. Web pages and third-party mirrors were not taken as evidence.
- "Verified" means the publisher declares the licence. It does not mean every value in the
  dataset is free of third-party rights.
- `tools/FinancialInstitutions.Ingest` re-reads the licence on every run and records it in
  `metadata.json`, so a change at the source becomes a reviewable diff.
