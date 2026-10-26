using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Nws;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from NWS (National Weather Service) - United States
/// </summary>
public class NwsObservationService : IObservationProvider
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private const string BaseUrl = "https://api.weather.gov";
    private const string PointsUrl = BaseUrl + "/points/{0},{1}";
    private const string StationObservationUrl = BaseUrl + "/stations/{0}/observations/latest";
    private const int MaxStationsToTry = 5;
    private const int ParallelStationLookups = 3;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="NwsObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    /// <exception cref="ArgumentNullException">
    /// httpClient
    /// or
    /// logger
    /// </exception>
    public NwsObservationService(HttpClient httpClient, ILogger logger, TimeProvider? timeProvider = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Weather observation or null if not found</returns>
    public async Task<WeatherObservation?> GetObservationAsync(double latitude, double longitude, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Step 1: Get observation stations URL from points endpoint
            var stationsUrl = await GetObservationStationsUrlAsync(latitude, longitude, cancellationToken);
            if (string.IsNullOrEmpty(stationsUrl))
            {
                _logger.LogWarning("No observation stations URL found for ({Lat}, {Lon})", latitude, longitude);
                return null;
            }

            // Step 2: Get nearby stations (ordered by distance)
            var stations = await GetNearbyStationsAsync(stationsUrl, cancellationToken);
            if (stations.Count == 0)
            {
                _logger.LogWarning("No observation station found for ({Lat}, {Lon})", latitude, longitude);
                return null;
            }

            // Step 3: Query the nearest stations in parallel to cut latency, then evaluate in distance order
            var parallelCount = Math.Min(ParallelStationLookups, stations.Count);
            var results = await Task.WhenAll(stations.Take(parallelCount)
                .Select(s => GetStationObservationAsync(s, cancellationToken)));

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
                var observation = await GetStationObservationAsync(station, cancellationToken);
                if (observation == null) continue;

                firstAvailable ??= observation;
                if (IsAcceptable(observation)) return observation;

                _logger.LogDebug("NWS station {StationId} has stale or incomplete data, trying next station",
                    observation.StationId);
            }

            // None were ideal; return the nearest available so callers can decide
            return firstAvailable;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching NWS observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Gets the observation stations URL for the given coordinates from the NWS points API.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The observation stations URL or null if not found.</returns>
    private async Task<string?> GetObservationStationsUrlAsync(
        double latitude, double longitude, CancellationToken cancellationToken)
    {
        try
        {
            // Construct the points API URL
            var url = string.Format(PointsUrl, latitude, longitude);
            _logger.LogDebug("Fetching NWS points data: {Url}", url);

            // Send the request to the NWS points API
            using var request = ServiceHelper.CreateRequest(url);

            // Send the request and read the response headers only
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("NWS points API returned {StatusCode}", response.StatusCode);
                return null;
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var pointsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsPointsResponse, cancellationToken);

            // Return the observation stations URL from the points response
            return pointsResponse?.Properties?.ObservationStations;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching NWS points data");
            return null;
        }
    }

    /// <summary>
    /// Determines whether the observation is recent and contains core data.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <returns><c>true</c> if usable; otherwise, <c>false</c>.</returns>
    private bool IsAcceptable(WeatherObservation observation) =>
        ObservationQuality.IsAcceptable(observation, _timeProvider.GetUtcNow());

    /// <summary>
    /// Gets the nearest stations from the observation stations URL (ordered by distance).
    /// </summary>
    /// <param name="stationsUrl">The stations URL.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Up to <see cref="MaxStationsToTry"/> stations; empty when none found.</returns>
    private async Task<List<NwsStationFeature>> GetNearbyStationsAsync(string stationsUrl, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("Fetching NWS stations: {Url}", stationsUrl);

            // Send the request to the NWS stations API
            using var request = ServiceHelper.CreateRequest(stationsUrl);

            // Send the request and read the response headers only
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("NWS stations API returned {StatusCode}", response.StatusCode);
                return [];
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var stationsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsStationsResponse, cancellationToken);

            // Stations are ordered by distance
            return stationsResponse?.Features?.Take(MaxStationsToTry).ToList() ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching NWS stations");
            return [];
        }
    }

    /// <summary>
    /// Gets the station observation asynchronous.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    private async Task<WeatherObservation?> GetStationObservationAsync(NwsStationFeature? station, CancellationToken cancellationToken)
    {
        if (station?.Properties is null) return null;

        // Extract station properties for easier access
        var stationProps = station.Properties;
        var stationId = stationProps.StationIdentifier;

        try
        {
            var url = string.Format(StationObservationUrl, stationProps.StationIdentifier);
            _logger.LogDebug("Fetching NWS observation: {Url}", url);

            // Send the request to the NWS station observation API
            using var request = ServiceHelper.CreateRequest(url);

            // Send the request and read the response headers only
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            // Check if the response was successful
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("NWS observation API returned {StatusCode} for station {StationId}",
                    response.StatusCode, stationId);
                return null;
            }

            // Read the response content as a stream and deserialize it
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var obsResponse = await JsonSerializer.DeserializeAsync(stream, NwsJsonContext.Default.NwsObservationResponse, cancellationToken);

            // Map the NWS observation response to our WeatherObservation model
            return MapToWeatherObservation(obsResponse, station);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching NWS observation for station {StationId}", stationId);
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
            RelativeHumidity = props.RelativeHumidity?.Value,
            WindSpeedKmh = ConvertToKmh(props.WindSpeed),
            WindDirectionDegrees = props.WindDirection?.Value,
            WindGustKmh = ConvertToKmh(props.WindGust),
            PressureHpa = ConvertToHpa(props.SeaLevelPressure ?? props.BarometricPressure),
            VisibilityKm = ConvertToKm(props.Visibility),
            Conditions = props.TextDescription,
            PrecipitationLastHourMm = ConvertToMm(props.PrecipitationLastHour),
            PrecipitationLast3HoursMm = ConvertToMm(props.PrecipitationLast3Hours),
            PrecipitationLast6HoursMm = ConvertToMm(props.PrecipitationLast6Hours),
            CloudCover = GetCloudCoverDescription(props.CloudLayers)
        };
    }

    /// <summary>
    /// NWS returns temperature in Celsius (wmoUnit:degC)
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToCelsius(NwsQuantitativeValue? value) => value?.Value;

    /// <summary>
    /// NWS returns wind speed in km/h (wmoUnit:km_h-1)
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToKmh(NwsQuantitativeValue? value) => value?.Value;

    /// <summary>
    /// NWS returns pressure in Pa (wmoUnit:Pa), convert to hPa
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToHpa(NwsQuantitativeValue? value) => value?.Value / 100.0;

    /// <summary>
    /// NWS returns visibility in meters (wmoUnit:m), convert to km
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToKm(NwsQuantitativeValue? value) => value?.Value / 1000.0;

    /// <summary>
    /// NWS returns precipitation in meters (wmoUnit:m), convert to mm
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns></returns>
    private static double? ConvertToMm(NwsQuantitativeValue? value) => value?.Value * 1000.0;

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
[JsonSerializable(typeof(List<NwsStationFeature>))]
[JsonSerializable(typeof(List<NwsCloudLayer>))]
[JsonSerializable(typeof(List<double>))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class NwsJsonContext : JsonSerializerContext { }
