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

namespace Xcalibur.Weather.Services
{
    /// <summary>
    /// Service to interact with weather alert APIs (Meteoalarm + NWS + GDACS + Environment Canada + BOM Australia + EMSC + DWD).
    /// </summary>
    public class WeatherAlertService
    {
        #region Fields

        private readonly HttpClient _http;
        private readonly ILogger _logger;

        // Meteoalarm feeds API: country name identifies the national feed (e.g., "austria", "germany").
        private const string MeteoalarmUrl = "https://feeds.meteoalarm.org/api/v1/warnings/feeds-{0}";

        private const string NwsAlertsUrl = "https://api.weather.gov/alerts/active?point={0},{1}";

        // GDACS MAP endpoint requires the eventtype parameter; omitting it returns HTTP 400.
        private const string GdacsEventTypes = "EQ;TC;FL;VO;DR;WF";
        private const string GdacsUrl = "https://www.gdacs.org/gdacsapi/api/events/geteventlist/MAP?eventtype=" + GdacsEventTypes + "&lat={0}&lon={1}";

        // Environment Canada GeoMet WFS Current-Alerts layer; returns a GeoJSON FeatureCollection.
        // The optional CQL_FILTER parameter can narrow results by province_code client-side if needed.
        private const string EnvironmentCanadaUrl = "https://geo.weather.gc.ca/geomet?service=WFS&version=2.0.0&request=GetFeature&typeNames=Current-Alerts&outputFormat=application/json";

        // BOM v1 warnings endpoint returns all current Australian warnings; filter by state client-side.
        private const string BomAlertsUrl = "https://api.weather.bom.gov.au/v1/warnings";

        // EMSC: radius parameter is in degrees; conversion factor at the equator is 1 degree ≈ 111 km.
        private const double KmPerDegreeAtEquator = 111.0;
        private const int EmscDefaultRadiusKm = 500;
        private const int EmscEventLimit = 100;
        private const string EmscUrl = "https://www.seismicportal.eu/fdsnws/event/1/query?format=json&limit={2}&latitude={0}&longitude={1}&maxradius={3}";

