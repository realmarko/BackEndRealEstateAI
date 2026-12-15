using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// Implements the scoring rules from spec-tecnica-captacion-cadenas.md section 2 — "does this
// captured Lead meet each active Cadena's published minimums". Deliberately does NOT persist a
// history row per calculation (that spec's own evaluacion_cadena table): this first cut only
// needs the admin to see today's answer while reviewing a lead, not an audit trail of how it
// changed over time — add that table later if comparing past evaluations turns out to matter.
public interface IEvaluacionCadenasService
{
    // Loads the lead and every active Cadena with a vigente CadenaPerfil, and evaluates all of
    // them. Returns an empty list (not a 404) for an unknown leadId — the controller already
    // checked the lead exists before calling this.
    Task<IReadOnlyList<EvaluacionCadenaDto>> EvaluarAsync(Guid leadId, CancellationToken cancellationToken = default);

    // The pure core — no DB access, so EvaluacionCadenasServiceTests can build a Lead/Cadena/
    // CadenaPerfil in memory and assert on the result directly, per spec section 2.3.
    EvaluacionCadenaDto Evaluar(Lead lead, Cadena cadena, CadenaPerfil perfil);
}

public class EvaluacionCadenasService : IEvaluacionCadenasService
{
    private readonly ApplicationDbContext _db;

    public EvaluacionCadenasService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<EvaluacionCadenaDto>> EvaluarAsync(Guid leadId, CancellationToken cancellationToken = default)
    {
        var lead = await _db.Leads.AsNoTracking().FirstOrDefaultAsync(l => l.Id == leadId, cancellationToken);
        if (lead is null) return Array.Empty<EvaluacionCadenaDto>();

        var cadenas = await _db.Cadenas
            .AsNoTracking()
            .Where(c => c.Activa)
            .Include(c => c.Perfiles.Where(p => p.Vigente))
                .ThenInclude(p => p.Criterios)
            .ToListAsync(cancellationToken);

        var resultados = new List<EvaluacionCadenaDto>();
        foreach (var cadena in cadenas)
        {
            // A cadena with no vigente perfil yet (SinPerfil in the spec's own veredicto list)
            // has nothing useful to show the admin — skipped rather than returned as a noise row.
            var perfil = cadena.Perfiles.FirstOrDefault();
            if (perfil is null) continue;
            resultados.Add(Evaluar(lead, cadena, perfil));
        }

        return resultados;
    }

    public EvaluacionCadenaDto Evaluar(Lead lead, Cadena cadena, CadenaPerfil perfil)
    {
        var criteriosResultado = new List<ResultadoCriterioDto>();
        var datosPorCapturar = new List<string>();

        decimal pesoTotal = 0, pesoEvaluado = 0, pesoCumplido = 0;
        var excluyenteFallido = false;
        var excluyenteFaltante = false;

        foreach (var criterio in perfil.Criterios)
        {
            var (estado, valorReal) = EvaluarCriterio(lead, criterio);

            criteriosResultado.Add(new ResultadoCriterioDto
            {
                Codigo = criterio.Codigo,
                Etiqueta = criterio.EtiquetaUsuario,
                Estado = estado,
                ValorReal = valorReal,
                Requerido = DescribeRequerido(criterio),
                Excluyente = criterio.Excluyente,
                Explicacion = criterio.Explicacion
            });

            pesoTotal += criterio.Peso;

            if (estado == EstadoCriterio.FaltaDato)
            {
                datosPorCapturar.Add(criterio.EtiquetaUsuario);
                if (criterio.Excluyente) excluyenteFaltante = true;
                continue;
            }

            pesoEvaluado += criterio.Peso;
            if (estado == EstadoCriterio.Cumple) pesoCumplido += criterio.Peso;
            else if (criterio.Excluyente) excluyenteFallido = true;
        }

        var confianza = pesoTotal > 0 ? Math.Round(100m * pesoEvaluado / pesoTotal, 0) : 0;
        var puntaje = pesoEvaluado > 0 ? Math.Round(100m * pesoCumplido / pesoEvaluado, 0) : 0;

        // A failed excluyente always wins over the score (spec: "un excluyente fallido SIEMPRE
        // gana al puntaje" — e.g. a 116 m² terreno with a 7 m frente can't come out as 80%+ just
        // because its other, non-excluyente criteria happen to pass).
        var veredicto = excluyenteFallido
            ? VeredictoCadena.NoCumple
            : excluyenteFaltante
                ? VeredictoCadena.Posible
                : puntaje >= 80 && confianza >= 70
                    ? VeredictoCadena.Cumple
                    : VeredictoCadena.Posible;

        return new EvaluacionCadenaDto
        {
            CadenaId = cadena.Id,
            CadenaNombre = cadena.Nombre,
            Veredicto = veredicto,
            Puntaje = puntaje,
            Confianza = confianza,
            Criterios = criteriosResultado,
            DatosPorCapturar = datosPorCapturar,
            PerfilVerificadoEn = perfil.VerificadoEn,
            FuenteUrl = perfil.FuenteUrl
        };
    }

