namespace RealEstate.Api.Models.Entities;

// A commercial chain this business tries to place captured terrenos with (Oxxo, 3B, Neto, a
// generic farmacia/pizzería profile, ...) — see spec-tecnica-captacion-cadenas.md section 1.1.
public class Cadena
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public string ModeloAdquisicion { get; set; } = string.Empty;
    public bool Activa { get; set; } = true;
    public string? NotasInternas { get; set; }
    public DateTime CreadoEn { get; set; } = DateTime.UtcNow;

    public ICollection<CadenaPerfil> Perfiles { get; set; } = new List<CadenaPerfil>();
}

// One versioned set of requirements for a Cadena — see spec section 1.2. Only ever one row with
// Vigente=true per Cadena at a time (EvaluacionCadenasService only reads that one); editing
// requirements later means adding a new CadenaPerfil version, not mutating this one, so a past
// EvaluacionCadenaDto a dossier was built from never silently changes after the fact.
public class CadenaPerfil
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CadenaId { get; set; }
    public Cadena? Cadena { get; set; }
    public int Version { get; set; }
    public bool Vigente { get; set; } = true;
    public DateOnly VerificadoEn { get; set; }
    public string? FuenteUrl { get; set; }
    public FuenteTipo FuenteTipo { get; set; }
    public string? Comentarios { get; set; }

    public ICollection<CadenaCriterio> Criterios { get; set; } = new List<CadenaCriterio>();
}

// One requirement within a CadenaPerfil — see spec sections 1.2–1.3 for the Codigo catalog this
// app actually evaluates (EvaluacionCadenasService.GetLeadValue). Deliberately data, not an enum
// of codes: principle 0.1 in the spec is that chain requirements must be editable without a code
// change, and a new Codigo this app can't yet evaluate just reports FaltaDato rather than
// breaking the rest of the profile's evaluation.
public class CadenaCriterio
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PerfilId { get; set; }
    public CadenaPerfil? Perfil { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public CriterioOperador Operador { get; set; }
    public decimal? ValorMin { get; set; }
    public decimal? ValorMax { get; set; }
    // Only meaningful for Operador.In — e.g. regimen_propiedad's "Privado". Comma-separated, not
    // a Postgres text[]/List&lt;string&gt;: EF Core's migration-model comparer can't reliably
    // value-compare a seeded collection property across rebuilds (confirmed live — every restart
    // kept generating a new no-op migration flipping the same array value back and forth), the
    // same class of "non-deterministic HasData" issue as a literal Guid.NewGuid() default.
    public string? ValorTexto { get; set; }
    // If true and the criterio evaluates NoCumple, the whole Cadena verdict is NoCumple
    // regardless of every other criterio's score (spec section 2.1: "un excluyente fallido
    // SIEMPRE gana al puntaje").
    public bool Excluyente { get; set; }
    public decimal Peso { get; set; } = 1;
    public string EtiquetaUsuario { get; set; } = string.Empty;
    public string? Explicacion { get; set; }
}
