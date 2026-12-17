using System.Globalization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Service to fetch weather observations from DWD (Deutscher Wetterdienst) - Germany
/// Uses DWD Open Data POI (Point of Interest) observations
/// Data source: https://opendata.dwd.de/weather/weather_reports/poi/
/// </summary>
/// <remarks>
/// POI CSV layout: line 0 = English column names, line 1 = units, line 2 = German column names,
/// line 3+ = hourly data rows (newest first). Missing values are "---" and the decimal separator
/// is a comma. Columns are located by their English name so a reordering upstream does not
/// silently shift values.
/// </remarks>
public partial class DwdObservationService : ObservationServiceBase
{
    private const string SourceLabel = "DWD";
    private const string MissingValue = "---";
    private const int FirstDataLine = 3;

    /// <summary>
    /// Only stations within this distance (km) are fetched.
    /// </summary>
    private const double SearchRadiusKm = 100;

    /// <summary>
    /// Number of nearest stations (of any type) to fetch.
    /// </summary>
    private const int NearestStationsToFetch = 3;

    /// <summary>
    /// Minimum number of synoptic stations to fetch. Most non-synoptic POI stations only report temperature,
    /// so synoptic stations are always included to supply wind, pressure, cloud cover and present weather.
    /// </summary>
    private const int MinimumSynopticStations = 2;

    // English column names as published in line 0 of the POI CSV
    private const string CloudCoverColumn = "cloud_cover_total";
    private const string DewPointColumn = "dew_point_temperature_at_2_meter_above_ground";
    private const string TemperatureColumn = "dry_bulb_temperature_at_2_meter_above_ground";
    private const string VisibilityColumn = "horizontal_visibility";
    private const string GustColumn = "maximum_wind_speed_last_hour";
    private const string WindDirectionColumn = "mean_wind_direction_during_last_10_min_at_10_meters_above_ground";
    private const string WindSpeedColumn = "mean_wind_speed_during_last_10_min_at_10_meters_above_ground";
    private const string Precipitation1HColumn = "precipitation_amount_last_hour";
    private const string Precipitation3HColumn = "precipitation_amount_last_3_hours";
    private const string Precipitation6HColumn = "precipitation_amount_last_6_hours";
    private const string PresentWeatherColumn = "present_weather";
    private const string PressureColumn = "pressure_reduced_to_mean_sea_level";
    private const string HumidityColumn = "relative_humidity";
    private const string GroundTemperatureColumn = "temperature_at_5_cm_above_ground";

    private const double GroundTemperatureHeightMeters = 0.05;

    /// <inheritdoc />
    protected override WeatherRegion Region => WeatherRegion.Germany;

    /// <inheritdoc />
    protected override string TestUrl => ServiceUrls.DwdObservation.TestDwdObservationUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="DwdObservationService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="metarFallback">The METAR fallback service.</param>
    /// <param name="timeProvider">Optional time provider (defaults to system time).</param>
    public DwdObservationService(HttpClient httpClient, ILogger logger, MetarObservationService metarFallback,
        TimeProvider? timeProvider = null) : base(httpClient, logger, metarFallback, timeProvider)
    {
    }