    // Maps a CadenaCriterio's Codigo to the Lead field it reads — see spec section 1.3's catalog
    // (only the subset this app's Lead model actually captures today; an unrecognized Codigo
    // reports FaltaDato rather than throwing, so adding a new criterio in the seed data ahead of
    // the Lead column that backs it degrades gracefully instead of breaking the whole perfil).
    private static (EstadoCriterio Estado, string? ValorReal) EvaluarCriterio(Lead lead, CadenaCriterio criterio) => criterio.Codigo switch
    {
        "superficie_m2" => EvaluarNumerico(lead.LotSizeSqm, criterio, v => $"{v:0.##} m²"),
        "frente_m" => EvaluarNumerico(lead.FrenteM, criterio, v => $"{v:0.##} m"),
        "fondo_m" => EvaluarNumerico(lead.FondoM, criterio, v => $"{v:0.##} m"),
        "vialidades_principales" => EvaluarNumerico(lead.NumVialidadesPrincipales, criterio, v => v.ToString("0")),
        "es_esquina" => EvaluarBool(lead.EsEsquina, criterio),
        "libre_gravamen" => EvaluarBool(lead.LibreGravamen, criterio),
        "uso_suelo_compatible" => EvaluarBool(lead.UsoSueloCompatible, criterio),
        "calle_pavimentada" => EvaluarBool(lead.CallePavimentada, criterio),
        "regimen_propiedad" => EvaluarTexto(lead.Regimen?.ToString(), criterio),
        _ => (EstadoCriterio.FaltaDato, null)
    };

    private static (EstadoCriterio, string?) EvaluarNumerico(int? valor, CadenaCriterio criterio, Func<decimal, string> format) =>
        EvaluarNumerico(valor.HasValue ? (decimal?)valor.Value : null, criterio, format);

    // A criterio with a null valor_min/valor_max for the operador it declares (spec 2.3's own
    // "criterio con valor_min null no revienta" test) can't be evaluated — reported as FaltaDato,
    // same as a missing lead value, rather than throwing.
    private static (EstadoCriterio, string?) EvaluarNumerico(decimal? valor, CadenaCriterio criterio, Func<decimal, string> format)
    {
        if (valor is null) return (EstadoCriterio.FaltaDato, null);
        var texto = format(valor.Value);

        bool? cumple = criterio.Operador switch
        {
            CriterioOperador.Gte => criterio.ValorMin.HasValue ? valor.Value >= criterio.ValorMin.Value : null,
            CriterioOperador.Gt => criterio.ValorMin.HasValue ? valor.Value > criterio.ValorMin.Value : null,
            CriterioOperador.Lte => criterio.ValorMax.HasValue ? valor.Value <= criterio.ValorMax.Value : null,
            CriterioOperador.Between => criterio.ValorMin.HasValue && criterio.ValorMax.HasValue
                ? valor.Value >= criterio.ValorMin.Value && valor.Value <= criterio.ValorMax.Value
                : null,
            CriterioOperador.Eq => criterio.ValorMin.HasValue ? valor.Value == criterio.ValorMin.Value : null,
            _ => null
        };

        return cumple is null ? (EstadoCriterio.FaltaDato, texto) : (cumple.Value ? EstadoCriterio.Cumple : EstadoCriterio.NoCumple, texto);
    }

    private static (EstadoCriterio, string?) EvaluarBool(bool? valor, CadenaCriterio criterio)
    {
        if (valor is null) return (EstadoCriterio.FaltaDato, null);
        var texto = valor.Value ? "Sí" : "No";
        if (criterio.Operador != CriterioOperador.BoolTrue) return (EstadoCriterio.FaltaDato, texto);
        return (valor.Value ? EstadoCriterio.Cumple : EstadoCriterio.NoCumple, texto);
    }

    private static (EstadoCriterio, string?) EvaluarTexto(string? valor, CadenaCriterio criterio)
    {
        if (string.IsNullOrEmpty(valor)) return (EstadoCriterio.FaltaDato, null);
        if (criterio.Operador != CriterioOperador.In || criterio.ValorTexto is null) return (EstadoCriterio.FaltaDato, valor);
        var opciones = criterio.ValorTexto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var cumple = opciones.Contains(valor, StringComparer.OrdinalIgnoreCase);
        return (cumple ? EstadoCriterio.Cumple : EstadoCriterio.NoCumple, valor);
    }

    private static string DescribeRequerido(CadenaCriterio criterio) => criterio.Operador switch
    {
        CriterioOperador.Gte => $"≥ {criterio.ValorMin}",
        CriterioOperador.Gt => $"> {criterio.ValorMin}",
        CriterioOperador.Lte => $"≤ {criterio.ValorMax}",
        CriterioOperador.Between => $"{criterio.ValorMin}–{criterio.ValorMax}",
        CriterioOperador.Eq => $"{criterio.ValorMin}",
        CriterioOperador.In => criterio.ValorTexto ?? string.Empty,
        CriterioOperador.BoolTrue => "Sí",
        _ => string.Empty
    };
}
