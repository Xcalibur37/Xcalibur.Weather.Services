using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Jma;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Service to fetch weather observations from JMA (Japan Meteorological Agency) AMeDAS network.
/// Uses the public bosai API — no authentication required.
/// Station table:  https://www.jma.go.jp/bosai/amedas/const/amedastable.json
/// Latest time:    https://www.jma.go.jp/bosai/amedas/data/latest_time.txt
/// Map snapshot:   https://www.jma.go.jp/bosai/amedas/data/map/{yyyyMMddHHmm}00.json
/// </summary>
/// <remarks>
/// Snapshots are published every 10 minutes. Present weather (<c>weather</c>) is only included in the on-the-hour
/// snapshot, so between hours it is taken from the latest hourly snapshot, which is cached until the next hour.
/// Every element is a <c>[value, flag]</c> pair; values whose quality flag is not normal (0) or quasi-normal (1)
/// are discarded (JMA AMeDAS front-end <c>AQC_INFO</c>; legend at
/// https://www.data.jma.go.jp/stats/data/mdrr/man/remark.html).
/// </remarks>
public class JmaObservationService : ObservationServiceBase
{
    private const string SourceLabel = "JMA";
    private const string SnapshotKeyFormat = "yyyyMMddHHmmss";
    private const double MetersPerKilometer = 1000.0;

