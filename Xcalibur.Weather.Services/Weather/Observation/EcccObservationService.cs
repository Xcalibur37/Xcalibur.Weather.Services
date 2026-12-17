using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Eccc;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Service to fetch weather observations from ECCC (Environment and Climate Change Canada).
/// Uses the MSC GeoMet OGC API <c>swob-realtime</c> collection (Surface Weather Observations).
/// </summary>
/// <remarks>
/// The collection holds every SWOB record (minutely MSC AUTO stations and hourly NAV CANADA
/// reports), so requests are limited to a recent time window and sorted newest first; the newest
/// quality-controlled record of each station is then considered.
/// </remarks>
public class EcccObservationService : ApiServiceBase, IObservationProvider
{
    private const string SourceLabel = "ECCC";

    /// <summary>
    /// Search radius around the requested point.
    /// </summary>
    private const double SearchRadiusKm = 50;

    /// <summary>
    /// SWOB quality-control value meaning the element passed all checks.
    /// </summary>
    private const double QaPassed = 100;

    /// <summary>
    /// How far back to request records; hourly NAV CANADA reports can be up to an hour old.
    /// </summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromMinutes(90);

    private readonly TimeProvider _timeProvider;

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.EcccObservation.TestEcccObservationUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="EcccObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    public EcccObservationService(HttpClient httpClient, ILogger logger, TimeProvider? timeProvider = null) : base(httpClient, logger)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets the best weather observation for the given coordinates: the best-scoring nearby station,
    /// with fields it did not report filled from other nearby stations.
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// Weather observation or null if not found
    /// </returns>
    public async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        try
        {
            var (minLat, minLon, maxLat, maxLon) = GeoHelper.GetBoundingBox(latitude, longitude, SearchRadiusKm);
            var since = (_timeProvider.GetUtcNow() - LookBack).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.EcccObservation.ServiceUrl,
                minLon, minLat, maxLon, maxLat, since);
            Logger.LogDebug("Fetching ECCC SWOB observations: {Url}", url);

            // Send the request
            using var request = ServiceHelper.CreateRequest(url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            // Check for success
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("ECCC SWOB API returned {StatusCode}", response.StatusCode);
                return null;
            }

            // Deserialize the response
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var swobResponse = await JsonSerializer.DeserializeAsync(stream, EcccJsonContext.Default.EcccObservationResponse, token);

            // Choose the best station and fill its gaps from nearby stations
            var candidates = GetLatestStationObservations(swobResponse, latitude, longitude);
            return ObservationSelector.SelectAndFill(candidates, _timeProvider.GetUtcNow());
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching ECCC observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Gets the newest usable observation of each station in the ECCC response, with its distance set.
    /// </summary>
    /// <param name="response">The response (records sorted newest first).</param>
    /// <param name="targetLat">The target lat.</param>
    /// <param name="targetLon">The target lon.</param>
    /// <returns>One observation per station (empty if none is usable).</returns>
    private static List<WeatherObservation> GetLatestStationObservations(EcccObservationResponse? response, double targetLat, double targetLon)
    {
        var observations = new List<WeatherObservation>();
        if (response?.Features is not { Count: > 0 } features) return observations;

        var seenStations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var feature in features)
        {
            var obs = MapToWeatherObservation(feature);
            if (obs?.TemperatureCelsius is null) continue;

            // Records are newest first, so the first usable record per station is its latest
            var stationKey = obs.StationId ?? string.Create(CultureInfo.InvariantCulture, $"{obs.Latitude:F4},{obs.Longitude:F4}");
            if (!seenStations.Add(stationKey)) continue;

            obs.DistanceKm = ObservationHelper.CalculateDistance(targetLat, targetLon, obs.Latitude, obs.Longitude);
            observations.Add(obs);
        }

