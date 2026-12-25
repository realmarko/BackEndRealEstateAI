using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Extensions;

public static class ListingSearchExtensions
{
    // The filters of GET /api/listings that only need the listing and its address. Brokerage
    // company (another DbContext) and the map bounding box (PostGIS + validation) stay in the
    // controller.
    public static IQueryable<Listing> ApplyFilters(this IQueryable<Listing> query, ListingSearchQuery q)
    {
        if (!string.IsNullOrWhiteSpace(q.City))
            query = query.Where(l => l.Address!.CityLower == q.City!.ToLower());
        if (q.ListingType.HasValue)
            query = query.Where(l => l.ListingType == q.ListingType);
        if (q.PropertyType.HasValue)
            query = query.Where(l => l.PropertyType == q.PropertyType);
        if (q.MinPrice.HasValue)
            query = query.Where(l => l.Price >= q.MinPrice);
        if (q.MaxPrice.HasValue)
            query = query.Where(l => l.Price <= q.MaxPrice);
        if (q.MinBedrooms.HasValue)
            query = query.Where(l => l.Bedrooms >= q.MinBedrooms);
        if (q.MinBathrooms.HasValue)
            query = query.Where(l => l.Bathrooms >= q.MinBathrooms);
        if (q.BrokerageId.HasValue)
            query = query.Where(l => l.BrokerageId == q.BrokerageId);
        if (!string.IsNullOrWhiteSpace(q.ViableForBusinessType))
            query = query.Where(l => l.ViabilityMatches.Any(m => m.BusinessTypeKey == q.ViableForBusinessType)
                && (!Listing.CommercialViabilityHousePropertyTypes.Contains(l.PropertyType)
                    || l.LotSizeSqm >= Listing.MinHouseLotSizeSqm));
        if (q.CornerLot.HasValue)
            query = query.Where(l => l.IsCornerLot == q.CornerLot);
        if (q.VialidadType.HasValue)
            query = query.Where(l => l.PrimaryVialidadType == q.VialidadType);
        if (q.PavedStreet.HasValue)
        {
            bool? paved = q.PavedStreet switch { PavedStreetFilter.Paved => true, PavedStreetFilter.Unpaved => false, _ => null };
            query = query.Where(l => l.HasPavedStreet == paved);
        }
        if (q.AcceptsCashPayment.HasValue)
            query = query.Where(l => l.AcceptsCashPayment == q.AcceptsCashPayment);
        if (q.AcceptsBankFinancing.HasValue)
            query = query.Where(l => l.AcceptsBankFinancing == q.AcceptsBankFinancing);
        if (q.AcceptsInfonavitFovissste.HasValue)
            query = query.Where(l => l.AcceptsInfonavitFovissste == q.AcceptsInfonavitFovissste);

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            // Matched as one string, the way a card shows it, so "colonia, ciudad" finds it.
            query = query.Where(l =>
                l.Title.ToLower().Contains(term) ||
                (l.Address!.Street + ", " + l.Address!.Colonia + ", " + l.Address!.City + ", " + l.Address!.State)
                    .ToLower().Contains(term));
        }

        return query;
    }
}