    /// <summary>
    /// Gets the best weather observation for the given coordinates from the nearest DWD stations,
    /// filling fields the chosen station does not report from the others.
    /// Falls back to METAR when DWD has no data or only stale data.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// The observation or <c>null</c> if none is available.
    /// </returns>
    public override async Task<WeatherObservation?> GetAsync(double latitude, double longitude, CancellationToken token = default)
    {
        WeatherObservation? observation = null;

        try
        {
            Logger.LogDebug("Fetching DWD observation for ({Lat}, {Lon})", latitude, longitude);

            var stations = SelectCandidateStations(latitude, longitude);
            if (stations.Count == 0)
            {
                Logger.LogWarning("No DWD station within {Radius} km of ({Lat}, {Lon})", SearchRadiusKm, latitude, longitude);
            }
            else
            {
                var results = await Task.WhenAll(stations.Select(s => GetStationObservationAsync(s.Station, s.DistanceKm, token)));
                var candidates = results.OfType<WeatherObservation>().ToList();
                observation = ObservationSelector.SelectAndFill(candidates, TimeProvider.GetUtcNow());
                if (observation == null)
                {
                    Logger.LogInformation("None of the {Count} nearest DWD stations returned usable data", stations.Count);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching DWD observation for ({Lat}, {Lon})", latitude, longitude);
        }

        return await WithMetarFallbackAsync(observation, latitude, longitude, token);
    }

    /// <summary>
    /// Gets the station observation asynchronous.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <param name="distanceKm">The distance (km) from the requested location to the station.</param>
    /// <param name="token">The token.</param>
    /// <returns>
    /// The weather observation or <c>null</c> if none is available.
    /// </returns>
    private async Task<WeatherObservation?> GetStationObservationAsync(DwdStation station, double distanceKm, CancellationToken token)
    {
        try
        {
            var url = $"{ServiceUrls.DwdObservation.ServiceUrl}{station.Id}-BEOB.csv";
            Logger.LogDebug("Fetching DWD observation from {Url}", url);

            using var request = ServiceHelper.CreateRequest(url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("DWD API returned {StatusCode} for station {StationId}", response.StatusCode, station.Id);
                return null;
            }

            var csvContent = await response.Content.ReadAsStringAsync(token);
            return ParseDwdCsv(csvContent, station, distanceKm);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error fetching observation from DWD station {StationId}", station.Id);
            return null;
        }
    }

    /// <summary>
    /// Parses the DWD CSV, using the newest row that has a temperature.
    /// </summary>
    /// <param name="csvContent">Content of the CSV.</param>
    /// <param name="station">The station.</param>
    /// <param name="distanceKm">The distance (km) from the requested location to the station.</param>
    /// <returns>The observation or <c>null</c> if none is available.</returns>
    private WeatherObservation? ParseDwdCsv(string csvContent, DwdStation station, double distanceKm)
    {
        try
        {
            var lines = csvContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length <= FirstDataLine)
            {
                Logger.LogWarning("DWD CSV has insufficient lines");
                return null;
            }

            var columns = BuildColumnIndex(lines[0]);
            if (!columns.TryGetValue(NormalizeColumnName(TemperatureColumn), out var temperatureIndex))
            {
                Logger.LogWarning("DWD CSV header for station {StationId} has no temperature column", station.Id);
                return null;
            }

            // Rows are newest first; skip rows where the temperature has not been reported yet
            for (var i = FirstDataLine; i < lines.Length; i++)
            {
                var fields = lines[i].Split(';');
                if (ParseDwdDouble(fields, temperatureIndex) is null) continue;

                return MapRow(fields, columns, station, distanceKm);
            }

            Logger.LogWarning("DWD CSV for station {StationId} has no row with a temperature", station.Id);
            return null;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error parsing DWD CSV for station {StationId}", station.Id);
            return null;
        }
    }

    /// <summary>
    /// Maps a single CSV data row to a <see cref="WeatherObservation"/>.
    /// </summary>
    private WeatherObservation MapRow(string[] fields, Dictionary<string, int> columns, DwdStation station, double distanceKm)
    {
        double? Value(string column) =>
            columns.TryGetValue(NormalizeColumnName(column), out var index) ? ParseDwdDouble(fields, index) : null;

        var cloudCoverPercent = Value(CloudCoverColumn);
        var presentWeather = (int?)Value(PresentWeatherColumn);

        var observation = new WeatherObservation
        {
            Region = WeatherRegion.Germany,
            Source = SourceLabel,
            // Non-numeric IDs are padded with '_' only in the POI file names
            StationId = station.Id.TrimEnd('_'),
            StationName = station.Name,
            Latitude = station.Latitude,
            Longitude = station.Longitude,
            ElevationMeters = station.ElevationMeters,
            DistanceKm = distanceKm,
            Timestamp = ParseTimestamp(fields),
            TemperatureCelsius = Value(TemperatureColumn),
            DewPointCelsius = Value(DewPointColumn),
            WindDirectionDegrees = Value(WindDirectionColumn),
            WindSpeedKmh = Value(WindSpeedColumn),
            WindGustKmh = Value(GustColumn),
            PressureHpa = Value(PressureColumn),
            RelativeHumidity = Value(HumidityColumn),
            PrecipitationLastHourMm = Value(Precipitation1HColumn),
            PrecipitationLast3HoursMm = Value(Precipitation3HColumn),
            PrecipitationLast6HoursMm = Value(Precipitation6HColumn),

            // Published directly in km
            VisibilityKm = Value(VisibilityColumn),

            // Published as a percentage, not oktas
            CloudCover = ObservationHelper.GetCloudCoverDescriptionFromPercent(cloudCoverPercent),
            CloudCoverPercent = cloudCoverPercent,
            WeatherCode = ObservationWeatherCodes.FromDwdPresentWeather(presentWeather, cloudCoverPercent),
            Conditions = GetPresentWeatherDescription(presentWeather)
        };

        if (Value(GroundTemperatureColumn) is { } groundTemperature)
        {
            observation.TemperaturesAtHeight.Add(new HeightTemperature
            {
                HeightAboveGroundMeters = GroundTemperatureHeightMeters,
                TemperatureCelsius = groundTemperature
            });
        }

        return observation;
    }

    /// <summary>
    /// Gets the English description of a DWD POI <c>present_weather</c> code
    /// (DWD table "Zuordnung Code present_weather").
    /// </summary>
    /// <param name="code">The DWD present-weather code.</param>
    /// <returns>The description, or <c>null</c> when the code is missing or unknown.</returns>
    private static string? GetPresentWeatherDescription(int? code) => code switch
    {
        1 => "Clear",
        2 => "Fair",
        3 => "Cloudy",
        4 => "Overcast",
        5 => "Fog",
        6 => "Freezing fog",
        7 => "Light rain",
        8 => "Rain",
        9 => "Heavy rain",
        10 => "Freezing rain",
        11 => "Heavy freezing rain",
        12 => "Sleet",
        13 => "Heavy sleet",
        14 => "Light snow",
        15 => "Snow",
        16 => "Heavy snow",
        17 => "Ice pellets",
        18 => "Rain showers",
        19 => "Heavy rain showers",
        20 => "Sleet showers",
        21 => "Heavy sleet showers",
        22 => "Snow showers",
        23 => "Heavy snow showers",
        24 => "Graupel showers",
        25 => "Heavy graupel showers",
        26 => "Thunderstorm without precipitation",
        27 => "Thunderstorm",
        28 => "Heavy thunderstorm",
        29 => "Thunderstorm with hail",
        30 => "Heavy thunderstorm with hail",
        31 => "Gusts",
        _ => null
    };

    /// <summary>
    /// Parses the timestamp from the first two fields (DD.MM.YY and HH:MM, UTC).
    /// </summary>
    private DateTimeOffset? ParseTimestamp(string[] fields)
    {
        if (fields.Length < 2) return null;

        var text = $"{fields[0].Trim()} {fields[1].Trim()}";
        if (DateTimeOffset.TryParseExact(text, "dd.MM.yy HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var timestamp))
        {
            return timestamp;
        }

        Logger.LogWarning("Error parsing DWD timestamp: {Timestamp}", text);
        return null;
    }

    /// <summary>
    /// Builds a lookup of normalized column name to index from the English header line.
    /// </summary>
    private static Dictionary<string, int> BuildColumnIndex(string headerLine)
    {
        var headers = headerLine.Split(';');
        var columns = new Dictionary<string, int>(headers.Length, StringComparer.Ordinal);

        for (var i = 0; i < headers.Length; i++)
        {
            columns.TryAdd(NormalizeColumnName(headers[i]), i);
        }

        return columns;
    }

    /// <summary>
    /// Normalizes a column name so that inconsistent spaces/underscores and casing in the
    /// published header (e.g. "during last_10_min") still match.
    /// </summary>
    private static string NormalizeColumnName(string name)
    {
        Span<char> buffer = stackalloc char[name.Length];
        var length = 0;

        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c)) buffer[length++] = char.ToLowerInvariant(c);
        }

        return new string(buffer[..length]);
    }

