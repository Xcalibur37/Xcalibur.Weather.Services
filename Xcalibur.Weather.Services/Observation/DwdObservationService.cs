using System.Globalization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Service to fetch weather observations from DWD (Deutscher Wetterdienst) - Germany
/// Uses DWD Open Data POI (Point of Interest) observations
/// Data source: https://opendata.dwd.de/weather/weather_reports/poi/
/// </summary>
public class DwdObservationService : IObservationProvider
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly MetarObservationService _metarFallback;

    // DWD Open Data - POI observations provide hourly updates for specific locations
    private const string DwdPoiBaseUrl = "https://opendata.dwd.de/weather/weather_reports/poi/";

    /// <summary>
    /// Major German weather stations with coordinates
    /// Station IDs from DWD POI network
    /// </summary>
    private static readonly List<DwdStation> Stations = new()
    {
        new("10637", "Berlin-Tempelhof", 52.4675, 13.4021),
        new("10384", "Hamburg-Fuhlsbüttel", 53.6331, 10.0069),
        new("10865", "München-Stadt", 48.1628, 11.5433),
        new("10513", "Frankfurt/Main", 50.0500, 8.5996),
        new("10729", "Köln/Bonn", 50.8659, 7.1427),
        new("10147", "Stuttgart-Schnarrenberg", 48.8286, 9.2000),
        new("10315", "Düsseldorf", 51.2969, 6.7681),
        new("10113", "Dresden-Klotzsche", 51.1281, 13.7543),
        new("10338", "Leipzig-Holzhausen", 51.3153, 12.4458),
        new("10379", "Hannover", 52.4606, 9.6850),
        new("10469", "Bremen", 53.0478, 8.7969),
        new("10548", "Nürnberg", 49.5031, 11.0547),
        new("10763", "Freiburg", 48.0247, 7.8342),
        new("13670", "Rostock-Warnemünde", 54.1831, 12.0819)
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="DwdObservationService"/> class.
    /// </summary>
    public DwdObservationService(
        HttpClient httpClient, ILogger logger, MetarObservationService metarFallback)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _metarFallback = metarFallback ?? throw new ArgumentNullException(nameof(metarFallback));
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates
    /// </summary>
    public async Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogDebug("Fetching DWD observation for ({Lat}, {Lon})", latitude, longitude);

            // Find nearest DWD station
            var nearestStation = FindNearestStation(latitude, longitude);
            if (nearestStation == null)
            {
                _logger.LogWarning("No DWD station found for ({Lat}, {Lon}), using METAR fallback", latitude, longitude);
                return await FallbackToMetar(latitude, longitude, cancellationToken);
            }

            // Fetch observation from nearest station
            var observation = await GetStationObservationAsync(nearestStation, latitude, longitude, cancellationToken);

            if (observation != null)
            {
                observation.Region = WeatherRegion.Germany;
                observation.Source = "DWD";
                return observation;
            }

            // Fallback to METAR if DWD fetch fails
            _logger.LogInformation("DWD station {StationId} returned no data, using METAR fallback", nearestStation.Id);
            return await FallbackToMetar(latitude, longitude, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching DWD observation, falling back to METAR");
            return await FallbackToMetar(latitude, longitude, cancellationToken);
        }
    }

    private async Task<WeatherObservation?> FallbackToMetar(
        double latitude, double longitude, CancellationToken cancellationToken)
    {
        var observation = await _metarFallback.GetObservationAsync(latitude, longitude, cancellationToken);
        if (observation != null)
        {
            observation.Region = WeatherRegion.Germany;
            observation.Source = "METAR";
        }
        return observation;
    }

    private async Task<WeatherObservation?> GetStationObservationAsync(
        DwdStation station, double targetLat, double targetLon, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"{DwdPoiBaseUrl}{station.Id}-BEOB.csv";
            _logger.LogDebug("Fetching DWD observation from {Url}", url);

            using var request = ServiceHelper.CreateRequest(url);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("DWD API returned {StatusCode} for station {StationId}", response.StatusCode, station.Id);
                return null;
            }

            // Read CSV content
            var csvContent = await response.Content.ReadAsStringAsync(cancellationToken);

            // Parse CSV and extract latest observation
            return ParseDwdCsv(csvContent, station, targetLat, targetLon);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching observation from DWD station {StationId}", station.Id);
            return null;
        }
    }

    private WeatherObservation? ParseDwdCsv(string csvContent, DwdStation station, double targetLat, double targetLon)
    {
        try
        {
            var lines = csvContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            // DWD CSV format:
            // Line 0: Station ID + field names (English)
            // Line 1: Station ID + units
            // Line 2: "Datum" + field names (German)
            // Line 3+: Data rows (most recent first)

            if (lines.Length < 4)
            {
                _logger.LogWarning("DWD CSV has insufficient lines");
                return null;
            }

            // Get the most recent observation (line 3)
            var dataLine = lines[3];
            var fields = dataLine.Split(';');

            if (fields.Length < 10)
            {
                _logger.LogWarning("DWD CSV data line has insufficient fields");
                return null;
            }

            // Parse observation (fields are semicolon-separated)
            // Verified column indices from live DWD POI CSV (opendata.dwd.de/weather/weather_reports/poi/):
            //  0: Date (DD.MM.YY)
            //  1: Time (HH:MM UTC)
            //  2: cloud_cover_total (oktas 0-9 / WMO code)
            //  5: dew_point_temperature_at_2_meter_above_ground (°C)
            //  9: dry_bulb_temperature_at_2_meter_above_ground (°C)
            // 14: horizontal_visibility (km/10 -> divide by 10 for km)
            // 18: maximum_wind_speed_as_10min_mean_during_last_hour (km/h) -> gust
            // 22: mean_wind_direction_during_last_10min_at_10m (degrees)
            // 23: mean_wind_speed_during_last_10min_at_10m (km/h)
            // 31: precipitation_amount_last_3_hours (mm)
            // 32: precipitation_amount_last_6_hours (mm)
            // 33: precipitation_amount_last_hour (mm)
            // 35: present_weather (WMO code string)
            // 36: pressure_reduced_to_mean_sea_level (hPa)
            // 37: relative_humidity (%)

            var observation = new WeatherObservation
            {
                Region = WeatherRegion.Germany,
                StationId = station.Id,
                StationName = station.Name,
                Latitude = station.Latitude,
                Longitude = station.Longitude,
                DistanceKm = ObservationHelper.CalculateDistance(targetLat, targetLon, station.Latitude, station.Longitude)
            };

            // Parse timestamp
            if (fields.Length > 1 && !string.IsNullOrWhiteSpace(fields[0]) && !string.IsNullOrWhiteSpace(fields[1]))
            {
                var dateStr = fields[0].Trim();
                var timeStr = fields[1].Trim();

                try
                {
                    // Parse date: DD.MM.YY
                    var dateParts = dateStr.Split('.');
                    if (dateParts.Length == 3)
                    {
                        var day = int.Parse(dateParts[0]);
                        var month = int.Parse(dateParts[1]);
                        var year = 2000 + int.Parse(dateParts[2]); // Assumes 20xx

                        // Parse time: HH:MM
                        var timeParts = timeStr.Split(':');
                        if (timeParts.Length == 2)
                        {
                            var hour = int.Parse(timeParts[0]);
                            var minute = int.Parse(timeParts[1]);

                            observation.Timestamp = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error parsing DWD timestamp: {Date} {Time}", dateStr, timeStr);
                }
            }

            // Parse numeric fields (DWD uses "---" for missing values and "," as decimal separator)
            observation.TemperatureCelsius = ParseDwdDouble(fields, 9);
            observation.DewPointCelsius = ParseDwdDouble(fields, 5);
            observation.WindDirectionDegrees = ParseDwdDouble(fields, 22);
            observation.WindSpeedKmh = ParseDwdDouble(fields, 23);
            observation.WindGustKmh = ParseDwdDouble(fields, 18);
            observation.PressureHpa = ParseDwdDouble(fields, 36);
            observation.RelativeHumidity = ParseDwdDouble(fields, 37);
            observation.PrecipitationLastHourMm = ParseDwdDouble(fields, 33);
            observation.PrecipitationLast3HoursMm = ParseDwdDouble(fields, 31);
            observation.PrecipitationLast6HoursMm = ParseDwdDouble(fields, 32);

            // Visibility: DWD reports in units of 100m (divide by 10 to get km)
            var rawVisibility = ParseDwdDouble(fields, 14);
            observation.VisibilityKm = rawVisibility.HasValue ? rawVisibility.Value / 10.0 : null;

            // Cloud cover: DWD reports as oktas (0-8) or WMO code; store as descriptive string
            var rawCloud = ParseDwdDouble(fields, 2);
            observation.CloudCover = rawCloud.HasValue ? GetDwdCloudCoverDescription((int)rawCloud.Value) : null;

            // Present weather: WMO numeric code stored as string for downstream condition resolution
            var rawWeather = ParseDwdDouble(fields, 35);
            observation.Conditions = rawWeather.HasValue ? $"WMO{(int)rawWeather.Value:D2}" : null;

            return observation;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error parsing DWD CSV for station {StationId}", station.Id);
            return null;
        }
    }

    /// <summary>
    /// Converts a DWD cloud cover okta value (0-9) to a descriptive string.
    /// DWD uses WMO okta scale: 0=clear, 1-2=few, 3-4=scattered, 5-7=broken, 8=overcast, 9=sky obscured.
    /// </summary>
    private static string? GetDwdCloudCoverDescription(int oktas) => oktas switch
    {
        0 => "Clear",
        1 or 2 => "Few",
        3 or 4 => "Scattered",
        5 or 6 or 7 => "Broken",
        8 => "Overcast",
        9 => "Sky Obscured",
        _ => null
    };

    private static double? ParseDwdDouble(string[] fields, int index)
    {
        if (fields.Length <= index) return null;

        var value = fields[index].Trim();
        if (string.IsNullOrEmpty(value) || value == "---") return null;

        // DWD uses comma as decimal separator
        value = value.Replace(',', '.');

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) 
            ? result 
            : null;
    }

    private static DwdStation? FindNearestStation(double latitude, double longitude)
    {
        DwdStation? nearest = null;
        var minDistance = double.MaxValue;

        foreach (var station in Stations)
        {
            var distance = ObservationHelper.CalculateDistance(latitude, longitude, station.Latitude, station.Longitude);
            if (distance < minDistance)
            {
                minDistance = distance;
                nearest = station;
            }
        }

        return nearest;
    }

    /// <summary>
    /// DWD weather station information
    /// </summary>
    private record DwdStation(string Id, string Name, double Latitude, double Longitude);
}
