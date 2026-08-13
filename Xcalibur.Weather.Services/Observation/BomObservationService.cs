using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from BOM (Bureau of Meteorology) - Australia
/// Note: BOM provides public JSON observations but actively blocks automated access.
/// For now, this falls back to METAR for Australian locations.
/// Alternative: http://www.bom.gov.au/fwo/[state]/[product].json (requires web scraping registration)
/// </summary>
public class BomObservationService : ObservationServiceBase
{
    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected override WeatherRegion Region => WeatherRegion.Australia;

    /// <summary>
    /// Initializes a new instance of the <see cref="BomObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    public BomObservationService(
        HttpClient httpClient,
        ILogger logger,
        MetarObservationService metarFallback)
        : base(httpClient, logger, metarFallback)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Currently uses METAR fallback as BOM blocks automated access.
    /// </summary>
    public override async Task<WeatherObservation?> GetObservationAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        Logger.LogInformation("BOM direct API not yet implemented, using METAR fallback for Australia");
        return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
    }
}

