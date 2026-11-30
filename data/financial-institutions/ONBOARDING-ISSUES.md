# Starter issues for the first three contributors (drafts)

> **Drafts only. Not yet created on GitHub.** The maintainer creates these issues, and any
> labels or milestones, after review. One issue per stipended contributor, sized for roughly
> the first two to three weeks of Month 2. Each one exercises the full workflow: claim → research
> with official sources → small PR → review.

Suggested labels (to be created by the maintainer, if wanted): `open-payments`, `data`,
`good first issue`.

---

## Issue 1: Confirm the SFC entity-type codes and draft `entity-types.json`

**Contributor profile:** comfortable reading regulatory documents. Good first issue for someone
interested in the legal and regulatory side.

**Context.** The SFC dataset only publishes numeric `tipo_entidad` codes. We identified
1 = bank, 4 = financing company and 128 = SEDPE from the legal names of all rows with each code,
but haven't confirmed them against an official SFC codification (see
`data/LICENSING.md`, open question 5).

**Tasks**

- [ ] Find the official SFC document or page that lists entity-type codes (`tipo de entidad`),
      and confirm codes 1, 4 and 128.
- [ ] For each of the three types, record the legal basis (law/decree creating the licence type).
- [ ] Create `data/financial-institutions/entity-types.json` following §3 of `SCHEMA-PROPOSAL.md`.
- [ ] Bonus: list the names of the other codes in the dataset (2, 5, 6, …) in the PR description,
      with the source, for future reference.

**Done when** the PR adds `entity-types.json`, every value cites an official source, and a
maintainer approves it.

---

## Issue 2: Brand and display names for the 9 SEDPEs and 18 financing companies

**Contributor profile:** detail-oriented. Good first issue for someone new to open data.

**Context.** `legalName` is the full registered name, often with clauses
(*"…pudiendo utilizar la sigla…"*). Users need the name they recognise. See the `brandName` and
`displayName` rules in §5 of `SCHEMA-PROPOSAL.md`.

**Tasks**

- [ ] For each SEDPE (`entityTypeCode` 128) and financing company (`entityTypeCode` 4) in
      `data/sources/sfc-entidades-vigiladas/scope.json`, work out `brandName` and `displayName`
      using the decision rules.
- [ ] Cite the source (legal-name clause, official website) for each `brandName`.
- [ ] Note in the PR any case the rules don't cover clearly, and propose a rule change in the
      same PR or a follow-up issue.
- [ ] Split into two PRs (SEDPEs first, then financing companies) to keep reviews small.

**Done when** both PRs are merged, with all 27 entities covered and every non-null value sourced.

---

## Issue 3: Digital flag and operating status for the 31 banks

**Contributor profile:** knows the Colombian banking landscape. Some research needed.

**Context.** We want to tell digital-only banks from traditional ones, and spot banks that are
licensed but not yet operating. For example, one bank in the 2026-11-29 snapshot still has
"Pendiente" in several fields. See the `isDigital` and `operatingStatus` rules in §5 of
`SCHEMA-PROPOSAL.md`.

**Tasks**

- [ ] For each bank (`entityTypeCode` 1) in `scope.json`, determine `isDigital` and
      `operatingStatus` with sources (SFC resolutions or press releases, the bank's official site).
- [ ] Where evidence is incomplete, use `null` / `unknown` and explain in `notes`. Don't guess.
- [ ] Comment on the `SCHEMA-PROPOSAL.md` review questions 2 and 4 based on what you found.
- [ ] Keep each PR to at most ~10 banks.

**Done when** all 31 banks have a reviewed `isDigital` and `operatingStatus` (or an explicit
`null` / `unknown` with notes), and your feedback on the rules is recorded.

---

## For every issue

- Read [`CONTRIBUTING.md`](CONTRIBUTING.md) first, especially the source-citation rules.
- Use the **Financial institution classification** issue template for any new entity-level
  question you find while working.
- Ask in the issue if anything is unclear. Public discussion helps the next contributor.
