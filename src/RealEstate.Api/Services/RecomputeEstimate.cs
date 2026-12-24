namespace RealEstate.Api.Services;

// What a bulk recompute answers instead of running when it wasn't confirmed. MaxPlacesCalls is a
// ceiling on billed Google Places requests: the real number is lower wherever DENUE already has the
// data or the answer is still cached.
public record RecomputeEstimate(int Items, int MaxPlacesCalls, bool PlacesApiEnabled, string Message)
{
    public static RecomputeEstimate For(int items, int callsPerItem, bool placesApiEnabled, string what)
    {
        var max = placesApiEnabled ? items * callsPerItem : 0;
        return new(items, max, placesApiEnabled,
            $"No se ejecutó nada. Recalcularía {items} {what} con un máximo de {max} consultas de pago a Google Places. Repite la llamada con confirm=true para ejecutarlo.");
    }
}