        return observations;
    }

    /// <summary>
    /// Maps the ECCC observation feature to a WeatherObservation model.
    /// </summary>
    /// <param name="feature">The feature.</param>
    /// <returns>The mapped observation, or <c>null</c> if the record has no location.</returns>
    private static WeatherObservation? MapToWeatherObservation(EcccObservationFeature feature)
    {
        var props = feature.Properties;
        if (props == null) return null;

        // Coordinates: GeoJSON order is [longitude, latitude, elevation]
        var coords = feature.Geometry?.Coordinates;
        if (coords is not { Count: >= 2 }) return null;

        var temperature = PassedQa(props.AirTemp, props.AirTempQa);
        var dewPoint = PassedQa(props.DewPoint, props.DewPointQa);
        var humidity = PassedQa(props.RelHum, props.RelHumQa);
        if (humidity is null && temperature.HasValue && dewPoint.HasValue)
        {
            humidity = ObservationHelper.CalculateRelativeHumidity(temperature.Value, dewPoint.Value);
        }

        var (windSpeed, windDirection) = SelectWind(props);

        // Total cloud amount is only reported every few hours; hourly reports between them have layer amounts
        var cloudCoverPercent = props.TotalCloudAmount ?? ObservationWeatherCodes.CloudCoverPercentFromEcccAmountCodes(
            (int?)props.CloudAmountCode1, (int?)props.CloudAmountCode2, (int?)props.CloudAmountCode3,
            (int?)props.CloudAmountCode4, (int?)props.CloudAmountCode5);

        return new WeatherObservation
        {
            StationId = props.IcaoId ?? props.TcId ?? props.MscId,
            StationName = props.StationName,
            Latitude = coords[1],
            Longitude = coords[0],
            ElevationMeters = coords.Count >= 3 ? coords[2] : null,
            Region = WeatherRegion.Canada,
            Source = SourceLabel,
            Timestamp = props.ObsDateTime,
            TemperatureCelsius = temperature,
            DewPointCelsius = dewPoint,
            RelativeHumidity = humidity,
            WindSpeedKmh = windSpeed,
            WindDirectionDegrees = windDirection,
            WindGustKmh = props.WindGust10Min ?? props.MaxWindSpeed10Min,

            // Only sea-level pressure is comparable between stations; station pressure is not substituted
            PressureHpa = PassedQa(props.Mslp, props.MslpQa),
            VisibilityKm = PassedQa(props.Visibility, props.VisibilityQa),
            CloudCover = ObservationHelper.GetCloudCoverDescriptionFromPercent(cloudCoverPercent),
            CloudCoverPercent = cloudCoverPercent,
            WeatherCode = ObservationWeatherCodes.FromEcccPresentWeather(cloudCoverPercent,
                (int?)props.PresentWeather1, (int?)props.PresentWeather2),
            PrecipitationLastHourMm = props.PrecipitationPastHour ?? props.RainfallPastHour,
            PrecipitationLast3HoursMm = props.PrecipitationPast3Hours,
            PrecipitationLast6HoursMm = props.PrecipitationPast6Hours
        };
    }

    /// <summary>
    /// Selects wind speed and direction from the same averaging window (10-min, 2-min, then 1-min),
    /// so the two values are never mixed across windows. Minutely stations often omit the longer-window
    /// direction in their newest record; when no window is complete the first available speed is kept.
    /// </summary>
    /// <param name="props">The SWOB properties.</param>
    /// <returns>The wind speed (km/h) and direction (degrees).</returns>
    private static (double? Speed, double? Direction) SelectWind(EcccObservationProperties props)
    {
        var speed1Min = PassedQa(props.WindSpeed1Min, props.WindSpeed1MinQa);
        var direction1Min = PassedQa(props.WindDirection1Min, props.WindDirection1MinQa);

        if (props.WindSpeed10Min.HasValue && props.WindDirection10Min.HasValue)
            return (props.WindSpeed10Min, props.WindDirection10Min);
        if (props.WindSpeed2Min.HasValue && props.WindDirection2Min.HasValue)
            return (props.WindSpeed2Min, props.WindDirection2Min);
        if (speed1Min.HasValue && direction1Min.HasValue)
            return (speed1Min, direction1Min);

        return (props.WindSpeed10Min ?? props.WindSpeed2Min ?? speed1Min, null);
    }

    /// <summary>
    /// Returns the value only when its QA flag is absent or reports that it passed quality control.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="qa">The QA flag.</param>
    /// <returns>The value, or <c>null</c> when it failed quality control.</returns>
    private static double? PassedQa(double? value, double? qa) => qa is null or >= QaPassed ? value : null;
}

/// <summary>
/// Source-generated JSON context for the ECCC SWOB response.
/// </summary>
[JsonSerializable(typeof(EcccObservationResponse))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class EcccJsonContext : JsonSerializerContext { }
