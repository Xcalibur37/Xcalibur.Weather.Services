using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Abstract base class for regional observation services.
/// Provides common functionality including METAR fallback and region assignment.
/// </summary>
public abstract class ObservationServiceBase : IObservationProvider
{
    /// <summary>
    /// HTTP client for making API requests
    /// </summary>
    protected readonly HttpClient Http;

    /// <summary>
    /// Logger for the service
    /// </summary>
    protected readonly ILogger Logger;

    /// <summary>
    /// METAR fallback service for when regional service is unavailable
    /// </summary>
    protected readonly MetarObservationService MetarFallback;

    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected abstract WeatherRegion Region { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservationServiceBase"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    protected ObservationServiceBase(
        HttpClient httpClient, ILogger logger, MetarObservationService metarFallback)
    {
        Http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        MetarFallback = metarFallback ?? throw new ArgumentNullException(nameof(metarFallback));
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Default implementation uses METAR fallback with region assignment.
    /// Override this method to provide region-specific implementation.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The nearest weather observation or <c>null</c> if none is found.</returns>
    public virtual async Task<WeatherObservation?> GetObservationAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        // Default implementation: use METAR fallback with region assignment
        var observation = await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
        return observation;
    }

    /// <summary>
    /// Gets observation from METAR fallback service and assigns the correct region and source.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Weather observation with region and source assigned.</returns>
    protected async Task<WeatherObservation?> GetMetarFallbackAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken)
    {
        var observation = await MetarFallback.GetObservationAsync(latitude, longitude, cancellationToken);
        if (observation != null)
        {
            observation.Region = Region;
            observation.Source = "METAR";
        }

        // Return the observation, which might be null if no observation was found
        return observation;
    }
}
