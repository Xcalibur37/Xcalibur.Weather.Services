using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from Météo-France
/// Note: Météo-France public data API requires authentication.
/// For now, falls back to METAR for French locations.
/// Alternative: https://portail-api.meteofrance.fr/ (requires free API key)
/// </summary>
public class MeteoFranceObservationService : ObservationServiceBase
{
    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected override WeatherRegion Region => WeatherRegion.France;

    /// <summary>
    /// Initializes a new instance of the <see cref="MeteoFranceObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    public MeteoFranceObservationService(
        HttpClient httpClient,
        ILogger logger,
        MetarObservationService metarFallback)
        : base(httpClient, logger, metarFallback)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Currently uses METAR fallback as Météo-France API requires authentication.
    /// </summary>
    public override async Task<WeatherObservation?> GetObservationAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        Logger.LogInformation("Météo-France API requires key, using METAR fallback for France");
        return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
    }
}

