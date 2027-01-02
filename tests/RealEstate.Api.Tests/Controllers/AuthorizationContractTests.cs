using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using RealEstate.Api.Controllers;

namespace RealEstate.Api.Tests.Controllers;

public class AuthorizationContractTests
{
    // Writes anyone may call without a session. Adding to this list is a security decision: each
    // entry is a public form, part of signing in, or checks its own shared key.
    private static readonly HashSet<string> AnonymousWrites =
    [
        "Agents.RecordView", "Agents.Contact", "Owners.RecordView", "Owners.Contact",
        "Auth.Register", "Auth.Login", "Auth.Google", "Auth.Facebook", "Auth.VerifyEmail",
        "Auth.ResendVerificationCode", "Auth.ForgotPassword", "Auth.ResetPassword", "Auth.Refresh", "Auth.Logout",
        "Errors.Report", "PageViews.Record", "Inquiries.Create", "Leads.CreateSellerLead",
        "Fraccionamientos.Contact", "Fraccionamientos.IngestCandidates",
        "Geomarketing.AreaDemographics",
        "ListingComparables.Cma",
        "Listings.RecordView", "Listings.ParseMapSearch", "Listings.ContactOwner", "Listings.ProdSyncImport", "VerifiedStores.ProdSyncImport",
    ];

    private static readonly IEnumerable<(string Name, Type Controller, MethodInfo Action)> Actions =
        from controller in typeof(ListingsController).Assembly.GetTypes()
        where controller.IsSubclassOf(typeof(ControllerBase)) && !controller.IsAbstract
        from action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        where action.GetCustomAttributes<HttpMethodAttribute>().Any()
        select ($"{controller.Name.Replace("Controller", "")}.{action.Name}", controller, action);

    private static bool RequiresSession(Type controller, MethodInfo action) =>
        !action.IsDefined(typeof(AllowAnonymousAttribute)) &&
        (action.IsDefined(typeof(AuthorizeAttribute)) || controller.IsDefined(typeof(AuthorizeAttribute)));

    [Fact]
    public void EveryWriteRequiresASessionUnlessListed()
    {
        var unexpected = Actions
            .Where(a => a.Action.GetCustomAttributes<HttpMethodAttribute>().Any(h => h.HttpMethods.Any(m => m != "GET")))
            .Where(a => !RequiresSession(a.Controller, a.Action) && !AnonymousWrites.Contains(a.Name))
            .Select(a => a.Name)
            .ToList();

        Assert.Empty(unexpected);
    }

    [Theory]
    [InlineData("ListingViabilityReports.GetViabilityReportPdf")]
    [InlineData("ListingViabilityReports.RequestViabilityReport")]
    public void ViabilityReportsRequireASession(string name)
    {
        var (_, controller, action) = Actions.Single(a => a.Name == name);

        Assert.True(RequiresSession(controller, action));
    }

    [Theory]
    [InlineData("Properties.CreateProperty")]
    [InlineData("VerifiedStores.List")]
    [InlineData("VerifiedStores.Chains")]
    [InlineData("VerifiedStores.Create")]
    [InlineData("VerifiedStores.Delete")]
    [InlineData("VerifiedStores.SendToProd")]
    [InlineData("PaidCalls.Get")]
    [InlineData("Errors.List")]
    [InlineData("Leads.List")]
    [InlineData("EbFeatureFlags.GetAll")]
    [InlineData("PageViews.Stats")]
    [InlineData("Listings.SendToProd")]
    [InlineData("Listings.Transfer")]
    public void AdminOnlyActionsRequireTheAdminRole(string name)
    {
        var (_, controller, action) = Actions.Single(a => a.Name == name);
        var roles = action.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(controller.GetCustomAttributes<AuthorizeAttribute>())
            .Select(a => a.Roles);

        Assert.Contains("Admin", roles);
    }
}
