using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IOportunidadService
{
    // One OportunidadDto per AGEB in agebsInView (same order), each "habitantes por tienda de
    // giro cercana" — no Boundary set here, same as IAppreciationPotentialService.ScoreAgebAsync:
    // the caller already has the AgebPopulation and fills Boundary itself.
    Task<List<OportunidadDto>> AnalyzeAsync(List<AgebPopulation> agebsInView, BusinessTypeCriteria giro, CancellationToken cancellationToken = default);
}

// "Mapa de oportunidad" — live, per-viewport fallback. GeomarketingController's GetOportunidad
// prefers OportunidadRecomputeService's region-wide precomputed OportunidadScore rows when every
// AGEB in view already has one for the requested giro; this is what runs instead for any
// giro/area the admin hasn't recomputed yet, ranking AGEBs only against the handful currently on
// screen (documented limitation — see AnalyzeAsync's own comment).
public class OportunidadService : IOportunidadService
{
    private readonly IOportunidadSignalCalculator _signalCalculator;
    private readonly IOportunidadSettingsProvider _settingsProvider;

    public OportunidadService(IOportunidadSignalCalculator signalCalculator, IOportunidadSettingsProvider settingsProvider)
    {
        _signalCalculator = signalCalculator;
        _settingsProvider = settingsProvider;
    }

    // VialidadScore null means the Overpass check failed/timed out for this AGEB — excluded from
    // Puntaje (falls back to the demand percentile alone), not scored as 0 (espacial-design-rules
    // #1's "no filler value" reasoning applies here too: a real "no vialidad" 0 and "couldn't
    // check" null must stay distinguishable).
    private record RawSignal(string Cvegeo, int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad, int? OfertaEnPoligono, string? OfertaDataSource, double? HuffCapturedDemand, int? SameBrandNearby, double? VialidadScore, string? VialidadExplanation);

    public async Task<List<OportunidadDto>> AnalyzeAsync(List<AgebPopulation> agebsInView, BusinessTypeCriteria giro, CancellationToken cancellationToken = default)
    {
        // Materialized once (ToList) — each entry starts its own task immediately; re-enumerating
        // a lazy Select here would re-run ComputeRawAsync (and its DENUE/Overpass calls) a second
        // time per AGEB.
        var rawTasks = agebsInView.Select(a => ComputeRawAsync(a, giro, cancellationToken)).ToList();
        var settingsTask = _settingsProvider.GetAsync(cancellationToken);
        await Task.WhenAll(rawTasks.Cast<Task>().Append(settingsTask));
        var raw = rawTasks.Select(t => t.Result).ToArray();
        var settings = settingsTask.Result;

        // Percentil DENTRO del viewport visible, no region-wide — ver OportunidadRecomputeService
        // para el cálculo region-wide que GetOportunidad prefiere cuando ya existe. Ranked by
        // HuffCapturedDemand (modelo de Huff — ver OportunidadSignalCalculator), no el simple
        // habPorTienda de antes: más clientes capturados por una tienda nueva en este sitio = más
        // oportunidad, así que se ordena ascendente y el percentil crece con el ranking.
        var ranked = raw
            .Where(r => r.HuffCapturedDemand is not null)
            .OrderBy(r => r.HuffCapturedDemand)
            .ToList();

        var rankedCount = ranked.Count;
        var demandPercentileByCvegeo = new Dictionary<string, double>();
        for (var i = 0; i < rankedCount; i++)
        {
            demandPercentileByCvegeo[ranked[i].Cvegeo] = rankedCount > 1 ? Math.Round(i / (double)(rankedCount - 1) * 100, 1) : 50.0;
        }

        return raw.Select(r => ToDto(r, demandPercentileByCvegeo, settings.VialidadWeight)).ToList();
    }

    private static OportunidadDto ToDto(RawSignal r, Dictionary<string, double> demandPercentileByCvegeo, double vialidadWeight)
    {
        var demandPercentile = demandPercentileByCvegeo.TryGetValue(r.Cvegeo, out var p) ? p : (double?)null;

        return new OportunidadDto
        {
            Cvegeo = r.Cvegeo,
            Puntaje = OportunidadScoring.Blend(demandPercentile, r.VialidadScore, vialidadWeight),
            DemandaPercentil = demandPercentile,
            Confianza = OportunidadScoring.Confianza(r.PoblacionVecindad, r.NeighborCount, r.OfertaVecindad, r.VialidadScore),
            PoblacionVecindad = r.PoblacionVecindad,
            OfertaVecindad = r.OfertaVecindad,
            OfertaEnPoligono = r.OfertaEnPoligono,
            HuffCapturedDemand = r.HuffCapturedDemand,
            SameBrandNearby = r.SameBrandNearby,
            VialidadScore = r.VialidadScore,
            Explanation = OportunidadScoring.Explanation(r.PoblacionVecindad, r.OfertaVecindad, r.OfertaEnPoligono, r.OfertaDataSource, r.HuffCapturedDemand, r.VialidadExplanation, regionWide: false, r.SameBrandNearby)
        };
    }

    private async Task<RawSignal> ComputeRawAsync(AgebPopulation ageb, BusinessTypeCriteria giro, CancellationToken cancellationToken)
    {
        var centroid = ageb.Boundary.Centroid;
        var lat = centroid.Y;
        var lng = centroid.X;

        // Both independent of each other — run concurrently (not one-after-another) so one AGEB's
        // total wait is the slowest of the two, not their sum.
        var demandTask = _signalCalculator.ComputeDemandSignalAsync(ageb.Cvegeo, lat, lng, giro, cancellationToken);
        var vialidadTask = _signalCalculator.ComputeVialidadSignalAsync(ageb.Cvegeo, lat, lng, cancellationToken);
        await Task.WhenAll(demandTask, vialidadTask);

        var demand = demandTask.Result;
        var (vialidadScore, vialidadExplanation) = vialidadTask.Result;

        return new RawSignal(ageb.Cvegeo, demand.PoblacionVecindad, demand.NeighborCount, demand.OfertaVecindad, demand.OfertaEnPoligono, demand.OfertaDataSource, demand.HuffCapturedDemand, demand.SameBrandNearby, vialidadScore, vialidadExplanation);
    }
}