        private const string DwdAlertsUrl = "https://www.dwd.de/DWD/warnungen/warnapp/json/warnings.json";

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
        public WeatherAlertService(HttpClient httpClient, ILogger logger)
        {
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets weather alerts from the Meteoalarm feeds API for a given country.
        /// </summary>
        /// <param name="countryName">The country name (e.g., "Austria", "United Kingdom"). Must match a known Meteoalarm feed.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="areaNames">The area names.</param>
        /// <returns>
        /// Meteoalarm response or null if the country is not supported or an error occurs.
        /// </returns>
        public async Task<MeteoalarmAlertsResponse?> GetMeteoalarmAlertsAsync(
            string countryName, CancellationToken cancellationToken = default, IReadOnlyCollection<string>? areaNames = null)
        {
            try
            {
                if (!MeteoalarmFeedSlugs.TryGetValue(countryName.Trim(), out var countrySlug))
                {
                    _logger.LogWarning("No Meteoalarm feed found for country: {CountryName}", countryName);
                    return null;
                }

                var url = string.Format(MeteoalarmUrl, countrySlug);
                _logger.LogDebug("Fetching Meteoalarm alerts for country: {CountryName}", countryName);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Meteoalarm API returned {StatusCode} for country: {CountryName}",
                        response.StatusCode, countryName);
                    return null;
                }

                // Deserialize the response stream into the Meteoalarm alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var meteoalarm = await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.MeteoalarmAlertsResponse, cancellationToken);

                // The feed covers the whole country; keep only warnings whose areas match the location names
                if (meteoalarm?.Warnings is not null && areaNames is { Count: > 0 })
                {
                    meteoalarm.Warnings = FilterMeteoalarmByArea(meteoalarm.Warnings, areaNames);
                }
                return meteoalarm;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP request failed while fetching Meteoalarm alerts for country: {CountryName}", countryName);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Meteoalarm request timed out or was cancelled for country: {CountryName}", countryName);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize Meteoalarm response for country: {CountryName}", countryName);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching Meteoalarm alerts for country: {CountryName}", countryName);
                return null;
            }
        }

        /// <summary>
        /// Gets weather alerts from NWS (National Weather Service) API.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>NWS alerts response or null on error.</returns>
        public async Task<NwsAlertsResponse?> GetNwsAlertsAsync(
            string latitude, string longitude, CancellationToken cancellationToken = default)
        {
            try
            {
                // Validate input parameters
                if (string.IsNullOrWhiteSpace(latitude) || string.IsNullOrWhiteSpace(longitude))
                {
                    _logger.LogWarning("Invalid coordinates provided for NWS alerts: ({Latitude}, {Longitude})", latitude, longitude);
                    return null;
                }

                // Construct the NWS API URL
                var url = string.Format(NwsAlertsUrl, latitude, longitude);
                _logger.LogDebug("Fetching NWS alerts for ({Latitude}, {Longitude})", latitude, longitude);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("NWS API returned {StatusCode} for ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Deserialize the response stream into the NWS alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.NwsAlertsResponse, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP request failed while fetching NWS alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "NWS request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize NWS response for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching NWS alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets weather alerts from GDACS (Global Disaster Alert and Coordination System) API.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>GDACS response or null on error.</returns>
        public async Task<GdacsAlertsResponse?> GetGdacsAlertsAsync(
            string latitude, string longitude, CancellationToken cancellationToken = default)
        {
            try
            {
                // Validate input parameters
                var url = string.Format(GdacsUrl, latitude, longitude);
                _logger.LogDebug("Fetching GDACS alerts for ({Latitude}, {Longitude})", latitude, longitude);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("GDACS API returned {StatusCode} for ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Deserialize the response stream into the GDACS alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.GdacsAlertsResponse, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP request failed while fetching GDACS alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "GDACS request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize GDACS response for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching GDACS alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets all current weather alerts from Environment Canada via the GeoMet WFS Current-Alerts layer.
        /// Returns a GeoJSON FeatureCollection; filter by <see cref="Xcalibur.Weather.Models.Services.WeatherAlert.EnvironmentCanada.EnvironmentCanadaAlertPropertiesResponse.ProvinceCode" /> client-side if required.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns>
        /// Environment Canada response or null on error.
        /// </returns>
        public async Task<EnvironmentCanadaAlertsResponse?> GetEnvironmentCanadaAlertsAsync(
            CancellationToken cancellationToken = default, string? latitude = null, string? longitude = null)
        {
            try
            {
                _logger.LogDebug("Fetching Environment Canada alerts from GeoMet Current-Alerts layer");

                // Restrict to alert polygons intersecting the location (EPSG:4326 axis order is lat,lon for WFS 2.0).
                var url = EnvironmentCanadaUrl;
                if (double.TryParse(latitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat) &&
                    double.TryParse(longitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lon))
                {
                    const double delta = 0.001;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    url += string.Create(inv, $"&bbox={lat - delta},{lon - delta},{lat + delta},{lon + delta},urn:ogc:def:crs:EPSG::4326");
                }

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Environment Canada GeoMet API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // Deserialize the GeoJSON FeatureCollection response
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.EnvironmentCanadaAlertsResponse, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP request failed while fetching Environment Canada alerts");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Environment Canada request timed out or was cancelled");
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize Environment Canada response");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching Environment Canada alerts");
                return null;
            }
        }

        /// <summary>
        /// Gets all current weather alerts from the Australian Bureau of Meteorology (BOM) v1 warnings API.
        /// Returns all national warnings; filter by <see cref="Xcalibur.Weather.Models.Services.WeatherAlert.Bom.BomWarningResponse.State" /> client-side if required.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="stateCode">The state code.</param>
        /// <returns>
        /// BOM alerts response or null on error.
        /// </returns>
        public async Task<BomAlertsResponse?> GetBomAlertsAsync(
            CancellationToken cancellationToken = default, string? stateCode = null)
        {
            try
            {
                _logger.LogDebug("Fetching BOM alerts from v1 warnings API");

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(BomAlertsUrl);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("BOM API returned {StatusCode}", response.StatusCode);
                    return null;
                }

                // Deserialize the response stream into the BOM alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var result = await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.BomAlertsResponse, cancellationToken);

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
                _logger.LogError(ex, "HTTP request failed while fetching BOM alerts");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "BOM request timed out or was cancelled");
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize BOM response");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching BOM alerts");
                return null;
            }
        }

        /// <summary>
        /// Gets earthquake alerts from EMSC (European-Mediterranean Seismological Centre) for a specific location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="radiusKm">The search radius in kilometers (default: 500).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>EMSC response or null if request fails.</returns>
        public async Task<EmscAlertsResponse?> GetEmscAlertsAsync(
            string latitude, string longitude, int radiusKm = EmscDefaultRadiusKm, CancellationToken cancellationToken = default)
        {
            _logger.LogDebug("Fetching EMSC earthquake alerts for ({Latitude}, {Longitude}) within {Radius}km",
                latitude, longitude, radiusKm);

            try
            {
                // EMSC API expects radius in degrees, not kilometers
                // Approximate conversion: 1 degree ≈ 111 km at the equator
                var radiusDegrees = radiusKm / KmPerDegreeAtEquator;

                // Construct the EMSC API URL
                var url = string.Format(EmscUrl, latitude, longitude,
                    EmscEventLimit,
                    radiusDegrees.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("EMSC API returned {StatusCode} for ({Latitude}, {Longitude}). Reason: {Reason}",
                        response.StatusCode, latitude, longitude, response.ReasonPhrase);
                    return null;
                }

                // Deserialize the response stream into the EMSC alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonSerializer.DeserializeAsync(stream,
                    WeatherAlertJsonContext.Default.EmscAlertsResponse, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP request failed while fetching EMSC alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "EMSC request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize EMSC response for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching EMSC alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets weather warnings from DWD (Deutscher Wetterdienst - German Weather Service) for a specific location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="stateShort">The state short.</param>
        /// <returns>
        /// DWD response or null if request fails.
        /// </returns>
        /// <remarks>
        /// Note: DWD API returns all warnings for Germany. Filtering by location should be done client-side using the provided coordinates.
        /// </remarks>
        public async Task<DwdAlertsResponse?> GetDwdAlertsAsync(
            string latitude, string longitude, CancellationToken cancellationToken = default, string? stateShort = null)
        {
            _logger.LogDebug("Fetching DWD weather warnings for ({Latitude}, {Longitude})",
                latitude, longitude);

            try
            {
                // DWD API does not support filtering by coordinates, so we fetch all warnings and filter client-side if needed.
                var response = await _http.GetAsync(DwdAlertsUrl, cancellationToken);
                response.EnsureSuccessStatusCode();

                // Deserialize the response content into the DWD alerts response model
                var json = await response.Content.ReadAsStringAsync(cancellationToken);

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
                _logger.LogError(ex, "Error fetching DWD alerts for ({Latitude}, {Longitude})",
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
