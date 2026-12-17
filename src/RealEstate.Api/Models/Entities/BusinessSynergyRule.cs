namespace RealEstate.Api.Models.Entities;

public enum SynergyEffectType
{
    // Positive co-tenancy — a nearby business of NearbyGiroKey makes EvaluatedGiroKey more likely
    // to succeed (e.g. taquería near an OXXO).
    Synergy = 0,
    // Same-market cannibalization between DIFFERENT giros that compete for the same customer
    // trip (e.g. a farmacia independiente near a farmacia de cadena) — distinct from
    // BusinessTypeCriteria.OwnBrandNames, which already handles same-chain cannibalization.
    Cannibalization = 1,
    // Hard legal/normative block (e.g. bar/vinatería within a municipal alcohol-sale distance of
    // a school) — behaves like ViabilityAnalysisService's other hard blockers
    // (SevereHardBlockerScoreCap), not a graded score adjustment.
    RegulatoryBlock = 2
}

// One co-tenancy rule: how having a NearbyGiroKey business within RadiusMeters affects the
// viability of EvaluatedGiroKey. Deliberately directional, not symmetric — a gasolinera benefits
// from a nearby autolavado, but a small autolavado doesn't make a gasolinera next to it viable on
// its own, so each direction that matters gets its own row instead of assuming symmetry. Matched
// at evaluation time against BusinessTypeCriteria.Key (EvaluatedGiroKey) and a detected nearby
// DENUE/Places establishment matched against NearbyGiroKeywords (comma-separated, same
// substring-match convention as BusinessTypeCriteria.OwnBrandNames) — not a nearby
// BusinessTypeCriteria.Key, because most satellite giros (taquería, lavandería, estética) have no
// catalog row of their own, only a name to match against.
public class BusinessSynergyRule
{
    public int Id { get; set; }

    // Matches BusinessTypeCriteria.Key of the giro being scored (the listing's viability report).
    public string EvaluatedGiroKey { get; set; } = string.Empty;

    // Human label for the nearby business category this rule looks for (e.g. "Taquería/antojitos")
    // — shown in the viability report's check detail, same role as BusinessTypeCriteria.DisplayName.
    public string NearbyGiroLabel { get; set; } = string.Empty;

    // Comma-separated keywords matched case-insensitively, substring, against a nearby DENUE/
    // Places establishment's name (e.g. "taqueria,antojitos,tacos") — same convention as
    // BusinessTypeCriteria.OwnBrandNames, chosen deliberately specific (not a generic word) to
    // avoid false positives, per this feature's own Fase 0 validation.
    public string NearbyGiroKeywords { get; set; } = string.Empty;

    public SynergyEffectType EffectType { get; set; }

    // Percentage points added to the giro's score (Synergy) or subtracted from it
    // (Cannibalization) — store as a positive magnitude either way; ViabilityAnalysisService
    // applies the sign itself per EffectType (Math.Abs on subtraction) rather than trusting a
    // sign convention on this field, so a positive value entered for a Cannibalization rule still
    // penalizes instead of silently becoming a bonus. Null and ignored for RegulatoryBlock, which
    // instead caps the score the same way ViabilityAnalysisService's other hard blockers do.
    public int? ScoreDelta { get; set; }

    public int RadiusMeters { get; set; } = 200;

    public string Notes { get; set; } = string.Empty;
}
