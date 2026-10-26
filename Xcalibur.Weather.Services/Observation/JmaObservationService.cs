using System.Text.Json;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Services.Observations.Jma;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from JMA (Japan Meteorological Agency) AMeDAS network.
/// Uses the public bosai API — no authentication required.
/// Station table:  https://www.jma.go.jp/bosai/amedas/const/amedastable.json
/// Latest time:    https://www.jma.go.jp/bosai/amedas/data/latest_time.txt
/// Map snapshot:   https://www.jma.go.jp/bosai/amedas/data/map/{yyyyMMddHH}0000.json
/// </summary>
public class JmaObservationService : ObservationServiceBase
{
    private const string BaseUrl = "https://www.jma.go.jp/bosai/amedas";
    private const string LatestTimeUrl = BaseUrl + "/data/latest_time.txt";
    private const string StationTableUrl = BaseUrl + "/const/amedastable.json";
    private const string MapDataUrl = BaseUrl + "/data/map/{0}.json";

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

    protected override WeatherRegion Region => WeatherRegion.Japan;

    /// <summary>
    /// Initializes a new instance of the <see cref="JmaObservationService"/> class.
    /// </summary>
    public JmaObservationService(
        HttpClient httpClient,
        ILogger logger,
        MetarObservationService metarFallback)
        : base(httpClient, logger, metarFallback)
    {
    }

