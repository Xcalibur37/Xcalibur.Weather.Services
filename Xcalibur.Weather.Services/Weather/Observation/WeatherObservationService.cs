using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Geocoding;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Orchestrates weather observation retrieval by selecting the appropriate regional
/// provider from the location (country first, coordinates as a fallback).
/// </summary>
public class WeatherObservationService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private const int MaxCacheEntries = 50;

    // Regions whose services already fall back to METAR themselves
    private static readonly WeatherRegion[] DefaultRegionsWithBuiltInFallback =
    [
        WeatherRegion.UnitedKingdom, WeatherRegion.Germany, WeatherRegion.France,
        WeatherRegion.Japan, WeatherRegion.Australia
    ];

    private readonly ILogger _logger;
    private readonly IReadOnlyDictionary<WeatherRegion, IObservationProvider> _regionalProviders;
    private readonly IObservationProvider _fallbackProvider;
    private readonly HashSet<WeatherRegion> _regionsWithBuiltInFallback;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();
    private sealed record CacheEntry(WeatherObservation Observation, DateTimeOffset Expires);

    /// <summary>
    /// Initializes a new instance of the <see cref="WeatherObservationService"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="regionalProviders">The provider for each supported region.</param>
    /// <param name="fallbackProvider">The global fallback provider (METAR).</param>
    /// <param name="regionsWithBuiltInFallback">
    /// Regions whose providers already fall back to the global provider, so the orchestrator
    /// does not repeat that call. Defaults to UK, Germany, France, Japan and Australia.
    /// </param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    public WeatherObservationService(ILogger logger, IReadOnlyDictionary<WeatherRegion, IObservationProvider> regionalProviders,
        IObservationProvider fallbackProvider, IReadOnlyCollection<WeatherRegion>? regionsWithBuiltInFallback = null, TimeProvider? timeProvider = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _regionalProviders = regionalProviders ?? throw new ArgumentNullException(nameof(regionalProviders));
        _fallbackProvider = fallbackProvider ?? throw new ArgumentNullException(nameof(fallbackProvider));
        _regionsWithBuiltInFallback = [.. regionsWithBuiltInFallback ?? DefaultRegionsWithBuiltInFallback];
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WeatherObservationService"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="nwsService">The NWS service.</param>
    /// <param name="ecccService">The ECCC service.</param>
    /// <param name="metOfficeService">The Met Office service.</param>
    /// <param name="dwdService">The DWD service.</param>
    /// <param name="meteoFranceService">The Meteo France service.</param>
    /// <param name="jmaService">The JMA service.</param>
    /// <param name="bomService">The BOM service.</param>
    /// <param name="metarService">The METAR service.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    public WeatherObservationService(ILogger logger, NwsObservationService nwsService,
        EcccObservationService ecccService, MetOfficeObservationService metOfficeService,
        DwdObservationService dwdService, MeteoFranceObservationService meteoFranceService,
        JmaObservationService jmaService, BomObservationService bomService, MetarObservationService metarService,
        TimeProvider? timeProvider = null)
        : this(logger, BuildProviders(nwsService, ecccService, metOfficeService, dwdService, meteoFranceService,
            jmaService, bomService), metarService, null, timeProvider)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation for the given location.
    /// The country is used to select the regional service; coordinates are used to find the station.
    /// </summary>
    /// <param name="location">The full address location</param>
    /// <param name="token">The token.</param>
    /// <param name="timeZoneId">Optional time zone id of the location used to localize the timestamp</param>
    /// <returns>
    /// Weather observation or null if not available
    /// </returns>
    /// <exception cref="ArgumentNullException"></exception>
    public async Task<WeatherObservation?> GetObservationAsync(AddressLocationModel location, CancellationToken token = default, string? timeZoneId = null)
    {
        ArgumentNullException.ThrowIfNull(location);

        // Validate and parse the latitude and longitude from the location
        if (!double.TryParse(location.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) ||
            !double.TryParse(location.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude))
        {
            _logger.LogWarning("Invalid location coordinates: {Lat}, {Lon}", location.Latitude, location.Longitude);
            return null;
        }

        // Determine the region based on the location's country code and coordinates
        var region = ObservationRegionResolver.DetermineRegion(location, latitude, longitude);

        // Serve a recent, good observation for (roughly) the same place without hitting upstream services
        var cacheKey = string.Create(CultureInfo.InvariantCulture,
            $"{region}|{Math.Round(latitude, 2)}|{Math.Round(longitude, 2)}|{timeZoneId}");

        // Check the cache for a recent observation
        var now = _timeProvider.GetUtcNow();
        if (_cache.TryGetValue(cacheKey, out var cached) && cached.Expires > now)
        {
            _logger.LogDebug("Using cached observation for {Key}", cacheKey);
            return cached.Observation;
        }

        // Fetch the observation from the appropriate regional provider (or fallback)
        var observation = await GetObservationAsync(latitude, longitude, region, timeZoneId, token);

        // Cache the observation if it is acceptable (recent, complete, nearby)
        if (ObservationQuality.IsAcceptable(observation, _timeProvider.GetUtcNow()))
        {
            StoreInCache(cacheKey, observation!);
        }

        // Return the observation
        return observation;
    }

    /// <summary>
    /// Gets the observation for the given coordinates using an already-determined region.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="region">The region.</param>
    /// <param name="timeZoneId">The time zone identifier.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// Weather observation or null if not available.
    /// </returns>
    private async Task<WeatherObservation?> GetObservationAsync(double latitude, double longitude, WeatherRegion region, 
        string? timeZoneId, CancellationToken token)
    {
        _logger.LogInformation("Fetching observation for ({Lat}, {Lon}) using region: {Region}",
            latitude, longitude, region);

        try
        {
            var provider = _regionalProviders.GetValueOrDefault(region, _fallbackProvider);
            var observation = await provider.GetAsync(latitude, longitude, token);

            // Regional services swallow their own errors; make sure caller cancellation is not hidden
            token.ThrowIfCancellationRequested();

            // Normalise the timestamp to the location's local offset
            if (observation != null) ApplyStationLocalTime(observation, timeZoneId);

            // If the regional service failed or returned stale/incomplete/distant data, try the global METAR fallback.
            // Regions with a built-in fallback have already done this.
            if (NeedsGlobalFallback(region, observation))
            {
                _logger.LogInformation("Regional service for {Region} returned {Result}, trying global METAR fallback",
                    region, observation == null ? "no data" : "stale or incomplete data");

                // Attempt to get a fallback observation from the global METAR provider
                var fallback = await _fallbackProvider.GetAsync(latitude, longitude, token);
                token.ThrowIfCancellationRequested();

                if (fallback != null)
                {
                    // Preserve the original intended region in the observation
                    fallback.Region = region;
                    ApplyStationLocalTime(fallback, timeZoneId);
                }

                // Prefer the fallback when the regional observation is missing, or when it is better
                observation = ObservationQuality.SelectPreferred(observation, fallback, _timeProvider.GetUtcNow());
            }

            // Log the result of the observation retrieval
            if (observation != null)
            {
                _logger.LogInformation("Successfully retrieved observation from {Region} for station {StationId}",
                    observation.Region, observation.StationId);
            }
            else
            {
                _logger.LogWarning("No observation data available for ({Lat}, {Lon})", latitude, longitude);
            }

            // Return the observation
            return observation;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Builds the regional provider map from the concrete services.
    /// </summary>
    /// <param name="nwsService">The NWS service.</param>
    /// <param name="ecccService">The eccc service.</param>
    /// <param name="metOfficeService">The met office service.</param>
    /// <param name="dwdService">The DWD service.</param>
    /// <param name="meteoFranceService">The meteo france service.</param>
    /// <param name="jmaService">The jma service.</param>
    /// <param name="bomService">The bom service.</param>
    /// <returns>A dictionary mapping weather regions to their respective observation providers.</returns>
    private static Dictionary<WeatherRegion, IObservationProvider> BuildProviders(
        NwsObservationService nwsService, EcccObservationService ecccService,
        MetOfficeObservationService metOfficeService, DwdObservationService dwdService,
        MeteoFranceObservationService meteoFranceService, JmaObservationService jmaService,
        BomObservationService bomService) =>
        new()
        {
            [WeatherRegion.UnitedStates] = nwsService ?? throw new ArgumentNullException(nameof(nwsService)),
            [WeatherRegion.Canada] = ecccService ?? throw new ArgumentNullException(nameof(ecccService)),
            [WeatherRegion.UnitedKingdom] = metOfficeService ?? throw new ArgumentNullException(nameof(metOfficeService)),
            [WeatherRegion.Germany] = dwdService ?? throw new ArgumentNullException(nameof(dwdService)),
            [WeatherRegion.France] = meteoFranceService ?? throw new ArgumentNullException(nameof(meteoFranceService)),
            [WeatherRegion.Japan] = jmaService ?? throw new ArgumentNullException(nameof(jmaService)),
            [WeatherRegion.Australia] = bomService ?? throw new ArgumentNullException(nameof(bomService))
        };

    /// <summary>
    /// Adds an observation to the cache, pruning expired entries when it grows too large.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="observation">The observation.</param>
    private void StoreInCache(string key, WeatherObservation observation)
    {
        var now = _timeProvider.GetUtcNow();

        // Prune expired entries if the cache exceeds the maximum size
        if (_cache.Count >= MaxCacheEntries)
        {
            foreach (var (k, v) in _cache)
            {
                if (v.Expires <= now) _cache.TryRemove(k, out _);
            }
        }

        // Store the new observation in the cache with an expiration time
        _cache[key] = new CacheEntry(observation, now + CacheDuration);
    }

    /// <summary>
    /// Determines whether the global METAR fallback should be attempted.
    /// </summary>
    /// <param name="region">The region.</param>
    /// <param name="observation">The observation.</param>
    /// <returns></returns>
    private bool NeedsGlobalFallback(WeatherRegion region, WeatherObservation? observation) =>
        region != WeatherRegion.GlobalFallback &&
        !_regionsWithBuiltInFallback.Contains(region) &&
        !IsAcceptable(observation);

    /// <summary>
    /// Determines whether an observation is recent, complete and from a nearby station.
    /// </summary>
    private bool IsAcceptable(WeatherObservation? observation) =>
        ObservationQuality.IsAcceptable(observation, _timeProvider.GetUtcNow());

    /// <summary>
    /// Converts the observation's UTC timestamp to the location's local offset.
    /// When a time zone id is supplied (and valid) its real offset (including DST) is used;
    /// otherwise the offset is approximated from the station's longitude using the
    /// solar-time rule (offset hours = round(longitude / 15)).
    /// </summary>
    private static void ApplyStationLocalTime(WeatherObservation observation, string? timeZoneId = null)
    {
        if (observation.Timestamp is not { } ts) return;

        TimeSpan? offset = null;
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try { offset = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId).GetUtcOffset(ts); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }

        // If no valid time zone was provided, approximate the offset from the station's longitude
        if (offset is null)
        {
            // longitude / 15 maps each 15 degree band to one hour; rounding handles half-zones.
            var offsetHours = (int)Math.Round(observation.Longitude / 15.0);
            offset = TimeSpan.FromHours(Math.Clamp(offsetHours, -12, 14));
        }

        // Convert only when the stored value is not already expressed with that offset
        if (ts.Offset != offset.Value)
        {
            observation.Timestamp = ts.ToOffset(offset.Value);
        }
    }
}
