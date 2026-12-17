using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Metar;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Service to fetch weather observations from METAR (Aviation Weather) - Global fallback
/// Uses NOAA Aviation Weather Center API v2 (free, no key required)
/// The API returns a flat JSON array of observation objects.
/// </summary>
public class MetarObservationService : ApiServiceBase, IObservationProvider
{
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

    /// <inheritdoc />
    protected override string ServiceName => "METAR";

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.MetarObservation.TestMetarObservationUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="MetarObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public MetarObservationService(HttpClient httpClient, ILogger logger)
        : base(httpClient, logger)
    {
    }

    /// <summary>
    /// Gets the nearest METAR observation for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="token"></param>
    /// <returns>
    /// Weather observation or null if not found
    /// </returns>
    public async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        foreach (var radiusDegrees in SearchRadiiDegrees)
        {
            try
            {
                var minLat = latitude - radiusDegrees;
                var maxLat = latitude + radiusDegrees;
                var minLon = longitude - radiusDegrees;
                var maxLon = longitude + radiusDegrees;

                // Build the API URL with bounding box parameters
                var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.MetarObservation.ServiceUrl, minLat, minLon, maxLat, maxLon);
                Logger.LogDebug("Fetching METAR observations (radius {Radius}°): {Url}", radiusDegrees, url);

                // Send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // 204 No Content means no stations in this bounding box — widen and retry
                if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                {
                    Logger.LogDebug("METAR returned 204 No Content at radius {Radius}°, widening search", radiusDegrees);
                    continue;
                }

                // Any other non-success status is a hard failure
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("METAR API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // API returns a flat JSON array of observation objects
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var observations = await JsonSerializer.DeserializeAsync(stream, MetarJsonContext.Default.ListMetarProperties, token);

                // Find the nearest observation from the list
                var result = FindNearestObservation(observations, latitude, longitude);
                if (result != null) return result;

                // Empty array in the response — try a wider box
                Logger.LogDebug("METAR returned empty array at radius {Radius}°, widening search", radiusDegrees);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error fetching METAR observation for ({Lat}, {Lon})", latitude, longitude);
                return null;
            }
        }

        Logger.LogWarning("No METAR observation found for ({Lat}, {Lon}) after widening search", latitude, longitude);
        return null;
    }

    /// <summary>
    /// Finds the nearest observation from the flat list returned by the API.
    /// </summary>
    /// <param name="observations">The observations.</param>
    /// <param name="targetLat">The target lat.</param>
    /// <param name="targetLon">The target lon.</param>
    /// <returns>The nearest weather observation, or null if none found.</returns>
    private static WeatherObservation? FindNearestObservation(List<MetarProperties>? observations, double targetLat, double targetLon)
    {
        if (observations is null or { Count: 0 }) return null;

        // Initialize variables to track the nearest observation
        WeatherObservation? nearest = null;
        var minDistance = double.MaxValue;

        // Iterate through the observations to find the nearest one
        foreach (var obs in observations)
        {
            if (obs.Lat is null || obs.Lon is null) continue;

            // Calculate distance from target coordinates to the observation
            var distance = ObservationHelper.CalculateDistance(targetLat, targetLon, obs.Lat.Value, obs.Lon.Value);

            // Keep track of the nearest observation
            if (!(distance < minDistance)) continue;
            minDistance = distance;
            nearest = MapToWeatherObservation(obs, distance);
        }

        return nearest;
    }

    /// <summary>
    /// Maps a flat METAR observation object to a <see cref="WeatherObservation" />.
    /// </summary>
    /// <param name="obs">The obs.</param>
    /// <param name="distanceKm">The distance km.</param>
    /// <returns>The mapped weather observation.</returns>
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

        // METAR always reports significant present weather, so an empty group means none is occurring
        // and the sky state from the cloud cover describes the current weather.
        var presentWeather = !string.IsNullOrWhiteSpace(obs.WxString) ? obs.WxString : obs.Wx;
        var cloudCover = obs.Cover ?? obs.Cloud;
        var cloudCoverPercent = ObservationWeatherCodes.CloudCoverPercentFromAmount(cloudCover);
        var weatherCode = ObservationWeatherCodes.FromMetarWeather(presentWeather) ??
                          ObservationWeatherCodes.FromCloudCoverPercent(cloudCoverPercent);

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
            Conditions = presentWeather,
            CloudCover = cloudCover,
            CloudCoverPercent = cloudCoverPercent,
            WeatherCode = weatherCode,
            DistanceKm = distanceKm
        };
    }
}

[JsonSerializable(typeof(List<MetarProperties>))]
[JsonSerializable(typeof(MetarProperties))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class MetarJsonContext : JsonSerializerContext { }
