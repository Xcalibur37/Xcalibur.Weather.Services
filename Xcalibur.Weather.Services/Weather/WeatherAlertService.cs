using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.Observations.Nws;
using Xcalibur.Weather.Models.Services.WeatherAlert.Bom;
using Xcalibur.Weather.Models.Services.WeatherAlert.Dwd;
using Xcalibur.Weather.Models.Services.WeatherAlert.Emsc;
using Xcalibur.Weather.Models.Services.WeatherAlert.EnvironmentCanada;
using Xcalibur.Weather.Models.Services.WeatherAlert.Gdacs;
using Xcalibur.Weather.Models.Services.WeatherAlert.Meteoalarm;
using Xcalibur.Weather.Models.Services.WeatherAlert.Nws;
using Xcalibur.Weather.Services.Base;
using Xcalibur.Weather.Services.Weather.Bom;
using Xcalibur.Weather.Services.Weather.Dwd;
using Xcalibur.Weather.Services.Weather.Geo;
using Xcalibur.Weather.Services.Weather.Meteoalarm;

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
        private static readonly TimeSpan EmscAlertWindow = TimeSpan.FromHours(24);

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

        /// <summary>
        /// Maps ISO 3166-1 alpha-2 country codes to the English names used by <see cref="MeteoalarmFeedSlugs"/>.
        /// </summary>
        private static readonly Dictionary<string, string> MeteoalarmCountryCodes =
            new(StringComparer.OrdinalIgnoreCase)
            {
                { "AD", "Andorra" }, { "AT", "Austria" }, { "BA", "Bosnia and Herzegovina" }, { "BE", "Belgium" },
                { "BG", "Bulgaria" }, { "CH", "Switzerland" }, { "CY", "Cyprus" }, { "CZ", "Czech Republic" },
                { "DE", "Germany" }, { "DK", "Denmark" }, { "EE", "Estonia" }, { "ES", "Spain" },
                { "FI", "Finland" }, { "FR", "France" }, { "GB", "United Kingdom" }, { "GR", "Greece" },
                { "HR", "Croatia" }, { "HU", "Hungary" }, { "IE", "Ireland" }, { "IL", "Israel" },
                { "IS", "Iceland" }, { "IT", "Italy" }, { "LT", "Lithuania" }, { "LU", "Luxembourg" },
                { "LV", "Latvia" }, { "MD", "Moldova" }, { "ME", "Montenegro" }, { "MK", "North Macedonia" },
                { "MT", "Malta" }, { "NL", "Netherlands" }, { "NO", "Norway" }, { "PL", "Poland" },
                { "PT", "Portugal" }, { "RO", "Romania" }, { "RS", "Serbia" }, { "SE", "Sweden" },
                { "SI", "Slovenia" }, { "SK", "Slovakia" }, { "UA", "Ukraine" },
            };

        private const int BomMaxParallelDownloads = 4;
        private static readonly TimeSpan MeteoalarmTimeout = TimeSpan.FromSeconds(30);
        private const string MeteoalarmFeedHost = "https://feeds.meteoalarm.org/";

        // Countries whose JSON feed is too large to download in time
        private static readonly HashSet<string> MeteoalarmAtomSlugs = ["netherlands"];

        // Warning products (e.g., "IDN21013.cap.xml"); the letter after "ID" identifies the state
        private static readonly Regex BomWarningFile = new(@"^(ID([DNQSTVW])\d{5})\.cap\.xml$");

        private static readonly Dictionary<char, string> BomProductStates = new()
        {
            { 'D', "NT" }, { 'N', "NSW" }, { 'Q', "QLD" }, { 'S', "SA" }, { 'T', "TAS" }, { 'V', "VIC" }, { 'W', "WA" },
        };

        private readonly IBomFileSource _bomFiles;
        private readonly IBomBoundarySource _bomBoundaries;

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the <see cref="WeatherAlertService"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="logger">The logger.</param>
        /// <param name="bomFiles">The BOM file source; defaults to BOM's anonymous FTP service.</param>
        /// <param name="bomBoundaries">The BOM area boundaries; downloaded from BOM and cached on disk when omitted.</param>
        public WeatherAlertService(HttpClient httpClient, ILogger logger, IBomFileSource? bomFiles = null,
            IBomBoundarySource? bomBoundaries = null) : base(httpClient, logger)
        {
            _bomFiles = bomFiles ?? new BomFtpFileSource();
            _bomBoundaries = bomBoundaries ?? new BomBoundaryCache();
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
        /// Tests the BOM warnings FTP service.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the product directory can be listed; otherwise <c>false</c>.</returns>
        public async Task<bool> TestBomAlertsApi(CancellationToken token = default)
        {
            try
            {
                return (await _bomFiles.ListFilesAsync(token)).Count > 0;
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "BOM alerts test failed");
                return false;
            }
        }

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
        /// Determines whether there is a Meteoalarm feed for the country.
        /// </summary>
        /// <param name="countryName">The English country name or ISO 3166-1 alpha-2 code.</param>
        /// <returns><c>true</c> if a feed exists; otherwise <c>false</c>.</returns>
        public static bool IsMeteoalarmCountrySupported(string countryName) =>
            TryGetMeteoalarmFeedSlug(countryName, out _);

        private static bool TryGetMeteoalarmFeedSlug(string countryName, out string slug)
        {
            var name = countryName.Trim();
            if (MeteoalarmCountryCodes.TryGetValue(name, out var englishName)) name = englishName;
            return MeteoalarmFeedSlugs.TryGetValue(name, out slug!);
        }

        /// <summary>
        /// Gets weather alerts from the Meteoalarm feeds API for a given country.
        /// </summary>
        /// <param name="countryName">The English country name or ISO code (e.g., "Austria", "GB"). Must match a known Meteoalarm feed.</param>
        /// <param name="token">The token.</param>
        /// <param name="areaNames">The area names.</param>
        /// <param name="location">The coordinates; areas whose outline contains them also match.</param>
        /// <param name="areaFilter">Excludes areas (by description) before matching.</param>
        /// <returns>
        /// Meteoalarm response or null if the country is not supported or an error occurs.
        /// </returns>
        public async Task<MeteoalarmAlertsResponse?> GetMeteoalarmAlertsAsync(
            string countryName, CancellationToken token = default, IReadOnlyCollection<string>? areaNames = null,
            (double Latitude, double Longitude)? location = null, Func<string, bool>? areaFilter = null)
        {
            try
            {
                if (!TryGetMeteoalarmFeedSlug(countryName, out var countrySlug))
                {
                    Logger.LogWarning("No Meteoalarm feed found for country: {CountryName}", countryName);
                    return null;
                }

                var isAtom = MeteoalarmAtomSlugs.Contains(countrySlug);
                var url = string.Format(
                    isAtom ? ServiceUrls.WeatherAlerts.MeteoalarmAtomUrl : ServiceUrls.WeatherAlerts.MeteoalarmUrl, countrySlug);
                Logger.LogDebug("Fetching Meteoalarm alerts for country: {CountryName}", countryName);

                // Some country feeds are very large; give up before callers time out and lose the other sources
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(MeteoalarmTimeout);

                // Create and send the HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("Meteoalarm API returned {StatusCode} for country: {CountryName}", response.StatusCode, countryName);
                    return null;
                }

                // Deserialize the response stream into the Meteoalarm alerts response model
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                var capUrls = new Dictionary<MeteoalarmAlertResponse, string>();
                MeteoalarmAlertsResponse? meteoalarm;
                if (isAtom)
                {
                    var feed = await XDocument.LoadAsync(stream, LoadOptions.None, timeout.Token);
                    if (feed.Root?.Name.LocalName != "feed") return null;

                    var entries = MeteoalarmXml.ParseFeed(feed);
                    foreach (var (warning, capUrl) in entries)
                    {
                        if (capUrl is not null) capUrls[warning] = capUrl;
                    }
                    meteoalarm = new MeteoalarmAlertsResponse { Warnings = entries.Select(e => e.Warning).ToList() };
                }
                else
                {
                    meteoalarm = await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.MeteoalarmAlertsResponse, timeout.Token);
                }

                // Green entries state that there is no hazard
                meteoalarm?.Warnings?.RemoveAll(IsMeteoalarmGreen);

                if (meteoalarm?.Warnings is not null && areaFilter is not null)
                {
                    meteoalarm.Warnings = ExcludeMeteoalarmAreas(meteoalarm.Warnings, areaFilter);
                }

                // The feed covers the whole country; keep only warnings whose areas match the location
                if (meteoalarm?.Warnings is not null && areaNames is { Count: > 0 })
                {
                    meteoalarm.Warnings = FilterMeteoalarmByArea(meteoalarm.Warnings, areaNames, location);
                }

                // The Atom feed is only a summary; fetch the full text of the warnings that apply
                if (meteoalarm?.Warnings is not null && capUrls.Count > 0)
                {
                    await Task.WhenAll(meteoalarm.Warnings.Select(w =>
                        AddMeteoalarmDetailsAsync(w, capUrls.GetValueOrDefault(w), timeout.Token, token)));
                }
                return meteoalarm;
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching Meteoalarm alerts for country: {CountryName}", countryName);
                return null;
            }
            catch (OperationCanceledException ex)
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
        /// Gets NWS alerts for a point, plus alerts elsewhere in its county and forecast zone. The latter are
        /// flagged with <see cref="NwsAlertResponse.IsElsewhereInCounty"/>. Storm-based warnings (e.g., river floods)
        /// only match a point query when their polygon contains the point, so the zone query is needed to see them.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// NWS alerts response (empty when the point is outside NWS coverage), or null when a failed request
        /// would otherwise make the result look like there are no alerts.
        /// </returns>
        public async Task<NwsAlertsResponse?> GetNwsAlertsWithCountyAsync(
            string latitude, string longitude, CancellationToken token = default)
        {
            var pointTask = GetNwsAlertsAsync(latitude, longitude, token);
            var zonesTask = GetNwsZonesAsync(latitude, longitude, token);
            await Task.WhenAll(pointTask, zonesTask);
            var point = await pointTask;
            var zones = await zonesTask;

            if (zones is { Length: 0 }) return point ?? new NwsAlertsResponse { Features = [] };
            if (point is null) return null;

            var area = zones is null ? null : await GetNwsZoneAlertsAsync(zones, token);
            if (area is null) return point.Features is { Count: > 0 } ? point : null;

            var atPoint = point.Features ?? [];
            var knownIds = atPoint.Select(f => f.Properties?.Id ?? f.Id).ToHashSet();
            var elsewhere = (area.Features ?? []).Where(f => knownIds.Add(f.Properties?.Id ?? f.Id)).ToList();
            elsewhere.ForEach(f => f.IsElsewhereInCounty = true);

            point.Features = [.. atPoint, .. elsewhere];
            return point;
        }

        /// <summary>
        /// Resolves the NWS county and forecast zone codes for a point.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns>The zone codes, an empty array when NWS does not cover the point, or null on error.</returns>
        private async Task<string[]?> GetNwsZonesAsync(string latitude, string longitude, CancellationToken token)
        {
            if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
            {
                return null;
            }

            try
            {
                // The points API redirects requests with more than four decimal places
                var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.NwsObservation.PointsUrl,
                    Math.Round(lat, 4), Math.Round(lon, 4));

                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                if (response.StatusCode == HttpStatusCode.NotFound) return [];
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("NWS points API returned {StatusCode} for ({Latitude}, {Longitude})", response.StatusCode, latitude, longitude);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var points = await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.NwsPointsResponse, token);

                // Zone URLs end in the zone code, e.g. ".../zones/county/WVC037"
                return new[] { points?.Properties?.County, points?.Properties?.ForecastZone }
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Select(u => u![(u!.LastIndexOf('/') + 1)..])
                    .ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Error resolving NWS zones for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets the active NWS alerts for the given zone codes.
        /// </summary>
        /// <param name="zones">The county and forecast zone codes.</param>
        /// <param name="token">The token.</param>
        /// <returns>NWS alerts response or null on error.</returns>
        private async Task<NwsAlertsResponse?> GetNwsZoneAlertsAsync(string[] zones, CancellationToken token)
        {
            var zoneList = string.Join(',', zones);
            try
            {
                using var request = ServiceHelper.CreateRequest(string.Format(ServiceUrls.WeatherAlerts.NwsZoneAlertsUrl, zoneList));
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("NWS API returned {StatusCode} for zones {Zones}", response.StatusCode, zoneList);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.NwsAlertsResponse, token);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Error fetching NWS alerts for zones {Zones}", zoneList);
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
        /// Gets the current warnings from the Australian Bureau of Meteorology (BOM).
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="stateCode">The state/territory code (e.g., "nsw"); all states when omitted.</param>
        /// <param name="latitude">The latitude; with a longitude, only warnings covering that point are returned.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns>
        /// BOM alerts response or null on error.
        /// </returns>
        public async Task<BomAlertsResponse?> GetBomAlertsAsync(CancellationToken token = default, string? stateCode = null,
            string? latitude = null, string? longitude = null)
        {
            try
            {
                Logger.LogDebug("Fetching BOM warnings for {State}", stateCode ?? "all states");

                var state = string.IsNullOrWhiteSpace(stateCode) ? null : stateCode.Trim().ToUpperInvariant();
                // The ACT is covered by the New South Wales products
                var productState = state == "ACT" ? "NSW" : state;

                var hasPoint = double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) &
                               double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon);

                // A state code derived from coordinates alone is approximate; the district boundaries are not
                var located = hasPoint
                    ? await BomAreaFilter.FindStatesAsync(lat, lon, _bomBoundaries, Logger, token)
                    : [];
                var states = located.Count > 0 ? located : productState is null ? [] : new HashSet<string> { productState };

                var products = (await _bomFiles.ListFilesAsync(token))
                    .Select(file => (File: file, Match: BomWarningFile.Match(file)))
                    .Where(p => p.Match.Success)
                    .Select(p => (p.File, ProductId: p.Match.Groups[1].Value, State: BomProductStates[p.Match.Groups[2].Value[0]]))
                    .Where(p => states.Count == 0 || states.Contains(p.State))
                    .ToList();

                using var throttle = new SemaphoreSlim(BomMaxParallelDownloads);
                var results = await Task.WhenAll(products.Select(async product =>
                {
                    await throttle.WaitAsync(token);
                    try
                    {
                        await using var content = await _bomFiles.DownloadAsync(product.File, token);
                        var warningState = located.Count > 0 ? product.State : state ?? product.State;
                        return await BomCapParser.ParseAsync(content, product.ProductId, warningState, token);
                    }
                    catch (Exception ex) when (ex is WebException or IOException or XmlException)
                    {
                        Logger.LogWarning(ex, "Failed to read BOM warning {File}", product.File);
                        return null;
                    }
                    finally
                    {
                        throttle.Release();
                    }
                }));

                // Every download failing is an outage, not an absence of warnings
                if (results.Length > 0 && results.All(r => r is null)) return null;

                var warnings = results.SelectMany(r => r ?? []).ToList();
                if (hasPoint)
                {
                    warnings = await BomAreaFilter.FilterAsync(warnings.Select(w => (w, w.State!)).ToList(),
                        lat, lon, states, _bomBoundaries, Logger, token);
                }

                return new BomAlertsResponse { Data = warnings };
            }
            catch (OperationCanceledException ex)
            {
                Logger.LogWarning(ex, "BOM request timed out or was cancelled");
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

                // Construct the EMSC API URL, limited to recent events because older quakes are no longer alerts
                var url = string.Format(ServiceUrls.WeatherAlerts.EmscUrl, latitude, longitude,
                    EmscEventLimit,
                    radiusDegrees.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                var since = DateTime.UtcNow - EmscAlertWindow;
                url += $"&start={since.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}";
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("EMSC API returned {StatusCode} for ({Latitude}, {Longitude}). Reason: {Reason}",
                        response.StatusCode, latitude, longitude, response.ReasonPhrase);
                    return null;
                }

                // EMSC answers 204 with no body when nothing matches
                if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                {
                    return new EmscAlertsResponse { Features = [] };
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
        /// Gets the DWD (Deutscher Wetterdienst - German Weather Service) warnings in effect at a location.
        /// Texts follow <see cref="CultureInfo.CurrentUICulture"/>: German, Spanish or French, otherwise English.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <param name="stateShort">Ignored: only warnings for the exact point are returned. Kept for backward compatibility.</param>
        /// <returns>
        /// DWD response, empty when no warnings cover the location (or it is outside Germany), or null if the request fails.
        /// </returns>
        public async Task<DwdAlertsResponse?> GetDwdAlertsAsync(
            string latitude, string longitude, CancellationToken token = default, string? stateShort = null)
        {
            Logger.LogDebug("Fetching DWD weather warnings for ({Latitude}, {Longitude})",
                latitude, longitude);

            try
            {
                // The coordinates become part of the query filter, so only numbers are accepted
                if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
                {
                    Logger.LogWarning("Invalid coordinates provided for DWD alerts: ({Latitude}, {Longitude})", latitude, longitude);
                    return null;
                }

                var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.WeatherAlerts.DwdAlertsUrl, lat, lon);
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, token);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(token);
                var result = await JsonSerializer.DeserializeAsync(stream, WeatherAlertJsonContext.Default.DwdWfsResponse, token);
                if (result?.Features is null) return null;

                var texts = await GetDwdAlertTextsAsync(result.Features, token);
                return MapDwdFeatures(result.Features, texts);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error fetching DWD alerts for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets the warning texts in the user's language. DWD's map layer is German only, so the German texts
        /// are kept for German users and whenever a translation cannot be retrieved.
        /// </summary>
        /// <param name="features">The features.</param>
        /// <param name="token">The token.</param>
        /// <returns>The translated texts by identifier key.</returns>
        private async Task<Dictionary<string, MeteoalarmCapInfoResponse>> GetDwdAlertTextsAsync(
            IEnumerable<DwdWfsFeature> features, CancellationToken token)
        {
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
            {
                "de" => null,
                "es" => "ES",
                "fr" => "FR",
                _ => "EN"
            };
            var keys = features
                .Select(f => f.Properties?.Identifier)
                .OfType<string>()
                .Select(DwdAlertTexts.GetKey)
                .ToHashSet();
            if (language is null || keys.Count == 0) return [];

            try
            {
                var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.WeatherAlerts.DwdAlertTextsUrl, language);
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, token);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await DwdAlertTexts.ReadAsync(stream, keys, token);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Could not get the {Language} DWD warning texts, keeping the German ones", language);
                return [];
            }
        }

        /// <summary>
        /// Maps DWD features to warnings and pre-warnings keyed by warning cell.
        /// </summary>
        /// <param name="features">The features.</param>
        /// <param name="texts">The translated texts by identifier key.</param>
        /// <returns>The DWD response.</returns>
        private static DwdAlertsResponse MapDwdFeatures(
            IEnumerable<DwdWfsFeature> features, IReadOnlyDictionary<string, MeteoalarmCapInfoResponse> texts)
        {
            var warnings = new Dictionary<string, List<DwdWarningResponse>>();
            var preWarnings = new Dictionary<string, List<DwdWarningResponse>>();
            foreach (var p in features.Select(f => f.Properties).OfType<DwdWfsProperties>())
            {
                if (p.Status is not (null or "Actual") || p.MsgType == "Cancel") continue;

                var target = p.Event?.StartsWith("VORABINFORMATION", StringComparison.OrdinalIgnoreCase) == true
                    ? preWarnings
                    : warnings;
                var cell = p.WarnCellId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                if (!target.TryGetValue(cell, out var list)) target[cell] = list = [];

                var text = p.Identifier is null ? null : texts.GetValueOrDefault(DwdAlertTexts.GetKey(p.Identifier));

                list.Add(new DwdWarningResponse
                {
                    Event = text?.Event ?? p.Event,
                    Headline = text?.Headline ?? p.Headline,
                    Description = text?.Description ?? p.Description,
                    Instruction = text?.Instruction ?? p.Instruction,
                    Level = p.Severity switch
                    {
                        "Minor" => 1,
                        "Moderate" => 2,
                        "Severe" => 3,
                        "Extreme" => 4,
                        _ => null
                    },
                    Start = p.Onset?.ToUnixTimeMilliseconds(),
                    End = p.Expires?.ToUnixTimeMilliseconds(),
                    RegionName = p.AreaDesc ?? p.Name
                });
            }
            return new DwdAlertsResponse { Warnings = warnings, VorabInformation = preWarnings };
        }

        /// <summary>
        /// Replaces an Atom summary with the info blocks of its CAP document; the summary is kept if that fails.
        /// </summary>
        /// <param name="warning">The warning.</param>
        /// <param name="capUrl">The CAP document URL.</param>
        /// <param name="timeout">The token limiting the whole Meteoalarm request.</param>
        /// <param name="token">The caller's token.</param>
        private async Task AddMeteoalarmDetailsAsync(
            MeteoalarmAlertResponse warning, string? capUrl, CancellationToken timeout, CancellationToken token)
        {
            if (capUrl?.StartsWith(MeteoalarmFeedHost, StringComparison.Ordinal) != true) return;

            try
            {
                using var request = ServiceHelper.CreateRequest(capUrl);
                using var response = await Http.SendAsync(request, timeout);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(timeout);
                var info = MeteoalarmXml.ParseCap(await XDocument.LoadAsync(stream, LoadOptions.None, timeout));
                if (info.Count == 0) return;

                // Keep the area of the feed entry; it is the one that matched the location
                var area = warning.Alert!.Info![0].Area;
                info.ForEach(i => i.Area = area);
                warning.Alert.Info = info;
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Logger.LogWarning(ex, "Could not fetch Meteoalarm warning details from {Url}", capUrl);
            }
        }

        private static bool IsMeteoalarmGreen(MeteoalarmAlertResponse warning) =>
            warning.Alert?.Info?.Any(info => info.Parameter?.Any(p =>
                p.ValueName == "awareness_level" && p.Value?.StartsWith("1;", StringComparison.Ordinal) == true) == true) == true;

        /// <summary>
        /// Removes the areas the filter rejects, and the warnings that have no area left.
        /// </summary>
        /// <param name="warnings">The warnings.</param>
        /// <param name="areaFilter">The area filter.</param>
        /// <returns>The remaining warnings.</returns>
        private static List<MeteoalarmAlertResponse> ExcludeMeteoalarmAreas(
            List<MeteoalarmAlertResponse> warnings, Func<string, bool> areaFilter)
        {
            foreach (var info in warnings.SelectMany(w => w.Alert?.Info ?? []))
            {
                info.Area = info.Area?.Where(a => areaFilter(a.AreaDesc ?? string.Empty)).ToList();
            }
            return warnings.Where(w => w.Alert?.Info?.Any(info => info.Area?.Count > 0) == true).ToList();
        }

        private static bool AreaContains(MeteoalarmCapAreaResponse area, (double Latitude, double Longitude) location) =>
            area.Polygon?.Any(outline => PolygonGeometry.Contains(
                [ParseOutline(outline)], location.Latitude, location.Longitude)) == true;

        private static (double, double)[] ParseOutline(string outline) =>
            outline.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(point => point.Split(','))
                .Where(parts => parts.Length == 2)
                .Select(parts => (
                    Valid: double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) &
                           double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude),
                    Latitude: latitude, Longitude: longitude))
                .Where(point => point.Valid)
                .Select(point => (point.Latitude, point.Longitude))
                .ToArray();

        /// <summary>
        /// Filters Meteoalarm warnings to those with an area description matching any of the given location names,
        /// or an area outline containing the location. Name matching is case- and diacritic-insensitive and uses
        /// whole-word "contains" in either direction. Matching areas are moved to the front of each info block.
        /// </summary>
        /// <param name="warnings">The warnings.</param>
        /// <param name="areaNames">The area names.</param>
        /// <param name="location">The coordinates.</param>
        /// <returns>The matching warnings.</returns>
        private static List<MeteoalarmAlertResponse> FilterMeteoalarmByArea(
            List<MeteoalarmAlertResponse> warnings, IReadOnlyCollection<string> areaNames,
            (double Latitude, double Longitude)? location)
        {
            var names = areaNames
                .Select(NormalizeAreaName)
                .Where(n => n.Length > 0)
                .Distinct()
                .ToList();
            if (names.Count == 0) return warnings;

            bool IsMatch(MeteoalarmCapAreaResponse area)
            {
                var desc = NormalizeAreaName(area.AreaDesc);
                return (desc.Length > 0 && names.Any(n => desc.Contains(n) || n.Contains(desc))) ||
                       (location is { } point && AreaContains(area, point));
            }

            var matches = warnings
                .Where(w => w.Alert?.Info?.Any(info => info.Area?.Any(IsMatch) == true) == true)
                .ToList();

            // Warnings can span many districts; list the user's first so it is the one displayed
            foreach (var info in matches.SelectMany(w => w.Alert!.Info!))
            {
                info.Area = info.Area?.OrderByDescending(IsMatch).ToList();
            }
            return matches;
        }

        /// <summary>
        /// Normalizes a place name to space-delimited words (lower-case, no diacritics) so that
        /// "contains" only matches whole words.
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
                    sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
                }
            }

            var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 0 ? string.Empty : $" {string.Join(' ', words)} ";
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
    [JsonSerializable(typeof(MeteoalarmCapParameterResponse))]
    [JsonSerializable(typeof(List<MeteoalarmAlertResponse>))]
    [JsonSerializable(typeof(List<MeteoalarmCapInfoResponse>))]
    [JsonSerializable(typeof(List<MeteoalarmCapAreaResponse>))]
    [JsonSerializable(typeof(NwsPointsResponse))]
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
    [JsonSerializable(typeof(EmscAlertsResponse))]
    [JsonSerializable(typeof(EmscFeatureResponse))]
    [JsonSerializable(typeof(EmscEventResponse))]
    [JsonSerializable(typeof(EmscGeometryResponse))]
    [JsonSerializable(typeof(List<EmscFeatureResponse>))]
    [JsonSerializable(typeof(DwdWfsResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class WeatherAlertJsonContext : JsonSerializerContext
    {
    }
}
