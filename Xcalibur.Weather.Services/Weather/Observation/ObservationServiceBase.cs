using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Abstract base class for regional observation services.
/// Provides common functionality including METAR fallback and region assignment.
/// </summary>
public abstract class ObservationServiceBase : ApiServiceBase, IObservationProvider
{
    /// <summary>
    /// METAR fallback service for when regional service is unavailable
    /// </summary>
    private readonly MetarObservationService _metarFallback;

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.MetarObservation.TestMetarObservationUrl;

    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected abstract WeatherRegion Region { get; }

    /// <summary>
    /// Gets the time provider used to judge observation freshness.
    /// </summary>
    protected TimeProvider TimeProvider { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservationServiceBase"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    protected ObservationServiceBase(HttpClient httpClient, ILogger logger, MetarObservationService metarFallback,
        TimeProvider? timeProvider = null) : base(httpClient, logger)
    {
        _metarFallback = metarFallback ?? throw new ArgumentNullException(nameof(metarFallback));
        TimeProvider = timeProvider ?? TimeProvider.System;
    }
    
    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Default implementation uses METAR fallback with region assignment.
    /// Override this method to provide region-specific implementation.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The nearest weather observation or <c>null</c> if none is found.</returns>
    public virtual async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        // Default implementation: use METAR fallback with region assignment
        var observation = await GetMetarFallbackAsync(latitude, longitude, token);
        return observation;
    }

    /// <summary>
    /// Gets observation from METAR fallback service and assigns the correct region and source.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Weather observation with region and source assigned.</returns>
    protected async Task<WeatherObservation?> GetMetarFallbackAsync(double latitude, double longitude, CancellationToken token)
    {
        var observation = await _metarFallback.GetAsync(latitude, longitude, token);
        if (observation == null) return observation;
        observation.Region = Region;
        observation.Source = "METAR";

        // Return the observation, which might be null if no observation was found
        return observation;
    }

    /// <summary>
    /// Returns the regional observation when it is acceptable (recent, complete, nearby); otherwise
    /// tries the METAR fallback and returns whichever observation is better. Fields still missing from the
    /// chosen observation are filled from the other source when it is fresh and close enough.
    /// </summary>
    /// <param name="observation">The regional observation (may be <c>null</c>).</param>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The preferred observation, or <c>null</c> if neither source has data.</returns>
    protected async Task<WeatherObservation?> WithMetarFallbackAsync(WeatherObservation? observation, double latitude,
        double longitude, CancellationToken token)
    {
        if (ObservationQuality.IsAcceptable(observation, TimeProvider.GetUtcNow()))
        {
            if (!ObservationSelector.NeedsSupplement(observation!)) return observation;

            // The regional station is good but incomplete (e.g., AMeDAS has no sky data): supplement from METAR
            var donor = await GetMetarFallbackAsync(latitude, longitude, token);
            ObservationSelector.FillGaps(observation!, [donor], TimeProvider.GetUtcNow());
            return observation;
        }

        Logger.LogInformation("{Region}: regional observation is {State}, trying METAR fallback",
            Region, observation == null ? "missing" : "stale, incomplete or distant");

        var fallback = await GetMetarFallbackAsync(latitude, longitude, token);
        var preferred = ObservationQuality.SelectPreferred(observation, fallback, TimeProvider.GetUtcNow());
        if (preferred is null) return null;

        ObservationSelector.FillGaps(preferred, [ReferenceEquals(preferred, fallback) ? observation : fallback], TimeProvider.GetUtcNow());
        return preferred;
    }
}
