namespace RealEstate.Api.Models.Entities;

public enum ListingType
{
    Sale = 0,
    Rent = 1
}

public enum PropertyType
{
    House = 0,
    Apartment = 1,
    Condo = 2,
    Townhouse = 3,
    Land = 4,
    Commercial = 5,
    ResidentialLand = 6,
    Ranch = 7,
    Office = 8,
    IndustrialWarehouse = 9,
    CommercialLand = 10,
    IndustrialStorage = 11,
    RetailSpace = 12,
    Building = 13,
    Room = 14,
    CommercialStorage = 15,
    IndustrialLand = 16,
    ShoppingPlaza = 17
}

public enum ListingStatus
{
    Active = 0,
    Pending = 1,
    SoldOrRented = 2,
    Removed = 3
}

public enum OperationType
{
    Sale = 0,
    Rent = 1
}

public enum PropertyStatus
{
    Available = 0,
    Sold = 1,
    Rented = 2
}

// Buyer-qualification questions asked when someone contacts an agent/owner about a listing —
// see Inquiry.FundingMethod/Timeline and InquiriesController.
public enum FundingMethod
{
    Cash = 0,
    BankLoan = 1,
    InfonavitFovissste = 2,
    NotSure = 3
}

public enum PurchaseTimeline
{
    ReadyNow = 0,
    OneToThreeMonths = 1,
    ThreeToSixMonths = 2,
    JustBrowsing = 3
}

// See ErrorLog — where an error was caught: an unhandled exception in the API, or a JS error
// the frontend reported itself (nothing here catches the frontend's errors for it).
public enum ErrorSource
{
    Backend = 0,
    Frontend = 1
}

public enum ErrorSeverity
{
    Warning = 0,
    Error = 1,
    Critical = 2
}

// The seller-lead funnel from the business plan's own "Embudo de referencia" (contactos ->
// fichas completas -> cumple mínimos -> exclusivas -> dossiers -> cierres) — tracked on Lead
// itself (see its own doc comment) rather than a separate pipeline table, since this is a single
// linear status per lead, not a multi-step process with per-stage documents like PipelineStage.
// Serialized as its member name (not the usual raw int every other enum in this codebase uses,
// e.g. PropertyType via PROPERTY_TYPE_TO_NUMBER on the frontend) — this one has no dedicated
// number<->label mapping table on the frontend, and the CRM list/filter needs a readable value
// either way, so the wire format itself carries the name instead of a second lookup table.
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum LeadStatus
{
    Nuevo = 0,
    Contactado = 1,
    FichaCompleta = 2,
    CumpleMinimos = 3,
    ExclusivaFirmada = 4,
    DossierEnviado = 5,
    Cerrado = 6,
    Descartado = 7
}

// A proxy for AGEB-level socioeconomic status, estimated from public INEGI Census 2020
// indicators (schooling, home internet/car/computer ownership, crowding) via percentile
// ranking within the imported AGEBs. NOT the AMAI NSE classification (A/B/C+/C/D+/D/E) that
// retail chains normally license commercially — that data is proprietary and not something
// this app has access to. Quintile-based by construction (see the AGEB socioeconomic import
// script), so each level holds roughly a fifth of AGEBs with enough source data to score.
public enum SocioeconomicLevel
{
    Bajo = 0,
    MedioBajo = 1,
    Medio = 2,
    MedioAlto = 3,
    Alto = 4
}

// Land tenure classification used in Mexican real estate. Ejidal/Comunal land is held under
// the Ley Agraria's social/communal regime (originally agrarian-reform land) rather than full
// private title, which materially affects whether/how it can be bought, sold, or financed —
// EnRegularizacion covers land in the process of converting from ejidal to private title.
public enum LandTenureType
{
    Privado = 0,
    Ejidal = 1,
    Comunal = 2,
    EnRegularizacion = 3
}

// Simplified single "primary road type" classifier for a lot's main frontage. Deliberately not
// a full per-frontage breakdown (a corner lot can have a different vialidad on each side) — see
// IsCornerLot/StreetFrontageCount on Listing for the corner-lot detail; this enum only captures
// the most relevant frontage for a quick filter/summary.
public enum VialidadType
{
    AvenidaPrincipal = 0,
    CalleSecundaria = 1,
    Privada = 2
}

public enum LotShapeType
{
    Regular = 0,
    Irregular = 1
}

public enum TopographyType
{
    Plana = 0,
    Inclinada = 1
}

// Applies to any built structure (house, apartment, commercial unit — not raw land), unlike the
// land-only enums above.
public enum ConstructionConditionType
{
    Nueva = 0,
    Usada = 1,
    Remodelada = 2,
    EnObra = 3
}

// The dominant facade orientation — a single cardinal/intercardinal value, same simplification
// as VialidadType's single "primary road" above rather than a per-wall breakdown.
public enum CardinalOrientationType
{
    Norte = 0,
    Sur = 1,
    Este = 2,
    Oeste = 3,
    Noreste = 4,
    Noroeste = 5,
    Sureste = 6,
    Suroeste = 7
}

// How a CadenaCriterio compares the lead's real value against the requirement — see
// EvaluacionCadenasService. "Gt" isn't in spec-tecnica-captacion-cadenas.md's own stated list
// ('gte','lte','between','eq','in','bool_true') but IS used by its own seed data (3B's frente_m
// > 10, strictly), so it's included here to match the real seed rather than the prose above it.
public enum CriterioOperador
{
    Gte = 0,
    Gt = 1,
    Lte = 2,
    Between = 3,
    Eq = 4,
    In = 5,
    BoolTrue = 6
}

// Where a CadenaPerfil's requirements came from — shown next to every requirement in the UI
// (espacial-design-rules #6) so a visitor/admin can tell a chain's own published minimum from
// this app's own best guess. 'Inferido' profiles (see the business plan's Bodega Aurrerá Express
// note) never produce an Excluyente=true criterio until a real source replaces them.
public enum FuenteTipo
{
    Oficial = 0,
    ContactoExpansion = 1,
    Prensa = 2,
    Inferido = 3
}

// Serialized as its member name — same reasoning as LeadStatus above: the admin CRM panel needs
// a readable value and has no separate number<->label table for this one.
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum EstadoCriterio
{
    Cumple = 0,
    NoCumple = 1,
    FaltaDato = 2
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum VeredictoCadena
{
    Cumple = 0,
    NoCumple = 1,
    Posible = 2,
    SinPerfil = 3
}
