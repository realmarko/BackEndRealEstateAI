using Amazon.ElasticBeanstalk;
using Amazon.ElasticBeanstalk.Model;
using Microsoft.Extensions.Options;
using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

// Backs the admin-only "Banderas de EBS" page: lets an Admin flip a small, curated set of boolean
// kill switches (today just GoogleMaps__PlacesApiEnabled) on dev/prod directly from the website,
// instead of needing the AWS console or CLI. Deliberately NOT a free-form environment-variable
// editor — KnownFlags below is the entire surface an Admin can touch, so a bug here or a
// compromised Admin account can't repoint the DB connection string or a signing key. The EC2
// instance role (aws-elasticbeanstalk-ec2-role) only has elasticbeanstalk:DescribeConfigurationSettings
// and elasticbeanstalk:UpdateEnvironment, scoped to exactly these two environment ARNs — see
// realestateapp-eb-feature-flags-policy.
public interface IEbFeatureFlagsService
{
    Task<List<EbFeatureFlagDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task SetFlagAsync(string key, string environment, bool value, CancellationToken cancellationToken = default);
}

// Add a new entry here (and nowhere else) to expose another boolean EBS env var to this admin
// page — Key must already exist as a bool-typed option in GoogleMapsOptions or whichever
// Options class reads it (false/missing both read as "off", matching every fail-closed flag's own
// C# default).
public record EbFeatureFlagDefinition(string Key, string Label, string Description);

public class EbFeatureFlagsService : IEbFeatureFlagsService
{
    private const string EnvironmentNamespace = "aws:elasticbeanstalk:application:environment";

    private static readonly EbFeatureFlagDefinition[] KnownFlags =
    [
        new("GoogleMaps__PlacesApiEnabled", "Google Places API (New)",
            "Cuando está apagada, ningún endpoint del backend consulta Places API (New) — evita cobros de Google. Al prenderla, GooglePlacesService vuelve a usarse como respaldo cuando DENUE no tiene un giro registrado.")
    ];

    private readonly IAmazonElasticBeanstalk _eb;
    private readonly ElasticBeanstalkOptions _options;
    private readonly ILogger<EbFeatureFlagsService> _logger;

    public EbFeatureFlagsService(IAmazonElasticBeanstalk eb, IOptions<ElasticBeanstalkOptions> options, ILogger<EbFeatureFlagsService> logger)
    {
        _eb = eb;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<List<EbFeatureFlagDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var devValues = await ReadEnvironmentVariablesAsync(_options.DevEnvironmentName, cancellationToken);
        var prodValues = await ReadEnvironmentVariablesAsync(_options.ProdEnvironmentName, cancellationToken);

        return KnownFlags
            .Select(flag => new EbFeatureFlagDto(
                flag.Key,
                flag.Label,
                flag.Description,
                ParseBool(devValues.GetValueOrDefault(flag.Key)),
                ParseBool(prodValues.GetValueOrDefault(flag.Key))))
            .ToList();
    }

    public async Task SetFlagAsync(string key, string environment, bool value, CancellationToken cancellationToken = default)
    {
        var flag = KnownFlags.FirstOrDefault(f => f.Key == key)
            ?? throw new ArgumentException($"'{key}' no es una bandera reconocida.", nameof(key));

        var environmentName = environment switch
        {
            "dev" => _options.DevEnvironmentName,
            "prod" => _options.ProdEnvironmentName,
            _ => throw new ArgumentException($"Ambiente '{environment}' inválido, debe ser 'dev' o 'prod'.", nameof(environment))
        };

        await _eb.UpdateEnvironmentAsync(new UpdateEnvironmentRequest
        {
            ApplicationName = _options.ApplicationName,
            EnvironmentName = environmentName,
            OptionSettings =
            [
                new ConfigurationOptionSetting(EnvironmentNamespace, flag.Key, value ? "true" : "false")
            ]
        }, cancellationToken);

        _logger.LogInformation("Admin set EB feature flag {Key}={Value} on {Environment}", flag.Key, value, environmentName);
    }

    // DescribeConfigurationSettings returns the FULL effective configuration (every namespace,
    // platform defaults included) — only the application:environment namespace holds the custom
    // env vars this feature cares about.
    private async Task<Dictionary<string, string>> ReadEnvironmentVariablesAsync(string environmentName, CancellationToken cancellationToken)
    {
        var response = await _eb.DescribeConfigurationSettingsAsync(new DescribeConfigurationSettingsRequest
        {
            ApplicationName = _options.ApplicationName,
            EnvironmentName = environmentName
        }, cancellationToken);

        var settings = response.ConfigurationSettings.FirstOrDefault()?.OptionSettings ?? [];
        return settings
            .Where(s => s.Namespace == EnvironmentNamespace)
            .ToDictionary(s => s.OptionName, s => s.Value, StringComparer.Ordinal);
    }

    // Missing entirely (never set in EBS) reads the same as "false" — matches every flag's own
    // fail-closed C# default (e.g. GoogleMapsOptions.PlacesApiEnabled), so this page always shows
    // the real effective state, not just what's literally present in EBS.
    private static bool ParseBool(string? raw) => bool.TryParse(raw, out var value) && value;
}
