using System.Text.Json;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Eccc;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from ECCC (Environment and Climate Change Canada)
/// Uses GeoMet API for SWOB (Surface Weather Observations)
/// </summary>
public class EcccObservationService : IObservationProvider
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;

    // GeoMet WFS endpoint for SWOB observations
    private const string SwobUrl = "https://geo.weather.gc.ca/geomet?service=WFS&version=2.0.0&request=GetFeature&typeName=SWOB-REALTIME&outputFormat=application/json&bbox={0},{1},{2},{3}";

    /// <summary>
    /// Initializes a new instance of the <see cref="EcccObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public EcccObservationService(HttpClient httpClient, ILogger logger)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>
    /// Weather observation or null if not found
    /// </returns>
    public async Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        try
        {
            // Create a bounding box around the point (approximately 50km radius)
            var latRadius = 0.5; // ~55km at equator
            var lonRadius = 0.5;
            var minLon = longitude - lonRadius;
            var minLat = latitude - latRadius;
            var maxLon = longitude + lonRadius;
            var maxLat = latitude + latRadius;

            var url = string.Format(SwobUrl, minLon, minLat, maxLon, maxLat);
            _logger.LogDebug("Fetching ECCC SWOB observations: {Url}", url);

            // Send the request
            using var request = ServiceHelper.CreateRequest(url);

            // Send the request and get the response
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            // Check for success
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("ECCC SWOB API returned {StatusCode}", response.StatusCode);
                return null;
            }

            // Deserialize the response
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var swobResponse = await JsonSerializer.DeserializeAsync<EcccObservationResponse>(stream, cancellationToken: cancellationToken);

            // Find the nearest station
            return FindNearestObservation(swobResponse, latitude, longitude);;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching ECCC observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Finds the nearest observation from the ECCC response.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="targetLat">The target lat.</param>
    /// <param name="targetLon">The target lon.</param>
    /// <returns></returns>
    private static WeatherObservation? FindNearestObservation(
        EcccObservationResponse? response, double targetLat, double targetLon)
    {
        // If no features, return null
        if (response?.Features?.Count == 0) return null;

        // Find the nearest observation
        WeatherObservation? nearest = null;
        var minDistance = double.MaxValue;

        // Iterate through features and find the nearest one
        foreach (var feature in response?.Features!)
        {
            if (feature.Properties == null) continue;

            var obs = MapToWeatherObservation(feature);
            if (obs == null) continue;

            // Calculate distance
            var distance = ObservationHelper.CalculateDistance(targetLat, targetLon, obs.Latitude, obs.Longitude);
            obs.DistanceKm = distance;

            // If this observation is closer than the current nearest, update nearest
            if (!(distance < minDistance)) continue;

            // Update nearest observation
            minDistance = distance;
            nearest = obs;
        }

        return nearest;
    }

    /// <summary>
    /// Maps the ECCC observation feature to a WeatherObservation model.
    /// </summary>
    /// <param name="feature">The feature.</param>
    /// <returns></returns>
    private static WeatherObservation? MapToWeatherObservation(EcccObservationFeature feature)
    {
        var props = feature.Properties;
        if (props == null) return null;

        // Coordinates: GeoJSON order is [longitude, latitude]
        var coords = feature.Geometry?.Coordinates;
        var lat = coords is { Count: >= 2 } ? coords[1] : 0.0;
        var lon = coords is { Count: >= 2 } ? coords[0] : 0.0;

        return new WeatherObservation
        {
            StationId = props.StationId,
            StationName = props.StationName,
            Latitude = lat,
            Longitude = lon,
            ElevationMeters = props.Elev,
            Region = WeatherRegion.Canada,
            Source = "ECCC",
            Timestamp = props.ObsTime,
            TemperatureCelsius = props.AirTemp,
            DewPointCelsius = props.Dewpoint,
            RelativeHumidity = props.RelHum,
            WindSpeedKmh = props.WindSpd,
            WindDirectionDegrees = props.WindDir,
            WindGustKmh = props.WindGust,
            PressureHpa = props.MslPress ?? props.StnPress,
            VisibilityKm = props.Visibility,
            Conditions = props.Conditions,
            PrecipitationLastHourMm = props.PrecipAmt1Hr
        };
    }
}
