using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;

namespace RealEstate.Api.Extensions;

public static class OwnerAgentAttachmentExtensions
{
    // Brokerage/company and the agent's own profile photo aren't Listing fields, so the "show
    // properties by brokerage" filter and the listing-detail contact card need them attached
    // here. Resolution/caching lives in OwnerAgentLookupService, shared with InquiriesController.
    // Shared by ListingsController and ListingComparablesController — both resolve owner/agent
    // details for a page of ListingDto results the same way.
    public static async Task AttachOwnerAgentDetailsAsync(this IOwnerAgentLookupService lookup, List<ListingDto> items)
    {
        if (items.Count == 0) return;

        var resolved = await lookup.GetManyAsync(items.Select(i => i.OwnerId));

        foreach (var item in items)
        {
            var info = resolved.GetValueOrDefault(item.OwnerId);
            item.OwnerCompany = info.Company;
            item.OwnerPhotoUrl = info.PhotoUrl;
        }
    }
}
