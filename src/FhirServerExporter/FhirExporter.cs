using Hl7.Fhir.Model;
using Microsoft.Extensions.Options;
using Prometheus;

namespace FhirServerExporter;

public class FhirExporter : BackgroundService
{
    private static readonly Gauge ResourceCount = Metrics.CreateGauge(
        "fhir_resource_count",
        "Number of resources stored within the FHIR server by type.",
        new GaugeConfiguration { LabelNames = ["type", "server_name"] }
    );

    private static readonly Counter FetchResourceCountErrors = Metrics.CreateCounter(
        "fhir_fetch_resource_count_failed_total",
        "Number of resource count fetch operations that failed.",
        new CounterConfiguration { LabelNames = ["type", "server_name"] }
    );

    private static readonly Histogram FetchResourceCountDuration = Metrics.CreateHistogram(
        "fhir_fetch_resource_count_duration_seconds",
        "Histogram of resource count fetching durations.",
        new HistogramConfiguration { LabelNames = ["server_name"] }
    );

    private readonly ILogger<FhirExporter> log;
    private readonly AppConfig config;
    private readonly IFhirResourceCounter resourceCounter;
    private readonly IReadOnlyList<ResourceType> resourceTypes;

    public FhirExporter(
        ILogger<FhirExporter> logger,
        IOptions<AppConfig> config,
        IFhirResourceCounter resourceCounter
    )
    {
        log = logger;
        this.config = config.Value;
        this.resourceCounter = resourceCounter;

        if (!string.IsNullOrWhiteSpace(this.config.IncludedResources))
        {
            log.LogInformation(
                "Including only the following resources for counting: {IncludedResources}",
                this.config.IncludedResources
            );
        }

        if (!string.IsNullOrWhiteSpace(this.config.ExcludedResources))
        {
            log.LogInformation(
                "Excluding the following resources from counting: {ExcludedResources}",
                this.config.ExcludedResources
            );
        }

        resourceTypes = GetResourceTypesToCount(
            this.config.IncludedResources,
            this.config.ExcludedResources
        );
    }

    /// <summary>
    /// Determines the resource types to count from comma-separated lists of included and
    /// excluded resource type names. If no resources are explicitly included, all resource types
    /// supported by the FHIR model are counted.
    /// </summary>
    /// <exception cref="InvalidOperationException">An included resource name is not a valid resource type.</exception>
    public static IReadOnlyList<ResourceType> GetResourceTypesToCount(
        string? includedResources,
        string? excludedResources
    )
    {
        var included = SplitResourceList(includedResources);
        if (included.Length == 0)
        {
            included = [.. ModelInfo.SupportedResources];
        }

        var excluded = SplitResourceList(excludedResources);

        return
        [
            .. included
                .Except(excluded, StringComparer.OrdinalIgnoreCase)
                .Select(ParseResourceType)
                .Distinct(),
        ];

        static ResourceType ParseResourceType(string name)
        {
            if (Enum.TryParse<ResourceType>(name, ignoreCase: true, out var resourceType))
            {
                return resourceType;
            }

            throw new InvalidOperationException($"'{name}' is not a valid FHIR resource type.");
        }
    }

    protected override async System.Threading.Tasks.Task ExecuteAsync(
        CancellationToken stoppingToken
    )
    {
        var port = config.MetricsPort;
        var fetchInterval = TimeSpan.FromSeconds(config.FetchIntervalSeconds);

        using var server = new MetricServer(port: port);
        server.Start();

        log.LogInformation("FHIR Server Prometheus Exporter running on port {Port}", port);

        while (!stoppingToken.IsCancellationRequested)
        {
            using (FetchResourceCountDuration.WithLabels(config.FhirServerName).NewTimer())
            {
                foreach (var resourceType in resourceTypes)
                {
                    await UpdateResourceCountAsync(resourceType, stoppingToken);
                }
            }

            await System.Threading.Tasks.Task.Delay(fetchInterval, stoppingToken);
        }

        await server.StopAsync();
    }

    private static string[] SplitResourceList(string? resources) =>
        resources?.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        ) ?? [];

    private async System.Threading.Tasks.Task UpdateResourceCountAsync(
        ResourceType resourceType,
        CancellationToken cancellationToken
    )
    {
        var typeName = resourceType.ToString();

        log.LogDebug("Fetching resource count for {ResourceType}", typeName);
        try
        {
            var total = await resourceCounter.GetResourceCountAsync(
                resourceType,
                cancellationToken
            );

            log.LogDebug("Updating resource count for {ResourceType} to {Count}", typeName, total);

            if (total.HasValue)
            {
                ResourceCount.WithLabels(typeName, config.FhirServerName).Set(total.Value);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Propagate cancellation so the background service can stop cleanly.
            throw;
        }
        catch (Exception exc)
        {
            log.LogError(exc, "Failed to fetch resource count for {ResourceType}", typeName);
            FetchResourceCountErrors.WithLabels(typeName, config.FhirServerName).Inc();
        }
    }
}
