namespace RealEstate.Api.Services;

// Names, not secrets — the real access is via the EC2 instance role's own IAM policy
// (realestateapp-eb-feature-flags-policy, scoped to exactly these two environment ARNs plus the
// application ARN), not a key stored here. See EbFeatureFlagsService's own doc comment for the
// admin-facing feature this backs.
public class ElasticBeanstalkOptions
{
    public string ApplicationName { get; set; } = "RealEstateApp";
    public string DevEnvironmentName { get; set; } = "realestateapp-dev";
    public string ProdEnvironmentName { get; set; } = "realestateapp-prod";
}
