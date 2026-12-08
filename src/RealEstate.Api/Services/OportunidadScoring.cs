namespace RealEstate.Api.Services;

// Puntaje/Confianza/Explanation math shared by OportunidadService's live per-viewport path and
// GeomarketingController's region-wide precomputed path — one implementation of the blend
// formula instead of two that could silently drift apart.
public static class OportunidadScoring
{
    // Original, never-measured starting point for vialidad/acceso's weight in the final Puntaje —
    // only used to seed OportunidadSettings' single row (see its migration). The live weight
    // always comes from that row (admin-editable via GeomarketingController's settings
    // endpoints), never this constant, so Blend takes it as a parameter instead.
    public const double DefaultVialidadWeight = 0.25;

    // Blends in vialidad only when both signals have real data — a demand-only AGEB (no neighbor
    // population to rank with) has no base to blend onto, and a vialidad-less one just keeps the
    // pure demand percentile instead of silently treating "couldn't check" as "no vialidad"
    // (which would unfairly drag its score toward 0).
    public static double? Blend(double? demandaPercentil, double? vialidadScore, double vialidadWeight) =>
        (demandaPercentil, vialidadScore) switch
        {
            (null, _) => null,
            (var d, null) => d,
            (var d, var v) => Math.Round(d!.Value * (1 - vialidadWeight) + v!.Value * vialidadWeight, 1)
        };

    // Confianza combina cuántos AGEB vecinos aportaron población (más vecinos = estimación de
    // poblacionVecindad menos sensible a un solo AGEB atípico), si la búsqueda DENUE de oferta
    // funcionó para este AGEB — un 0 real de competidores pesa igual que encontrar varios; solo
    // un OfertaVecindad nulo (falla de la llamada) resta confianza — y, más suave (0.8 en vez de
    // 0.5: vialidad pesa menos que la demanda en Puntaje, aunque el peso exacto ahora es
    // ajustable — ver OportunidadSettings), si la señal de vialidad también se pudo calcular —
    // de lo contrario Puntaje ya cayó de vuelta al percentil de demanda solo, y confianza debe
    // reflejar que esa parte quedó sin verificar.
    public static double? Confianza(int? poblacionVecindad, int neighborCount, int? ofertaVecindad, double? vialidadScore) =>
        poblacionVecindad is null
            ? null
            : Math.Round(Math.Clamp(neighborCount / 3.0, 0, 1) * (ofertaVecindad is null ? 0.5 : 1.0) * (vialidadScore is null ? 0.8 : 1.0) * 100, 0);

    public static string Explanation(int? poblacionVecindad, int? ofertaVecindad, int? ofertaEnPoligono, string? ofertaDataSource, double? huffCapturedDemand, string? vialidadExplanation, bool regionWide, int? sameBrandNearby = null)
    {
        var baseExplanation = (poblacionVecindad, ofertaVecindad) switch
        {
            (null, _) => "Sin AGEB vecinos con población registrada en este radio.",
            (var pop, null) => $"Población de vecindad: {pop:N0} hab. en {OportunidadSignalCalculator.NeighborhoodRadiusMeters:N0} m. No se pudo consultar la oferta cercana (DENUE).",
            // DENUE (el directorio de INEGI) a veces no tiene registrada una tienda que sí existe
            // (ver OportunidadSignalCalculator.FetchCompetitorsAsync) — cuando Google Places fue
            // quien realmente encontró la oferta, se marca aquí para que el dato nunca se confunda
            // con un registro oficial de INEGI. ofertaEnPoligono se menciona solo cuando difiere
            // de ofertaVecindad (si coinciden, el polígono exacto no añade información nueva) —
            // así una propiedad en el límite de un AGEB puede ver "0 dentro del polígono exacto"
            // junto a "3 en el radio" en vez de que un número oculte al otro.
            (var pop, var ofe) => $"Población de vecindad: {pop:N0} hab., {ofe:N0} tiendas de este giro en {OportunidadSignalCalculator.NeighborhoodRadiusMeters:N0} m.{(ofertaDataSource == "google_places" ? " (oferta vía Google Places, DENUE no tenía registro)" : "")}{(ofertaEnPoligono is { } poligono && poligono != ofe ? $" De esas, {poligono:N0} están dentro del polígono exacto de esta zona." : "")}"
        };
        // Huff: cuántas de esas personas elegirían realmente una tienda nueva aquí en vez de la
        // competencia existente, ya tomando en cuenta qué tan cerca está cada una (ver
        // OportunidadSignalCalculator.ComputeHuffCapturedDemand) — distinto de solo contar
        // competidores, que no distingue uno a 50 m de otro a 950 m.
        var withHuff = huffCapturedDemand is { } huff ? $"{baseExplanation} Clientes potenciales estimados para una tienda nueva aquí (modelo de Huff): {huff:N0}." : baseExplanation;
        // Only worth saying when there's at least one — "0 son de tu propia marca" adds nothing a
        // reader doesn't already assume. Only ever set for the handful of giros tied to one
        // specific chain (BusinessTypeCriteria.OwnBrandNames); null for every generic-category giro.
        var withCannibalizacion = sameBrandNearby is { } propios && propios > 0
            ? $"{withHuff} De esas tiendas, {propios:N0} son de tu propia marca (canibalización, no competencia real)."
            : withHuff;
        var withVialidad = vialidadExplanation is { } v ? $"{withCannibalizacion} {v}" : withCannibalizacion;
        return regionWide ? $"{withVialidad} Percentil calculado contra toda la zona de cobertura." : withVialidad;
    }
}