    /// <summary>
    /// Gets the nearest weather observation from JMA AMeDAS for the given coordinates.
    /// Falls back to METAR if AMeDAS data cannot be retrieved.
    /// </summary>
    public override async Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        try
        {
            // Step 1: Get the timestamp of the latest available snapshot
            var timestamp = await GetLatestTimestampAsync(cancellationToken);
            if (timestamp is null)
            {
                Logger.LogWarning("JMA: could not retrieve latest_time, falling back to METAR");
                return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
            }

            // Step 2: Fetch station table and map snapshot in parallel
            var stationTableTask = GetStationTableAsync(cancellationToken);
            var mapDataTask = GetMapDataAsync(timestamp, cancellationToken);
            await Task.WhenAll(stationTableTask, mapDataTask);

            var stationTable = await stationTableTask;
            var mapData = await mapDataTask;

            if (stationTable is null || mapData is null || stationTable.Count == 0 || mapData.Count == 0)
            {
                Logger.LogWarning("JMA: empty station table or map data, falling back to METAR");
                return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
            }

            // Step 3: Find nearest station that has observation data in this snapshot
            var observation = FindNearestObservation(latitude, longitude, stationTable, mapData, timestamp);
            if (observation is not null) return observation;

            Logger.LogWarning("JMA: no suitable station found, falling back to METAR");
            return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "JMA: error fetching observation for ({Lat}, {Lon}), falling back to METAR", latitude, longitude);
            return await GetMetarFallbackAsync(latitude, longitude, cancellationToken);
        }
    }

    private async Task<string?> GetLatestTimestampAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = ServiceHelper.CreateRequest(LatestTimeUrl);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var raw = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();

            // API returns ISO-8601 e.g. "2026-08-13T08:40:00+09:00"
            // Map snapshots are published on the hour: format yyyyMMddHH0000
            if (!DateTimeOffset.TryParse(raw, out var dt)) return null;
            return dt.ToString("yyyyMMddHH") + "0000";
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch latest_time");
            return null;
        }
    }

    private async Task<Dictionary<string, JmaAmedasStation>?> GetStationTableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = ServiceHelper.CreateRequest(StationTableUrl);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<Dictionary<string, JmaAmedasStation>>(stream, cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch station table");
            return null;
        }
    }

    private async Task<Dictionary<string, JmaAmedasObservation>?> GetMapDataAsync(string timestamp, CancellationToken cancellationToken)
    {
        try
        {
            var url = string.Format(MapDataUrl, timestamp);
            Logger.LogDebug("JMA: fetching map snapshot {Url}", url);

            using var request = ServiceHelper.CreateRequest(url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<Dictionary<string, JmaAmedasObservation>>(stream, cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "JMA: failed to fetch map data for {Timestamp}", timestamp);
            return null;
        }
    }

    private static WeatherObservation? FindNearestObservation(
        double targetLat, double targetLon,
        Dictionary<string, JmaAmedasStation> stationTable,
        Dictionary<string, JmaAmedasObservation> mapData,
        string timestamp)
    {
        WeatherObservation? nearest = null;
        var minDistance = double.MaxValue;

        foreach (var (stationId, station) in stationTable)
        {
            // Only consider stations that have data in this snapshot
            if (!mapData.TryGetValue(stationId, out var obs)) continue;

            // Station must have at least temperature to be useful
            if (obs.Temp?[0] is null) continue;

            var (stLat, stLon) = DecodeLatLon(station);
            if (stLat is null || stLon is null) continue;

            var distance = ObservationHelper.CalculateDistance(targetLat, targetLon, stLat.Value, stLon.Value);
            if (distance >= minDistance) continue;

            minDistance = distance;
            nearest = MapToWeatherObservation(stationId, station, obs, stLat.Value, stLon.Value, distance, timestamp);
        }

        return nearest;
    }

    private static WeatherObservation MapToWeatherObservation(
        string stationId,
        JmaAmedasStation station,
        JmaAmedasObservation obs,
        double lat, double lon,
        double distanceKm,
        string timestamp)
    {
        // Parse observation timestamp from the snapshot key (yyyyMMddHHmmss).
        // JMA AMeDAS snapshot keys are expressed in JST (UTC+9), not UTC.
        DateTimeOffset? observedAt = null;
        if (DateTime.TryParseExact(timestamp, "yyyyMMddHHmmss",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsedLocal))
        {
            observedAt = new DateTimeOffset(parsedLocal, TimeSpan.FromHours(9));
        }

        // Wind speed: AMeDAS reports in m/s → convert to km/h
        var windMps = obs.Wind?[0];
        var windKmh = windMps.HasValue ? ObservationHelper.MpsToKmh(windMps.Value) : (double?)null;

        var gustMps = obs.MaxWind?[0];
        var gustKmh = gustMps.HasValue ? ObservationHelper.MpsToKmh(gustMps.Value) : (double?)null;

        // Wind direction: sector integer → degrees
        var windDirSector = (int?)obs.WindDirection?[0];
        var windDirDeg = windDirSector.HasValue && windDirSector.Value >= 0 && windDirSector.Value < WindSectorDegrees.Length
            ? WindSectorDegrees[windDirSector.Value]
            : null;

        // Dew point: derive from temperature and humidity if both available
        var temp = obs.Temp?[0];
        var humidity = obs.Humidity?[0];
        var dewPoint = temp.HasValue && humidity.HasValue
            ? ObservationHelper.CalculateDewPoint(temp.Value, humidity.Value)
            : (double?)null;

        // Pressure: prefer normalPressure (MSL), fall back to station pressure
        var pressureHpa = obs.NormalPressure?[0] ?? obs.Pressure?[0];

        return new WeatherObservation
        {
            StationId = stationId,
            StationName = station.EnName,
            Latitude = lat,
            Longitude = lon,
            ElevationMeters = station.Alt,
            Region = WeatherRegion.Japan,
            Source = "JMA",
            Timestamp = observedAt,
            DistanceKm = distanceKm,
            TemperatureCelsius = temp,
            DewPointCelsius = dewPoint,
            RelativeHumidity = humidity,
            WindSpeedKmh = windKmh,
            WindDirectionDegrees = windDirDeg,
            WindGustKmh = gustKmh,
            PressureHpa = pressureHpa,
            PrecipitationLastHourMm = obs.Precipitation1h?[0],
            PrecipitationLast3HoursMm = obs.Precipitation3h?[0]
        };
    }

    /// <summary>
    /// Decodes JMA lat/lon from [degrees, decimal_minutes] arrays into decimal degrees.
    /// </summary>
    private static (double? Lat, double? Lon) DecodeLatLon(JmaAmedasStation station)
    {
        if (station.Lat is not { Count: >= 2 } || station.Lon is not { Count: >= 2 })
            return (null, null);

        var lat = station.Lat[0] + station.Lat[1] / 60.0;
        var lon = station.Lon[0] + station.Lon[1] / 60.0;
        return (lat, lon);
    }
}