    /// <summary>
    /// AMeDAS snapshot keys and timestamps are in JST.
    /// </summary>
    private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);

    /// <summary>
    /// How long the station table is reused before it is downloaded again.
    /// </summary>
    private static readonly TimeSpan StationTableCacheDuration = TimeSpan.FromHours(24);

    private CachedStationTable? _stationTable;
    private CachedSnapshot? _hourlySnapshot;
    // Wind direction sector → degrees (1=N, 2=NNE, ... 16=NNW; 0=calm)
    private static readonly double?[] WindSectorDegrees =
    [
        null,   // 0 = calm / variable
        0.0,    // 1  N
        22.5,   // 2  NNE
        45.0,   // 3  NE
        67.5,   // 4  ENE
        90.0,   // 5  E
        112.5,  // 6  ESE
        135.0,  // 7  SE
        157.5,  // 8  SSE
        180.0,  // 9  S
        202.5,  // 10 SSW
        225.0,  // 11 SW
        247.5,  // 12 WSW
        270.0,  // 13 W
        292.5,  // 14 WNW
        315.0,  // 15 NW
        337.5   // 16 NNW
    ];

    /// <summary>
    /// The weather region this service covers
    /// </summary>
    protected override WeatherRegion Region => WeatherRegion.Japan;

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.JmaObservation.TestJmaObservationUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="JmaObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    public JmaObservationService(HttpClient httpClient, ILogger logger, MetarObservationService metarFallback,
        TimeProvider? timeProvider = null) : base(httpClient, logger, metarFallback, timeProvider)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation from JMA AMeDAS for the given coordinates.
    /// Falls back to METAR if AMeDAS data cannot be retrieved.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token"></param>
    /// <returns>
    /// The nearest weather observation or <c>null</c> if none is found.
    /// </returns>
    public override async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        try
        {
            // Step 1: Get the time of the latest available (10-minute) snapshot
            var latest = await GetLatestTimeAsync(token);
            if (latest is null)
            {
                Logger.LogWarning("JMA: could not retrieve latest_time, falling back to METAR");
                return await GetMetarFallbackAsync(latitude, longitude, token);
            }

            var snapshotTime = latest.Value;
            var hourlyTime = new DateTimeOffset(snapshotTime.Year, snapshotTime.Month, snapshotTime.Day, snapshotTime.Hour, 0, 0, JstOffset);
            var isHourly = snapshotTime == hourlyTime;

            // Step 2: Fetch the station table, the latest snapshot and (between hours) the hourly snapshot in parallel
            var stationTableTask = GetStationTableAsync(token);
            var mapDataTask = GetMapDataAsync(FormatKey(snapshotTime), token);
            var hourlyTask = isHourly ? Task.FromResult<Dictionary<string, JmaAmedasObservation>?>(null) : GetHourlySnapshotAsync(hourlyTime, token);
            await Task.WhenAll(stationTableTask, mapDataTask, hourlyTask);

            var stationTable = await stationTableTask;
            var mapData = await mapDataTask;
            var hourlyData = await hourlyTask;

            if (isHourly && mapData is not null)
            {
                _hourlySnapshot = new CachedSnapshot(FormatKey(hourlyTime), mapData);
            }
            else if (mapData is null && hourlyData is not null)
            {
                // The 10-minute snapshot is unavailable: use the hourly one on its own
                Logger.LogInformation("JMA: 10-minute snapshot unavailable, using hourly snapshot {Time}", hourlyTime);
                mapData = hourlyData;
                hourlyData = null;
                snapshotTime = hourlyTime;
            }

            // Step 3: Validate data availability
            if (stationTable is null || mapData is null || stationTable.Count == 0 || mapData.Count == 0)
            {
                Logger.LogWarning("JMA: empty station table or map data, falling back to METAR");
                return await GetMetarFallbackAsync(latitude, longitude, token);
            }

            // Step 4: Choose the best station in this snapshot and fill its gaps from nearby stations
            // (a stale or distant AMeDAS station still gives METAR a chance to do better)
            var candidates = GetStationObservations(latitude, longitude, stationTable, mapData, hourlyData, snapshotTime);
            var observation = ObservationSelector.SelectAndFill(candidates, TimeProvider.GetUtcNow());
            if (observation is not null) return await WithMetarFallbackAsync(observation, latitude, longitude, token);

            Logger.LogWarning("JMA: no suitable station found, falling back to METAR");
            return await GetMetarFallbackAsync(latitude, longitude, token);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "JMA: error fetching observation for ({Lat}, {Lon}), falling back to METAR", latitude, longitude);
            return await GetMetarFallbackAsync(latitude, longitude, token);
        }
    }

    /// <summary>
    /// Gets the time of the latest available AMeDAS snapshot from JMA.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The snapshot time in JST, or <c>null</c> if it cannot be retrieved.
    /// </returns>
    private async Task<DateTimeOffset?> GetLatestTimeAsync(CancellationToken token)
    {
        try
        {
            using var request = ServiceHelper.CreateRequest(ServiceUrls.JmaObservation.LatestTimeUrl);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode) return null;

            // Read the raw timestamp string from the response
            var raw = (await response.Content.ReadAsStringAsync(token)).Trim();

            // API returns ISO-8601 e.g. "2026-08-13T08:40:00+09:00"; snapshots are published every 10 minutes
            if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, out var dt)) return null;

            var jst = dt.ToOffset(JstOffset);
            return new DateTimeOffset(jst.Year, jst.Month, jst.Day, jst.Hour, jst.Minute - jst.Minute % 10, 0, JstOffset);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch latest_time");
            return null;
        }
    }

    /// <summary>
    /// Gets the station table from JMA AMeDAS, reusing the cached copy for <see cref="StationTableCacheDuration"/>.
    /// When a refresh fails, the previously cached table is used.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The station table or <c>null</c> if it cannot be retrieved.
    /// </returns>
    private async Task<Dictionary<string, JmaAmedasStation>?> GetStationTableAsync(CancellationToken token)
    {
        var cached = _stationTable;
        var now = TimeProvider.GetUtcNow();
        if (cached is not null && now - cached.FetchedAt < StationTableCacheDuration) return cached.Table;

        try
        {
            using var request = ServiceHelper.CreateRequest(ServiceUrls.JmaObservation.StationTableUrl);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode) return cached?.Table;

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var table = await JsonSerializer.DeserializeAsync(stream, JmaJsonContext.Default.DictionaryStringJmaAmedasStation, token);
            if (table is not { Count: > 0 }) return cached?.Table;

            _stationTable = new CachedStationTable(table, now);
            return table;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch station table");
            return cached?.Table;
        }
    }

    /// <summary>
    /// Gets the hourly snapshot (the only one with present weather), downloading it once per hour.
    /// </summary>
    /// <param name="hourlyTime">The on-the-hour snapshot time (JST).</param>
    /// <param name="token">The token.</param>
    /// <returns>The hourly snapshot or <c>null</c> if it cannot be retrieved.</returns>
    private async Task<Dictionary<string, JmaAmedasObservation>?> GetHourlySnapshotAsync(DateTimeOffset hourlyTime, CancellationToken token)
    {
        var key = FormatKey(hourlyTime);
        var cached = _hourlySnapshot;
        if (cached is not null && cached.Key == key) return cached.Data;

        var data = await GetMapDataAsync(key, token);
        if (data is not null) _hourlySnapshot = new CachedSnapshot(key, data);
        return data;
    }

    /// <summary>
    /// Formats a snapshot time (JST) as a map snapshot key.
    /// </summary>
    private static string FormatKey(DateTimeOffset time) =>
        time.ToOffset(JstOffset).ToString(SnapshotKeyFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the map snapshot data from JMA AMeDAS for the given timestamp.
    /// </summary>
    /// <param name="timestamp">The timestamp.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The map data or <c>null</c> if it cannot be retrieved.
    /// </returns>
    private async Task<Dictionary<string, JmaAmedasObservation>?> GetMapDataAsync(string timestamp, CancellationToken token)
    {
        try
        {
            var url = string.Format(ServiceUrls.JmaObservation.MapDataUrl, timestamp);
            Logger.LogDebug("JMA: fetching map snapshot {Url}", url);

            using var request = ServiceHelper.CreateRequest(url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            return await JsonSerializer.DeserializeAsync(stream, JmaJsonContext.Default.DictionaryStringJmaAmedasObservation, token);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch map data for {Timestamp}", timestamp);
            return null;
        }
    }

    /// <summary>
    /// Gets the observation of every station in the snapshot that reports a temperature, with its distance set.
    /// </summary>
    /// <param name="targetLat">The target lat.</param>
    /// <param name="targetLon">The target lon.</param>
    /// <param name="stationTable">The station table.</param>
    /// <param name="mapData">The map data.</param>
    /// <param name="hourlyData">The hourly snapshot used for present weather, or <c>null</c> when <paramref name="mapData"/> is hourly.</param>
    /// <param name="snapshotTime">The snapshot time.</param>
    /// <returns>One observation per station (empty if none is usable).</returns>
    private static List<WeatherObservation> GetStationObservations(double targetLat, double targetLon, Dictionary<string, JmaAmedasStation> stationTable,
        Dictionary<string, JmaAmedasObservation> mapData, Dictionary<string, JmaAmedasObservation>? hourlyData, DateTimeOffset snapshotTime)
    {
        var observations = new List<WeatherObservation>();

        // Iterate through all stations in the station table
        foreach (var (stationId, station) in stationTable)
        {
            // Only consider stations that have data in this snapshot
            if (!mapData.TryGetValue(stationId, out var obs)) continue;

            // Station must have at least a valid temperature to be useful
            if (GetValue(obs.Temp) is null) continue;

            // Decode lat/lon from [degrees, decimal_minutes] arrays
            var (stLat, stLon) = DecodeLatLon(station);
            if (stLat is null || stLon is null) continue;

            var hourly = hourlyData?.GetValueOrDefault(stationId);
            var distance = ObservationHelper.CalculateDistance(targetLat, targetLon, stLat.Value, stLon.Value);
            observations.Add(MapToWeatherObservation(stationId, station, obs, hourly, stLat.Value, stLon.Value, distance, snapshotTime));
        }

        return observations;
    }

    /// <summary>
    /// Maps the JMA AMeDAS station and observation data to a <see cref="WeatherObservation"/>.
    /// </summary>
    /// <param name="stationId">The station identifier.</param>
    /// <param name="station">The station.</param>
    /// <param name="obs">The obs.</param>
    /// <param name="hourly">The station's entry in the hourly snapshot (for present weather), if any.</param>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <param name="distanceKm">The distance km.</param>
    /// <param name="snapshotTime">The snapshot time.</param>
    /// <returns>The mapped weather observation.</returns>
    private static WeatherObservation MapToWeatherObservation(string stationId, JmaAmedasStation station, JmaAmedasObservation obs,
        JmaAmedasObservation? hourly, double lat, double lon, double distanceKm, DateTimeOffset snapshotTime)
    {
        // Wind speed: AMeDAS reports in m/s → convert to km/h
        var windMps = GetValue(obs.Wind);
        var windKmh = windMps.HasValue ? ObservationHelper.MpsToKmh(windMps.Value) : (double?)null;

        // Wind gust: AMeDAS reports in m/s → convert to km/h
        var gustMps = GetValue(obs.MaxWind);
        var gustKmh = gustMps.HasValue ? ObservationHelper.MpsToKmh(gustMps.Value) : (double?)null;

        // Wind direction: sector integer → degrees
        var windDirSector = (int?)GetValue(obs.WindDirection);
        var windDirDeg = windDirSector is >= 0 && windDirSector.Value < WindSectorDegrees.Length
            ? WindSectorDegrees[windDirSector.Value]
            : null;

        // Dew point: derive from temperature and humidity if both available
        var temp = GetValue(obs.Temp);
        var humidity = GetValue(obs.Humidity);
        var dewPoint = temp.HasValue && humidity.HasValue
            ? ObservationHelper.CalculateDewPoint(temp.Value, humidity.Value)
            : (double?)null;

        // Pressure: only sea-level (normalPressure); station pressure is not comparable at elevation
        var pressureHpa = GetValue(obs.NormalPressure);

        // Visibility: AMeDAS reports in metres
        var visibilityKm = GetValue(obs.Visibility) / MetersPerKilometer;

        // Present weather is only in the hourly snapshot
        var weather = GetValue(obs.Weather) ?? GetValue(hourly?.Weather);

        // Map to WeatherObservation
        return new WeatherObservation
        {
            StationId = stationId,
            StationName = station.EnName,
            Latitude = lat,
            Longitude = lon,
            ElevationMeters = station.Alt,
            Region = WeatherRegion.Japan,
            Source = SourceLabel,
            Timestamp = snapshotTime,
            DistanceKm = distanceKm,
            TemperatureCelsius = temp,
            DewPointCelsius = dewPoint,
            RelativeHumidity = humidity,
            WindSpeedKmh = windKmh,
            WindDirectionDegrees = windDirDeg,
            WindGustKmh = gustKmh,
            PressureHpa = pressureHpa,
            VisibilityKm = visibilityKm,
            PrecipitationLastHourMm = GetValue(obs.Precipitation1h),
            PrecipitationLast3HoursMm = GetValue(obs.Precipitation3h),
            WeatherCode = ObservationWeatherCodes.FromJmaWeather((int?)weather)
        };
    }

    /// <summary>
    /// Gets the value of an AMeDAS <c>[value, flag]</c> element, or <c>null</c> when it is missing or its quality
    /// flag marks it as unreliable.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The value, or <c>null</c>.</returns>
    /// <remarks>
    /// Flags: 0 normal and 1 quasi-normal are accepted; 2–3 highly questionable, 4 insufficient data,
    /// 5 station suspended and 6 missing are rejected. A missing flag is treated as normal.
    /// </remarks>
    private static double? GetValue(List<double?>? element)
    {
        if (element is not { Count: > 0 } || element[0] is not { } value) return null;

        var flag = element.Count > 1 ? element[1] : null;
        return flag is null or 0 or 1 ? value : null;
    }

    /// <summary>
    /// Decodes JMA lat/lon from [degrees, decimal_minutes] arrays into decimal degrees.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The decoded latitude and longitude in decimal degrees.</returns>
    private static (double? Lat, double? Lon) DecodeLatLon(JmaAmedasStation station)
    {
        if (station.Lat is not { Count: >= 2 } || station.Lon is not { Count: >= 2 })
            return (null, null);

        // Convert from [degrees, decimal_minutes] to decimal degrees
        var lat = station.Lat[0] + station.Lat[1] / 60.0;
        var lon = station.Lon[0] + station.Lon[1] / 60.0;
        return (lat, lon);
    }

    /// <summary>
    /// A cached station table and the time it was downloaded.
    /// </summary>
    private sealed record CachedStationTable(Dictionary<string, JmaAmedasStation> Table, DateTimeOffset FetchedAt);

    /// <summary>
    /// A cached map snapshot and its key.
    /// </summary>
    private sealed record CachedSnapshot(string Key, Dictionary<string, JmaAmedasObservation> Data);
}

/// <summary>
/// Source-generated JSON context for the JMA AMeDAS station table and map snapshots.
/// </summary>
[JsonSerializable(typeof(Dictionary<string, JmaAmedasStation>))]
[JsonSerializable(typeof(Dictionary<string, JmaAmedasObservation>))]
internal partial class JmaJsonContext : JsonSerializerContext { }


