using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.WeatherAlert.Bom;
using Xcalibur.Weather.Models.Services.WeatherAlert.Dwd;
using Xcalibur.Weather.Models.Services.WeatherAlert.Emsc;
using Xcalibur.Weather.Models.Services.WeatherAlert.EnvironmentCanada;
using Xcalibur.Weather.Models.Services.WeatherAlert.Gdacs;
using Xcalibur.Weather.Models.Services.WeatherAlert.Meteoalarm;
using Xcalibur.Weather.Models.Services.WeatherAlert.Nws;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather
{
    /// <summary>
    /// Service to interact with weather alert APIs (Meteoalarm + NWS + GDACS + Environment Canada + BOM Australia + EMSC + DWD).
    /// </summary>
    public class WeatherAlertService : ApiServiceBase
    {
        #region Fields

        /// <inheritdoc />
        protected override string ServiceName => "Weather alerts";

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.WeatherAlerts.TestNwsAlertsUrl;

        // EMSC: radius parameter is in degrees; conversion factor at the equator is 1 degree ≈ 111 km.
        private const double KmPerDegreeAtEquator = 111.0;
        private const int EmscDefaultRadiusKm = 500;
        private const int EmscEventLimit = 100;

        /// <summary>
        /// Maps display country names (and the special "Europe" region) to their
        /// canonical Meteoalarm feed slugs. The lookup is case-sensitive after
        /// trimming; pass the country name exactly as listed here.
        /// </summary>
        private static readonly Dictionary<string, string> MeteoalarmFeedSlugs =
            new(StringComparer.OrdinalIgnoreCase)
            {
                { "Europe",                  "europe"                      },
                { "Andorra",                 "andorra"                     },
                { "Austria",                 "austria"                     },
                { "Belgium",                 "belgium"                     },
                { "Bosnia and Herzegovina",  "bosnia-herzegovina"          },
                { "Bulgaria",                "bulgaria"                    },
                { "Croatia",                 "croatia"                     },
                { "Cyprus",                  "cyprus"                      },
                { "Czech Republic",          "czechia"                     },
                { "Denmark",                 "denmark"                     },
                { "Estonia",                 "estonia"                     },
                { "Finland",                 "finland"                     },
                { "France",                  "france"                      },
                { "Germany",                 "germany"                     },
                { "Greece",                  "greece"                      },
                { "Hungary",                 "hungary"                     },
                { "Iceland",                 "iceland"                     },
                { "Ireland",                 "ireland"                     },
                { "Israel",                  "israel"                      },
                { "Italy",                   "italy"                       },
                { "Latvia",                  "latvia"                      },
                { "Lithuania",               "lithuania"                   },
                { "Luxembourg",              "luxembourg"                  },
                { "Malta",                   "malta"                       },
                { "Moldova",                 "moldova"                     },
                { "Montenegro",              "montenegro"                  },
                { "Netherlands",             "netherlands"                 },
                { "North Macedonia",         "republic-of-north-macedonia" },
                { "Norway",                  "norway"                      },
                { "Poland",                  "poland"                      },
                { "Portugal",                "portugal"                    },
                { "Romania",                 "romania"                     },
                { "Serbia",                  "serbia"                      },
                { "Slovakia",                "slovakia"                    },
                { "Slovenia",                "slovenia"                    },
                { "Spain",                   "spain"                       },
                { "Sweden",                  "sweden"                      },
                { "Switzerland",             "switzerland"                 },
                { "Ukraine",                 "ukraine"                     },
                { "United Kingdom",          "united-kingdom"              },
            };

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the <see cref="WeatherAlertService"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="logger">The logger.</param>
        public WeatherAlertService(HttpClient httpClient, ILogger logger) : base(httpClient, logger)
        {
        }

        #endregion

        #region Methods

        #region Test API

        /// <summary>
        /// Tests the NWS alerts endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestNwsAlertsApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestNwsAlertsUrl, "NWS alerts", token);

        /// <summary>
        /// Tests the Meteoalarm feeds endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestMeteoalarmApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestMeteoalarmUrl, "Meteoalarm", token);

        /// <summary>
        /// Tests the GDACS endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestGdacsApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestGdacsUrl, "GDACS", token);

        /// <summary>
        /// Tests the Environment Canada GeoMet endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestEnvironmentCanadaApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestEnvironmentCanadaUrl, "Environment Canada alerts", token);

        /// <summary>
        /// Tests the BOM warnings endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestBomAlertsApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestBomAlertsUrl, "BOM alerts", token);

        /// <summary>
        /// Tests the EMSC earthquake endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestEmscApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestEmscUrl, "EMSC", token);

        /// <summary>
        /// Tests the DWD warnings endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestDwdAlertsApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.WeatherAlerts.TestDwdAlertsUrl, "DWD alerts", token);

        #endregion

        /// <summary>
        /// Gets weather alerts from the Meteoalarm feeds API for a given country.
        /// </summary>
        /// <param name="countryName">The country name (e.g., "Austria", "United Kingdom"). Must match a known Meteoalarm feed.</param>
        /// <param name="token">The token.</param>
        /// <param name="areaNames">The area names.</param>
        /// <returns>
        /// Meteoalarm response or null if the country is not supported or an error occurs.
        /// </returns>
        public async Task<MeteoalarmAlertsResponse?> GetMeteoalarmAlertsAsync(
            string countryName, CancellationToken token = default, IReadOnlyCollection<string>? areaNames = null)
        {
            try
            {
                if (!MeteoalarmFeedSlugs.TryGetValue(countryName.Trim(), out var countrySlug))
                {
                    Logger.LogWarning("No Meteoalarm feed found for country: {CountryName}", countryName);
                    return null;
                }

                var url = string.Format(ServiceUrls.WeatherAlerts.MeteoalarmUrl, countrySlug);
                Logger.LogDebug("Fetching Meteoalarm alerts for country: {CountryName}", countryName);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("Meteoalarm API returned {StatusCode} for country: {CountryName}", response.StatusCode, countryName);
                    return null;
                }

                // Deserialize the response stream into the Meteoalarm alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var meteoalarm = await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.MeteoalarmAlertsResponse, token);

                // The feed covers the whole country; keep only warnings whose areas match the location names
                if (meteoalarm?.Warnings is not null && areaNames is { Count: > 0 })
                {
                    meteoalarm.Warnings = FilterMeteoalarmByArea(meteoalarm.Warnings, areaNames);
                }
                return meteoalarm;
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching Meteoalarm alerts for country: {CountryName}", countryName);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Meteoalarm request timed out or was cancelled for country: {CountryName}", countryName);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize Meteoalarm response for country: {CountryName}", countryName);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching Meteoalarm alerts for country: {CountryName}", countryName);
                return null;
            }
        }

        /// <summary>
        /// Gets weather alerts from NWS (National Weather Service) API.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// NWS alerts response or null on error.
        /// </returns>
        public async Task<NwsAlertsResponse?> GetNwsAlertsAsync(
            string latitude, string longitude, CancellationToken token = default)
        {
            try
            {
                // Validate input parameters
                if (string.IsNullOrWhiteSpace(latitude) || string.IsNullOrWhiteSpace(longitude))
                {
                    Logger.LogWarning("Invalid coordinates provided for NWS alerts: ({Latitude}, {Longitude})", latitude, longitude);
                    return null;
                }

                // Construct the NWS API URL
                var url = string.Format(ServiceUrls.WeatherAlerts.NwsAlertsUrl, latitude, longitude);
                Logger.LogDebug("Fetching NWS alerts for ({Latitude}, {Longitude})", latitude, longitude);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("NWS API returned {StatusCode} for ({Latitude}, {Longitude})", response.StatusCode, latitude, longitude);
                    return null;
                }

                // Deserialize the response stream into the NWS alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.NwsAlertsResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching NWS alerts for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "NWS request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize NWS response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching NWS alerts for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets weather alerts from GDACS (Global Disaster Alert and Coordination System) API.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// GDACS response or null on error.
        /// </returns>
        public async Task<GdacsAlertsResponse?> GetGdacsAlertsAsync(
            string latitude, string longitude, CancellationToken token = default)
        {
            try
            {
                // Validate input parameters
                var url = string.Format(ServiceUrls.WeatherAlerts.GdacsUrl, latitude, longitude);
                Logger.LogDebug("Fetching GDACS alerts for ({Latitude}, {Longitude})", latitude, longitude);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("GDACS API returned {StatusCode} for ({Latitude}, {Longitude})", response.StatusCode, latitude, longitude);
                    return null;
                }

                // Deserialize the response stream into the GDACS alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.GdacsAlertsResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching GDACS alerts for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "GDACS request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize GDACS response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching GDACS alerts for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets all current weather alerts from Environment Canada via the GeoMet WFS Current-Alerts layer.
        /// Returns a GeoJSON FeatureCollection; filter by <see cref="Xcalibur.Weather.Models.Services.WeatherAlert.EnvironmentCanada.EnvironmentCanadaAlertPropertiesResponse.ProvinceCode" /> client-side if required.
        /// </summary>
        /// <param name="token">The cancellation token.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns>
        /// Environment Canada response or null on error.
        /// </returns>
        public async Task<EnvironmentCanadaAlertsResponse?> GetEnvironmentCanadaAlertsAsync(
            CancellationToken token = default, string? latitude = null, string? longitude = null)
        {
            try
            {
                Logger.LogDebug("Fetching Environment Canada alerts from GeoMet Current-Alerts layer");

                // Restrict to alert polygons intersecting the location (EPSG:4326 axis order is lat,lon for WFS 2.0).
                var url = ServiceUrls.WeatherAlerts.EnvironmentCanadaUrl;
                if (double.TryParse(latitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat) &&
                    double.TryParse(longitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lon))
                {
                    const double delta = 0.001;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    url += string.Create(inv, $"&bbox={lat - delta},{lon - delta},{lat + delta},{lon + delta},urn:ogc:def:crs:EPSG::4326");
                }

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("Environment Canada GeoMet API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // Deserialize the GeoJSON FeatureCollection response
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.EnvironmentCanadaAlertsResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching Environment Canada alerts");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Environment Canada request timed out or was cancelled");
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize Environment Canada response");
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching Environment Canada alerts");
                return null;
            }
        }

        /// <summary>
        /// Gets all current weather alerts from the Australian Bureau of Meteorology (BOM) v1 warnings API.
        /// Returns all national warnings; filter by <see cref="Xcalibur.Weather.Models.Services.WeatherAlert.Bom.BomWarningResponse.State" /> client-side if required.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="stateCode">The state code.</param>
        /// <returns>
        /// BOM alerts response or null on error.
        /// </returns>
        public async Task<BomAlertsResponse?> GetBomAlertsAsync(CancellationToken token = default, string? stateCode = null)
        {
            try
            {
                Logger.LogDebug("Fetching BOM alerts from v1 warnings API");

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(ServiceUrls.WeatherAlerts.BomAlertsUrl);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("BOM API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // Deserialize the response stream into the BOM alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var result = await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.BomAlertsResponse, token);

                // The API returns all national warnings; keep only the requested state/territory
                if (result is not null && !string.IsNullOrWhiteSpace(stateCode))
                {
                    var state = stateCode.Trim();
                    result.Data = result.Data
                        .Where(w => string.Equals(w.State?.Trim(), state, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
                return result;
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching BOM alerts");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "BOM request timed out or was cancelled");
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize BOM response");
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching BOM alerts");
                return null;
            }
        }

        /// <summary>
        /// Gets earthquake alerts from EMSC (European-Mediterranean Seismological Centre) for a specific location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="radiusKm">The search radius in kilometers (default: 500).</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// EMSC response or null if request fails.
        /// </returns>
        public async Task<EmscAlertsResponse?> GetEmscAlertsAsync(
            string latitude, string longitude, int radiusKm = EmscDefaultRadiusKm, CancellationToken token = default)
        {
            Logger.LogDebug("Fetching EMSC earthquake alerts for ({Latitude}, {Longitude}) within {Radius}km",
                latitude, longitude, radiusKm);

            try
            {
                // EMSC API expects radius in degrees, not kilometers
                // Approximate conversion: 1 degree ≈ 111 km at the equator
                var radiusDegrees = radiusKm / KmPerDegreeAtEquator;

                // Construct the EMSC API URL
                var url = string.Format(ServiceUrls.WeatherAlerts.EmscUrl, latitude, longitude,
                    EmscEventLimit,
                    radiusDegrees.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("EMSC API returned {StatusCode} for ({Latitude}, {Longitude}). Reason: {Reason}",
                        response.StatusCode, latitude, longitude, response.ReasonPhrase);
                    return null;
                }

                // Deserialize the response stream into the EMSC alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.EmscAlertsResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching EMSC alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "EMSC request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize EMSC response for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching EMSC alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets weather warnings from DWD (Deutscher Wetterdienst - German Weather Service) for a specific location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <param name="stateShort">The state short.</param>
        /// <returns>
        /// DWD response or null if request fails.
        /// </returns>
        /// <remarks>
        /// Note: DWD API returns all warnings for Germany. Filtering by location should be done client-side using the provided coordinates.
        /// </remarks>
        public async Task<DwdAlertsResponse?> GetDwdAlertsAsync(
            string latitude, string longitude, CancellationToken token = default, string? stateShort = null)
        {
            Logger.LogDebug("Fetching DWD weather warnings for ({Latitude}, {Longitude})",
                latitude, longitude);

            try
            {
                // DWD API does not support filtering by coordinates, so we fetch all warnings and filter client-side if needed.
                var response = await Http.GetAsync(ServiceUrls.WeatherAlerts.DwdAlertsUrl, token);
                response.EnsureSuccessStatusCode();

                // Deserialize the response content into the DWD alerts response model
                var json = await response.Content.ReadAsStringAsync(token);

                // warnings.json may be wrapped as JSONP (warnWetter.loadWarnings({...});) - strip to the JSON object
                var start = json.IndexOf('{');
                var end = json.LastIndexOf('}');
                if (start > 0 && end > start) json = json[start..(end + 1)];

                var result = JsonSerializer.Deserialize(json, WeatherAlertJsonContext.Default.DwdAlertsResponse);

                // Keep only warnings for the requested federal state
                if (result is null || string.IsNullOrWhiteSpace(stateShort)) return result;
                result.Warnings = FilterDwdByState(result.Warnings, stateShort);
                result.VorabInformation = FilterDwdByState(result.VorabInformation, stateShort);
                return result;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error fetching DWD alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Filters a DWD warnings dictionary to the given federal state short code (e.g., "BY").
        /// </summary>
        /// <param name="source">The source.</param>
        /// <param name="stateShort">The state short.</param>
        /// <returns></returns>
        private static Dictionary<string, List<DwdWarningResponse>>? FilterDwdByState(
            Dictionary<string, List<DwdWarningResponse>>? source, string stateShort)
        {
            if (source is null) return null;

            var state = stateShort.Trim();
            var filtered = new Dictionary<string, List<DwdWarningResponse>>();
            foreach (var (cell, warnings) in source)
            {
                var matches = warnings
                    .Where(w => string.Equals(w.StateShort?.Trim(), state, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (matches.Count > 0) filtered[cell] = matches;
            }
            return filtered;
        }

        /// <summary>
        /// Filters Meteoalarm warnings to those with an area description matching any of the given location names.
        /// Matching is case- and diacritic-insensitive and uses "contains" in either direction.
        /// </summary>
        /// <param name="warnings">The warnings.</param>
        /// <param name="areaNames">The area names.</param>
        /// <returns></returns>
        private static List<MeteoalarmAlertResponse> FilterMeteoalarmByArea(
            List<MeteoalarmAlertResponse> warnings, IReadOnlyCollection<string> areaNames)
        {
            var names = areaNames
                .Select(NormalizeAreaName)
                .Where(n => n.Length > 0)
                .Distinct()
                .ToList();
            if (names.Count == 0) return warnings;

            return warnings
                .Where(w => w.Alert?.Info?.Any(info => info.Area?.Any(area =>
                {
                    var desc = NormalizeAreaName(area.AreaDesc);
                    return desc.Length > 0 && names.Any(n => desc.Contains(n) || n.Contains(desc));
                }) == true) == true)
                .ToList();
        }

        /// <summary>
        /// Normalizes a place name for comparison (lower-case, no diacritics, trimmed).
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The normalized area name.</returns>
        private static string NormalizeAreaName(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            var decomposed = value.Trim().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(char.ToLowerInvariant(c));
                }
            }
            return sb.ToString();
        }

        #endregion
    }

    /// <summary>
    /// JSON serialization context for weather alert types.
    /// </summary>
    [JsonSerializable(typeof(MeteoalarmAlertsResponse))]
    [JsonSerializable(typeof(MeteoalarmAlertResponse))]
    [JsonSerializable(typeof(MeteoalarmCapAlertResponse))]
    [JsonSerializable(typeof(MeteoalarmCapInfoResponse))]
    [JsonSerializable(typeof(MeteoalarmCapAreaResponse))]
    [JsonSerializable(typeof(List<MeteoalarmAlertResponse>))]
    [JsonSerializable(typeof(List<MeteoalarmCapInfoResponse>))]
    [JsonSerializable(typeof(List<MeteoalarmCapAreaResponse>))]
    [JsonSerializable(typeof(NwsAlertsResponse))]
    [JsonSerializable(typeof(NwsAlertResponse))]
    [JsonSerializable(typeof(NwsAlertPropertiesResponse))]
    [JsonSerializable(typeof(NwsGeocodeResponse))]
    [JsonSerializable(typeof(List<NwsAlertResponse>))]
    [JsonSerializable(typeof(GdacsAlertsResponse))]
    [JsonSerializable(typeof(GdacsFeatureResponse))]
    [JsonSerializable(typeof(GdacsEventResponse))]
    [JsonSerializable(typeof(GdacsGeometryResponse))]
    [JsonSerializable(typeof(List<GdacsFeatureResponse>))]
    [JsonSerializable(typeof(EnvironmentCanadaAlertsResponse))]
    [JsonSerializable(typeof(EnvironmentCanadaFeatureResponse))]
    [JsonSerializable(typeof(EnvironmentCanadaAlertPropertiesResponse))]
    [JsonSerializable(typeof(List<EnvironmentCanadaFeatureResponse>))]
    [JsonSerializable(typeof(BomAlertsResponse))]
    [JsonSerializable(typeof(BomWarningResponse))]
    [JsonSerializable(typeof(List<BomWarningResponse>))]
    [JsonSerializable(typeof(EmscAlertsResponse))]
    [JsonSerializable(typeof(EmscFeatureResponse))]
    [JsonSerializable(typeof(EmscEventResponse))]
    [JsonSerializable(typeof(EmscGeometryResponse))]
    [JsonSerializable(typeof(List<EmscFeatureResponse>))]
    [JsonSerializable(typeof(DwdAlertsResponse))]
    [JsonSerializable(typeof(DwdWarningResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class WeatherAlertJsonContext : JsonSerializerContext
    {
    }
}
