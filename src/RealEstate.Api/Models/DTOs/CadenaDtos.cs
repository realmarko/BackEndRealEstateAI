using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Models.DTOs;

// One line of a EvaluacionCadenaDto's criteria table — mirrors the dossier example's own
// "Criterio / Requerido / Predio / Estado" table (dossier-ejemplo-espacial.pdf page 2).
public class ResultadoCriterioDto
{
    public string Codigo { get; set; } = string.Empty;
    public string Etiqueta { get; set; } = string.Empty;
    public EstadoCriterio Estado { get; set; }
    // Human-readable, not the raw stored value — "320 m²" / "Sí" / "Privado", so the admin panel
    // can render this straight into the table without its own per-Codigo formatting.
    public string? ValorReal { get; set; }
    public string? Requerido { get; set; }
    public bool Excluyente { get; set; }
    public string? Explicacion { get; set; }
}

// GET /api/leads/{id}/evaluaciones — one per active Cadena with a vigente CadenaPerfil, computed
// on demand (not persisted — see EvaluacionCadenasService's own doc comment on why this first cut
// skips spec-tecnica-captacion-cadenas.md's evaluacion_cadena history table).
public class EvaluacionCadenaDto
{
    public Guid CadenaId { get; set; } = Guid.Empty;
    public string CadenaNombre { get; set; } = string.Empty;
    public VeredictoCadena Veredicto { get; set; }
    public decimal Puntaje { get; set; }
    public decimal Confianza { get; set; }
    public List<ResultadoCriterioDto> Criterios { get; set; } = new();
    // Etiqueta of every criterio this Cadena's perfil has but the lead has no value for yet —
    // shown as "qué falta capturar para subir la confianza" (spec section 2.1).
    public List<string> DatosPorCapturar { get; set; } = new();
    public DateOnly PerfilVerificadoEn { get; set; }
    public string? FuenteUrl { get; set; }
}
