using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Metar;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from METAR (Aviation Weather) - Global fallback
/// Uses NOAA Aviation Weather Center API v2 (free, no key required)
/// The API returns a flat JSON array of observation objects.
/// </summary>
public class MetarObservationService : IObservationProvider
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;

    // NOAA AWC METAR API v2 endpoint - uses bounding box for spatial queries
    // API Documentation: https://aviationweather.gov/data/api/
    private const string MetarUrl = "https://aviationweather.gov/api/data/metar?bbox={0},{1},{2},{3}&format=json";
    private const string SourceLabel = "METAR";

    /// <summary>
    /// Statute miles to kilometres conversion factor (1 sm = 1.60934 km).
    /// </summary>
    private const double StatuteMilesToKm = 1.60934;

    /// <summary>
    /// Progressive bounding-box search radii in degrees.
    /// Dense regions (Europe, eastern US/Canada, Japan) have stations within ~100 km;
    /// sparse regions (Australian interior, central Africa) may need up to ~550 km.
    /// </summary>
    private static readonly double[] SearchRadiiDegrees = [0.9, 2.0, 5.0];

    /// <summary>
    /// Initializes a new instance of the <see cref="MetarObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public MetarObservationService(HttpClient httpClient, ILogger logger)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets the nearest METAR observation for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Weather observation or null if not found</returns>
    public async Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        foreach (var radiusDegrees in SearchRadiiDegrees)
        {
            try
            {
                var minLat = latitude - radiusDegrees;
                var maxLat = latitude + radiusDegrees;
                var minLon = longitude - radiusDegrees;
                var maxLon = longitude + radiusDegrees;

                var url = string.Format(MetarUrl, minLat, minLon, maxLat, maxLon);
                _logger.LogDebug("Fetching METAR observations (radius {Radius}°): {Url}", radiusDegrees, url);

                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // 204 No Content means no stations in this bounding box — widen and retry
                if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                {
                    _logger.LogDebug("METAR returned 204 No Content at radius {Radius}°, widening search", radiusDegrees);
                    continue;
                }

                // Any other non-success status is a hard failure
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("METAR API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // API returns a flat JSON array of observation objects
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var observations = await JsonSerializer.DeserializeAsync(stream, MetarJsonContext.Default.ListMetarProperties, cancellationToken);

                // Find the nearest observation from the list
                var result = FindNearestObservation(observations, latitude, longitude);
                if (result != null) return result;

                // Empty array in the response — try a wider box
                _logger.LogDebug("METAR returned empty array at radius {Radius}°, widening search", radiusDegrees);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching METAR observation for ({Lat}, {Lon})", latitude, longitude);
                return null;
            }
        }

        _logger.LogWarning("No METAR observation found for ({Lat}, {Lon}) after widening search", latitude, longitude);
        return null;
    }

    /// <summary>
    /// Finds the nearest observation from the flat list returned by the API.
    /// </summary>
    private WeatherObservation? FindNearestObservation(
        List<MetarProperties>? observations, double targetLat, double targetLon)
    {
        if (observations is null or { Count: 0 }) return null;

        WeatherObservation? nearest = null;
        var minDistance = double.MaxValue;

        foreach (var obs in observations)
        {
            if (obs.Lat is null || obs.Lon is null) continue;

            var distance = ObservationHelper.CalculateDistance(targetLat, targetLon, obs.Lat.Value, obs.Lon.Value);

            if (!(distance < minDistance)) continue;

            minDistance = distance;
            nearest = MapToWeatherObservation(obs, distance);
        }

        return nearest;
    }

    /// <summary>
    /// Maps a flat METAR observation object to a <see cref="WeatherObservation"/>.
    /// </summary>
    private static WeatherObservation? MapToWeatherObservation(MetarProperties obs, double distanceKm)
    {
        // Parse visibility — METAR reports in statute miles; convert to km
        double? visibilityKm = obs.Visib * StatuteMilesToKm;

        // Calculate relative humidity from temp + dew point when both are present
        double? relativeHumidity = null;
        if (obs is { Temp: not null, Dewp: not null })
        {
            relativeHumidity = ObservationHelper.CalculateRelativeHumidity(obs.Temp.Value, obs.Dewp.Value);
        }

        // Convert observation time from Unix timestamp
        DateTimeOffset? timestamp = null;
        if (obs.ObsTime.HasValue)
        {
            timestamp = DateTimeOffset.FromUnixTimeSeconds(obs.ObsTime.Value);
        }

        // Return null if essential fields are missing
        return new WeatherObservation
        {
            StationId = obs.IcaoId,
            StationName = obs.Name,
            Latitude = obs.Lat ?? 0,
            Longitude = obs.Lon ?? 0,
            ElevationMeters = obs.Elev,
            Region = WeatherRegion.GlobalFallback,
            Source = SourceLabel,
            Timestamp = timestamp,
            TemperatureCelsius = obs.Temp,
            DewPointCelsius = obs.Dewp,
            RelativeHumidity = relativeHumidity,
            WindSpeedKmh = ObservationHelper.KnotsToKmh(obs.Wspd),
            WindDirectionDegrees = obs.Wdir,
            WindGustKmh = ObservationHelper.KnotsToKmh(obs.Wgst),
            PressureHpa = obs.Slp ?? obs.Altim,
            VisibilityKm = visibilityKm,
            Conditions = obs.Wx,
            CloudCover = obs.Cover ?? obs.Cloud,
            DistanceKm = distanceKm
        };
    }
}

[JsonSerializable(typeof(List<MetarProperties>))]
[JsonSerializable(typeof(MetarProperties))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class MetarJsonContext : JsonSerializerContext { }