    /// <summary>
    /// Parses the DWD double.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="index">The index.</param>
    /// <returns>The parsed double or <c>null</c> if parsing fails.</returns>
    private static double? ParseDwdDouble(string[] fields, int index)
    {
        if (fields.Length <= index) return null;

        var value = fields[index].Trim();
        if (string.IsNullOrEmpty(value) || value == MissingValue) return null;

        // DWD uses comma as decimal separator
        value = value.Replace(',', '.');
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : null;
    }

    /// <summary>
    /// Selects the stations to fetch: the nearest stations within <see cref="SearchRadiusKm"/>, plus further
    /// synoptic stations until at least <see cref="MinimumSynopticStations"/> are included.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <returns>The stations with their distances, nearest first (empty if none is within range).</returns>
    private static List<(DwdStation Station, double DistanceKm)> SelectCandidateStations(double latitude, double longitude)
    {
        var inRange = new List<(DwdStation Station, double DistanceKm)>();
        foreach (var station in Stations)
        {
            var distance = ObservationHelper.CalculateDistance(latitude, longitude, station.Latitude, station.Longitude);
            if (distance <= SearchRadiusKm) inRange.Add((station, distance));
        }

        inRange.Sort((a, b) => a.DistanceKm.CompareTo(b.DistanceKm));

        var selected = new List<(DwdStation Station, double DistanceKm)>();
        var synopticCount = 0;
        foreach (var candidate in inRange)
        {
            var isSynoptic = candidate.Station.IsSynoptic;
            if (selected.Count >= NearestStationsToFetch)
            {
                if (synopticCount >= MinimumSynopticStations) break;
                if (!isSynoptic) continue;
            }

            selected.Add(candidate);
            if (isSynoptic) synopticCount++;
        }

        return selected;
    }

    /// <summary>
    /// DWD weather station information.
    /// </summary>
    /// <param name="Id">The POI station ID (as used in the file name).</param>
    /// <param name="Name">The station name.</param>
    /// <param name="Latitude">The latitude in decimal degrees.</param>
    /// <param name="Longitude">The longitude in decimal degrees.</param>
    /// <param name="ElevationMeters">The station elevation in metres.</param>
    private sealed record DwdStation(string Id, string Name, double Latitude, double Longitude, double ElevationMeters)
    {
        /// <summary>
        /// Gets a value indicating whether this is a WMO synoptic station (five-digit ID), which reports the full
        /// set of elements rather than mostly temperature.
        /// </summary>
        public bool IsSynoptic { get; } = Id.Length == 5 && Id.All(char.IsAsciiDigit);
    }
}
