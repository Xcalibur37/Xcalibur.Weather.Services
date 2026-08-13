using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from Met Office (UK)
/// Note: Met Office Weather DataHub requires API key registration (free tier available).
/// For now, falls back to METAR for UK locations.
/// Alternative: https://datahub.metoffice.gov.uk/ (requires free API key)
/// </summary>
public class MetOfficeObservationService : ObservationServiceBase
{
    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected override WeatherRegion Region => WeatherRegion.UnitedKingdom;

    /// <summary>
    /// Initializes a new instance of the <see cref="MetOfficeObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    public MetOfficeObservationService(
        HttpClient httpClient,
        ILogger logger,
        MetarObservationService metarFallback)
        : base(httpClient, logger, metarFallback)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Currently uses METAR fallback as Met Office API requires authentication.
    /// </summary>
    public override async Task<WeatherObservation?> GetObservationAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        Logger.LogInformation("Met Office API requires key, using METAR fallback for UK");
        return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
    }
}

