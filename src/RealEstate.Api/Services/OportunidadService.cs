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

    public OportunidadService(IOportunidadSignalCalculator signalCalculator)
    {
        _signalCalculator = signalCalculator;
    }

    // VialidadScore null means the Overpass check failed/timed out for this AGEB — excluded from
    // Puntaje (falls back to the demand percentile alone), not scored as 0 (espacial-design-rules
    // #1's "no filler value" reasoning applies here too: a real "no vialidad" 0 and "couldn't
    // check" null must stay distinguishable).
    private record RawSignal(string Cvegeo, int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad, double? VialidadScore, string? VialidadExplanation);

    public async Task<List<OportunidadDto>> AnalyzeAsync(List<AgebPopulation> agebsInView, BusinessTypeCriteria giro, CancellationToken cancellationToken = default)
    {
        var rawTasks = agebsInView.Select(a => ComputeRawAsync(a, giro, cancellationToken));
        var raw = await Task.WhenAll(rawTasks);

        // Percentil DENTRO del viewport visible, no region-wide — ver OportunidadRecomputeService
        // para el cálculo region-wide que GetOportunidad prefiere cuando ya existe. Más
        // habitantes por tienda cercana = más oportunidad, así que se ordena ascendente por
        // habPorTienda y el percentil crece con el ranking.
        var ranked = raw
            .Select(r => new { r.Cvegeo, HabPorTienda = r.PoblacionVecindad is { } pop ? (double?)(pop / (double)((r.OfertaVecindad ?? 0) + 1)) : null })
            .Where(r => r.HabPorTienda is not null)
            .OrderBy(r => r.HabPorTienda)
            .ToList();

        var rankedCount = ranked.Count;
        var demandPercentileByCvegeo = new Dictionary<string, double>();
        for (var i = 0; i < rankedCount; i++)
        {
            demandPercentileByCvegeo[ranked[i].Cvegeo] = rankedCount > 1 ? Math.Round(i / (double)(rankedCount - 1) * 100, 1) : 50.0;
        }

        return raw.Select(r => ToDto(r, demandPercentileByCvegeo)).ToList();
    }

    private static OportunidadDto ToDto(RawSignal r, Dictionary<string, double> demandPercentileByCvegeo)
    {
        var demandPercentile = demandPercentileByCvegeo.TryGetValue(r.Cvegeo, out var p) ? p : (double?)null;

        return new OportunidadDto
        {
            Cvegeo = r.Cvegeo,
            Puntaje = OportunidadScoring.Blend(demandPercentile, r.VialidadScore),
            DemandaPercentil = demandPercentile,
            Confianza = OportunidadScoring.Confianza(r.PoblacionVecindad, r.NeighborCount, r.OfertaVecindad, r.VialidadScore),
            PoblacionVecindad = r.PoblacionVecindad,
            OfertaVecindad = r.OfertaVecindad,
            VialidadScore = r.VialidadScore,
            Explanation = OportunidadScoring.Explanation(r.PoblacionVecindad, r.OfertaVecindad, r.VialidadExplanation, regionWide: false)
        };
    }

    private async Task<RawSignal> ComputeRawAsync(AgebPopulation ageb, BusinessTypeCriteria giro, CancellationToken cancellationToken)
    {
        var centroid = ageb.Boundary.Centroid;
        var lat = centroid.Y;
        var lng = centroid.X;

        // All three independent of each other — run concurrently (not one-after-another) so one
        // AGEB's total wait is the SLOWEST of the three, not their sum.
        var poblacionTask = _signalCalculator.ComputePoblacionVecindadAsync(ageb.Cvegeo, lat, lng, cancellationToken);
        var ofertaTask = _signalCalculator.ComputeOfertaVecindadAsync(ageb.Cvegeo, giro, lat, lng, cancellationToken);
        var vialidadTask = _signalCalculator.ComputeVialidadSignalAsync(ageb.Cvegeo, lat, lng, cancellationToken);
        await Task.WhenAll(poblacionTask, ofertaTask, vialidadTask);

        var (poblacionVecindad, neighborCount) = poblacionTask.Result;
        var ofertaVecindad = ofertaTask.Result;
        var (vialidadScore, vialidadExplanation) = vialidadTask.Result;

        return new RawSignal(ageb.Cvegeo, poblacionVecindad, neighborCount, ofertaVecindad, vialidadScore, vialidadExplanation);
    }
}
