using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Nws;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Service to fetch weather observations from NWS (National Weather Service) - United States
/// </summary>
/// <remarks>
/// Values whose MADIS quality-control flag marks them as rejected (X), questioned (Q) or subjectively bad (B) are
/// discarded (https://madis.ncep.noaa.gov/madis_sfc_qc_notes.shtml). The nearby-station list for a location is
/// cached because it requires two extra requests and rarely changes.
/// </remarks>
public class NwsObservationService : ApiServiceBase, IObservationProvider
{
    private const int MaxStationsToTry = 5;
    private const int ParallelStationLookups = 3;
    private const int MaxStationCacheEntries = 50;
    private const int StationCacheKeyDecimals = 4;
    private static readonly TimeSpan StationCacheDuration = TimeSpan.FromHours(24);

    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, StationCacheEntry> _stationCache = new();
    private sealed record StationCacheEntry(List<NwsStationFeature> Stations, DateTimeOffset Expires);

    /// <inheritdoc />
    protected override string ServiceName => "NWS observations";

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.NwsObservation.TestNwsObservationUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="NwsObservationService" /> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    /// <exception cref="ArgumentNullException">httpClient
    /// or
    /// logger</exception>
    public NwsObservationService(HttpClient httpClient, ILogger logger, TimeProvider? timeProvider = null)
        : base(httpClient, logger)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }
    
    /// <summary>
    /// Gets the nearest weather observation for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="token"></param>
    /// <returns>
    /// Weather observation or null if not found
    /// </returns>
    public async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        try
        {
            // Steps 1-2: Get nearby stations (ordered by distance) via the points endpoint, or from the cache
            var stations = await GetStationsForLocationAsync(latitude, longitude, token);
            if (stations is null) return null;

            if (stations.Count == 0)
            {
                Logger.LogWarning("No observation station found for ({Lat}, {Lon})", latitude, longitude);
                return null;
            }

            // Step 3: Query the nearest stations in parallel to cut latency, then evaluate in distance order
            var parallelCount = Math.Min(ParallelStationLookups, stations.Count);
            var results = await Task.WhenAll(stations.Take(parallelCount)
                .Select(s => GetStationObservationAsync(s, token)));

            WeatherObservation? firstAvailable = null;
            foreach (var observation in results)
            {
                if (observation == null) continue;
                firstAvailable ??= observation;
                if (IsAcceptable(observation)) return observation;
            }

            // Step 4: Walk the remaining stations sequentially until one is acceptable
            foreach (var station in stations.Skip(parallelCount))
            {
                var observation = await GetStationObservationAsync(station, token);
                if (observation == null) continue;

                firstAvailable ??= observation;
                if (IsAcceptable(observation)) return observation;

                Logger.LogDebug("NWS station {StationId} has stale or incomplete data, trying next station",
                    observation.StationId);
            }

            // None were ideal; return the nearest available so callers can decide
            return firstAvailable;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching NWS observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Gets the nearby stations for a location, reusing a cached list for <see cref="StationCacheDuration"/>.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The stations (ordered by distance), an empty list when the location has none, or <c>null</c> when the
    /// points endpoint returned no stations URL.
    /// </returns>
    private async Task<List<NwsStationFeature>?> GetStationsForLocationAsync(double latitude, double longitude, CancellationToken token)
    {
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{Math.Round(latitude, StationCacheKeyDecimals)}|{Math.Round(longitude, StationCacheKeyDecimals)}");
        var now = _timeProvider.GetUtcNow();
        if (_stationCache.TryGetValue(key, out var cached) && cached.Expires > now) return cached.Stations;

        var stationsUrl = await GetObservationStationsUrlAsync(latitude, longitude, token);
        if (string.IsNullOrEmpty(stationsUrl))
        {
            Logger.LogWarning("No observation stations URL found for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }

        var stations = await GetNearbyStationsAsync(stationsUrl, token);
        if (stations.Count > 0) StoreStations(key, stations, now);
        return stations;
    }

    /// <summary>
    /// Stores a station list in the cache, keeping the cache bounded.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="stations">The stations.</param>
    /// <param name="now">The current time.</param>
    private void StoreStations(string key, List<NwsStationFeature> stations, DateTimeOffset now)
    {
        if (_stationCache.Count >= MaxStationCacheEntries)
        {
            foreach (var (k, v) in _stationCache)
            {
                if (v.Expires <= now) _stationCache.TryRemove(k, out _);
            }

            if (_stationCache.Count >= MaxStationCacheEntries) _stationCache.Clear();
        }

        _stationCache[key] = new StationCacheEntry(stations, now + StationCacheDuration);
    }

    /// <summary>
    /// Gets the observation stations URL for the given coordinates from the NWS points API.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The observation stations URL or null if not found.
    /// </returns>
    private async Task<string?> GetObservationStationsUrlAsync(double latitude, double longitude, CancellationToken token)
    {
        try
        {
            // Construct the points API URL
            var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.NwsObservation.PointsUrl, latitude, longitude);
            Logger.LogDebug("Fetching NWS points data: {Url}", url);

            // Send the request to the NWS points API
            using var request = ServiceHelper.CreateRequest(url);

            // Send the request and read the response headers only
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("NWS points API returned {StatusCode}", response.StatusCode);
                return null;
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var pointsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsPointsResponse, token);

            // Return the observation stations URL from the points response
            return pointsResponse?.Properties?.ObservationStations;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching NWS points data");
            return null;
        }
    }

    /// <summary>
    /// Gets the nearest stations from the observation stations URL (ordered by distance).
    /// </summary>
    /// <param name="stationsUrl">The stations URL.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// Up to <see cref="MaxStationsToTry" /> stations; empty when none found.
    /// </returns>
    private async Task<List<NwsStationFeature>> GetNearbyStationsAsync(string stationsUrl, CancellationToken token)
    {
        try
        {
            Logger.LogDebug("Fetching NWS stations: {Url}", stationsUrl);

            // Send the request to the NWS stations API
            using var request = ServiceHelper.CreateRequest(stationsUrl);

            // Send the request and read the response headers only
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("NWS stations API returned {StatusCode}", response.StatusCode);
                return [];
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var stationsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsStationsResponse, token);

            // Stations are ordered by distance
            return (stationsResponse?.Features?.Take(MaxStationsToTry) ?? []).ToList() ?? [];
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching NWS stations");
            return [];
        }
    }

    /// <summary>
    /// Gets the station observation asynchronous.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <param name="token">The token.</param>
    /// <returns></returns>
    private async Task<WeatherObservation?> GetStationObservationAsync(NwsStationFeature? station, CancellationToken token)
    {
        if (station?.Properties is null) return null;

        // Extract station properties for easier access
        var stationProps = station.Properties;
        var stationId = stationProps.StationIdentifier;

        try
        {
            var url = string.Format(ServiceUrls.NwsObservation.StationObservationUrl, stationProps.StationIdentifier);
            Logger.LogDebug("Fetching NWS observation: {Url}", url);

            // Send the request to the NWS station observation API
            using var request = ServiceHelper.CreateRequest(url);

            // Send the request and read the response headers only
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("NWS observation API returned {StatusCode} for station {StationId}",
                    response.StatusCode, stationId);
                return null;
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var obsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsObservationResponse, token);

            // Map the NWS observation response to our WeatherObservation model
            return MapToWeatherObservation(obsResponse, station);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching NWS observation for station {StationId}", stationId);
            return null;
        }
    }

    /// <summary>
    /// Maps the NWS observation response to a WeatherObservation model.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="station">The station feature (includes geometry and properties).</param>
    /// <returns></returns>
    private static WeatherObservation? MapToWeatherObservation(NwsObservationResponse? response, NwsStationFeature station)
    {
        if (response?.Properties == null) return null;

        var props = response.Properties;
        var stationProps = station.Properties!;

        // Coordinates: GeoJSON order is [longitude, latitude]
        var coords = station.Geometry?.Coordinates;
        var lat = coords is { Count: >= 2 } ? coords[1] : 0.0;
        var lon = coords is { Count: >= 2 } ? coords[0] : 0.0;

        var cloudCoverPercent = GetCloudCoverPercent(props.CloudLayers);

        // Map the NWS observation properties to our WeatherObservation model
        return new WeatherObservation
        {
            StationId = stationProps.StationIdentifier,
            StationName = stationProps.Name,
            Latitude = lat,
            Longitude = lon,
            ElevationMeters = stationProps.Elevation?.Value,
            Region = WeatherRegion.UnitedStates,
            Source = "NWS",
            Timestamp = props.Timestamp,

            // Distance: NWS returns meters, convert to km
            DistanceKm = stationProps.Distance?.Value / 1000.0,
            TemperatureCelsius = ConvertToCelsius(props.Temperature),
            DewPointCelsius = ConvertToCelsius(props.Dewpoint),
            RelativeHumidity = GetValidValue(props.RelativeHumidity),
            WindSpeedKmh = ConvertToKmh(props.WindSpeed),
            WindDirectionDegrees = GetValidValue(props.WindDirection),
            WindGustKmh = ConvertToKmh(props.WindGust),

            // barometricPressure is altimeter-based (reduced to sea level), so it is a valid fallback
            PressureHpa = ConvertToHpa(props.SeaLevelPressure) ?? ConvertToHpa(props.BarometricPressure),
            VisibilityKm = ConvertToKm(props.Visibility),
            Conditions = props.TextDescription,
            PrecipitationLastHourMm = ConvertToMm(props.PrecipitationLastHour),
            PrecipitationLast3HoursMm = ConvertToMm(props.PrecipitationLast3Hours),
            PrecipitationLast6HoursMm = ConvertToMm(props.PrecipitationLast6Hours),
            CloudCover = GetCloudCoverDescription(props.CloudLayers),
            CloudCoverPercent = cloudCoverPercent,
            WeatherCode = GetWeatherCode(props.PresentWeather, cloudCoverPercent)
        };
    }

    /// <summary>
    /// Decodes the reported present weather; when none is occurring, the sky state from the cloud cover is used.
    /// </summary>
    /// <param name="presentWeather">The present weather phenomena, or <c>null</c> when not reported.</param>
    /// <param name="cloudCoverPercent">The total cloud cover percentage.</param>
    /// <returns>The WMO weather code, or <c>null</c> when the station does not report present weather.</returns>
    private static int? GetWeatherCode(List<NwsPresentWeather>? presentWeather, double? cloudCoverPercent)
    {
        if (presentWeather is null) return null;

        var groups = string.Join(' ', presentWeather.Select(p => p.RawString).Where(s => !string.IsNullOrWhiteSpace(s)));
        return ObservationWeatherCodes.FromMetarWeather(groups) ?? ObservationWeatherCodes.FromCloudCoverPercent(cloudCoverPercent);
    }

    /// <summary>
    /// Gets the total cloud cover percentage from the most significant cloud layer.
    /// </summary>
    /// <param name="layers">The cloud layers.</param>
    /// <returns>The cloud cover percentage, or <c>null</c> when no layer amount is recognized.</returns>
    private static double? GetCloudCoverPercent(List<NwsCloudLayer>? layers)
    {
        if (layers is null) return null;

        double? result = null;
        foreach (var layer in layers)
        {
            if (ObservationWeatherCodes.CloudCoverPercentFromAmount(layer.Amount) is not { } percent) continue;
            if (result is null || percent > result) result = percent;
        }

        return result;
    }

    /// <summary>
    /// Determines whether the observation is recent and contains core data.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <returns><c>true</c> if usable; otherwise, <c>false</c>.</returns>
    private bool IsAcceptable(WeatherObservation observation) =>
        ObservationQuality.IsAcceptable(observation, _timeProvider.GetUtcNow());

    /// <summary>
    /// Gets the value unless its MADIS quality-control flag marks it as rejected (X), questioned (Q) or
    /// subjectively bad (B).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value, or <c>null</c> when missing or failed quality control.</returns>
    private static double? GetValidValue(NwsQuantitativeValue? value) =>
        value?.QualityControl is "X" or "Q" or "B" ? null : value?.Value;

    /// <summary>
    /// NWS returns temperature in Celsius (wmoUnit:degC)
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToCelsius(NwsQuantitativeValue? value) => GetValidValue(value);

    /// <summary>
    /// NWS returns wind speed in km/h (wmoUnit:km_h-1)
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToKmh(NwsQuantitativeValue? value) => GetValidValue(value);

    /// <summary>
    /// NWS returns pressure in Pa (wmoUnit:Pa), convert to hPa
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToHpa(NwsQuantitativeValue? value) => GetValidValue(value) / 100.0;

    /// <summary>
    /// NWS returns visibility in meters (wmoUnit:m), convert to km
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToKm(NwsQuantitativeValue? value) => GetValidValue(value) / 1000.0;

    /// <summary>
    /// NWS returns precipitation in meters (wmoUnit:m), convert to mm
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToMm(NwsQuantitativeValue? value) => GetValidValue(value) * 1000.0;

    /// <summary>
    /// Gets the cloud cover description.
    /// </summary>
    /// <param name="layers">The layers.</param>
    /// <returns></returns>
    private static string? GetCloudCoverDescription(List<NwsCloudLayer>? layers)
    {
        if (layers == null || layers.Count == 0) return null;

        // Get the highest coverage amount
        var amounts = layers
            .Where(l => !string.IsNullOrEmpty(l.Amount))
            .Select(l => l.Amount)
            .ToList();

        // If no valid amounts are found, return null
        if (amounts.Count == 0) return null;

        // Return the most significant coverage
        if (amounts.Any(a => a == "OVC")) return "Overcast";
        if (amounts.Any(a => a == "BKN")) return "Broken";
        if (amounts.Any(a => a == "SCT")) return "Scattered";
        if (amounts.Any(a => a == "FEW")) return "Few";

        // If none of the above, check for clear conditions
        return amounts.Any(a => a is "CLR" or "SKC")
            ? "Clear"
            : string.Join(", ", amounts);
    }
}

[JsonSerializable(typeof(NwsPointsResponse))]
[JsonSerializable(typeof(NwsPointsProperties))]
[JsonSerializable(typeof(NwsStationsResponse))]
[JsonSerializable(typeof(NwsStationFeature))]
[JsonSerializable(typeof(NwsStationProperties))]
[JsonSerializable(typeof(NwsStationGeometry))]
[JsonSerializable(typeof(NwsWeatherObservation))]
[JsonSerializable(typeof(NwsObservationResponse))]
[JsonSerializable(typeof(NwsObservationProperties))]
[JsonSerializable(typeof(NwsQuantitativeValue))]
[JsonSerializable(typeof(NwsCloudLayer))]
[JsonSerializable(typeof(NwsPresentWeather))]
[JsonSerializable(typeof(List<NwsStationFeature>))]
[JsonSerializable(typeof(List<NwsCloudLayer>))]
[JsonSerializable(typeof(List<double>))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class NwsJsonContext : JsonSerializerContext { }
