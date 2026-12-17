using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.OpenMeteo.CurrentAirQuality;
using Xcalibur.Weather.Models.Services.OpenMeteo.CurrentWeather;
using Xcalibur.Weather.Models.Services.OpenMeteo.DailyWeather;
using Xcalibur.Weather.Models.Services.OpenMeteo.HourlyAirQuality;
using Xcalibur.Weather.Models.Services.OpenMeteo.HourlyWeather;
using Xcalibur.Weather.Models.Services.OpenMeteo.ShortTermForecast;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Weather
{
    /// <summary>
    /// Service to interact with the Open‑Meteo weather API.
    /// </summary>
    public class OpenMeteoService : ApiServiceBase
    {
        /// <inheritdoc />
        protected override string ServiceName => "Open-Meteo";

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.OpenMeteo.TestForecastUrl;

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the <see cref="OpenMeteoService"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="logger">The logger.</param>
        public OpenMeteoService(HttpClient httpClient, ILogger logger)
            : base(httpClient, logger)
        {
        }

        #endregion

        #region Methods

        #region Test API

        /// <summary>
        /// Tests the Open-Meteo forecast endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestForecastApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.OpenMeteo.TestForecastUrl, "Open-Meteo forecast", token);

        /// <summary>
        /// Tests the Open-Meteo air quality endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint responds successfully; otherwise <c>false</c>.</returns>
        public async Task<bool> TestAqiApi(CancellationToken token = default) =>
            await TestEndpointAsync(ServiceUrls.OpenMeteo.TestAqiUrl, "Open-Meteo air quality", token);

        #endregion

        #region Current Forecast

        /// <summary>
        /// Gets the current weather data asynchronously.
        /// Deserializes the Open‑Meteo root response and returns the nested `current` object.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="targetModel">An explicit target model. If one is not specified, the system determines the best default based on the location.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<CurrentWeatherResponse?> GetCurrentWeatherAsync(string latitude, string longitude, string targetModel = "", 
            CancellationToken token = default)
        {
            try
            {
                var model = !string.IsNullOrEmpty(targetModel) ? targetModel : GetBestCurrentWeatherModel(latitude, longitude);
                var url = string.Format(ServiceUrls.OpenMeteo.CurrentForecastUrl, latitude, longitude, model);

                Logger.LogDebug("Fetching current weather for ({Latitude}, {Longitude}) using model {Model}", latitude, longitude, model);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for current weather at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, OpenMeteoJsonContext.Default.CurrentWeatherResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching current weather for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Current weather request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize current weather response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching current weather for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        #endregion

        #region Short-Term Forecast

        /// <summary>
        /// Gets the short-term (15-minute) forecast asynchronously.
        /// Deserializes the Open‑Meteo root response and returns it.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="targetModel">An explicit target model. If one is not specified, the system determines the best default based on the location.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<ShortTermForecastResponse?> GetShortTermForecastAsync(string latitude, string longitude, string targetModel = "", 
            CancellationToken token = default)
        {
            try
            {
                var model = !string.IsNullOrEmpty(targetModel) ? targetModel : GetBestShortTermForecastModel(latitude, longitude);
                var url = string.Format(ServiceUrls.OpenMeteo.ShortTermForecastUrl, latitude, longitude, model);

                Logger.LogDebug("Fetching short-term forecast for ({Latitude}, {Longitude}) using model {Model}", latitude, longitude, model);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for short-term forecast at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, OpenMeteoJsonContext.Default.ShortTermForecastResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching short-term forecast for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Short-term forecast request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize short-term forecast response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching short-term forecast for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        #endregion

        #region Hourly Forecast

        /// <summary>
        /// Gets the hourly forecast for the next 48 hours asynchronously.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="targetModel">An explicit target model. If one is not specified, the system determines the best default based on the location.</param>
        /// <param name="token">The cancellation token.</param>
        /// <returns></returns>
        public async Task<HourlyWeatherResponse?> GetHourlyForecastAsync(string latitude, string longitude, int forecastDays = 1, int pastDays = 0, 
            string targetModel = "", CancellationToken token = default)
        {
            var model = !string.IsNullOrEmpty(targetModel) ? targetModel : GetBestHourlyForecastModel(latitude, longitude);
            return await GetHourlyForecastInternalAsync(model, latitude, longitude, forecastDays, pastDays,
                ServiceUrls.OpenMeteo.HourlyForecast48HoursUrl, "Hourly Forecast", token);
        }

        /// <summary>
        /// Gets the supplemental hourly forecast for the next 48 hours asynchronously.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<HourlyWeatherResponse?> GetHourlyForecastSupplementalAsync(string latitude, string longitude, int forecastDays = 1, 
            int pastDays = 0, CancellationToken token = default)
            => await GetHourlyForecastInternalAsync("best_match", latitude, longitude, forecastDays, pastDays,
                ServiceUrls.OpenMeteo.HourlyForecast48HoursSupplementalUrl, "Supplemental Hourly Forecast", token);

        /// <summary>
        /// Calls the Open‑Meteo hourly endpoint and deserializes the root response.
        /// </summary>
        /// <param name="model">The model.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="urlTemplate">The URL template.</param>
        /// <param name="title">The title.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        private async Task<HourlyWeatherResponse?> GetHourlyForecastInternalAsync(string model, string latitude, string longitude, 
            int forecastDays, int pastDays, string urlTemplate, string title, CancellationToken token = default)
        {
            try
            {
                var url = string.Format(urlTemplate, latitude, longitude, model, forecastDays, pastDays);
                Logger.LogDebug("Fetching {Title} for ({Latitude}, {Longitude}) using model {Model}", title, latitude, longitude, model);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for {Title} at ({Latitude}, {Longitude})",
                        response.StatusCode, title, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<HourlyWeatherResponse?>(stream, OpenMeteoJsonContext.Default.HourlyWeatherResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching {Title} for ({Latitude}, {Longitude})", title, latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "{Title} request timed out or was cancelled for ({Latitude}, {Longitude})", title, latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize {Title} response for ({Latitude}, {Longitude})", title, latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching {Title} for ({Latitude}, {Longitude})", title, latitude, longitude);
                return null;
            }
        }
        
        #endregion

        #region Daily Forecast

        /// <summary>
        /// Gets daily forecast for the given coordinates and number of days.
        /// Returns null on non-success HTTP response.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="targetModel">An explicit target model. If one is not specified, the system determines the best default based on the location.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<DailyWeatherResponse?> GetDailyForecastAsync(string latitude, string longitude, int forecastDays = 7, 
            int pastDays = 0, string targetModel = "", CancellationToken token = default)
        {
            var model = !string.IsNullOrEmpty(targetModel) ? targetModel : GetBestDailyForecastModel(latitude, longitude);
            return await GetDailyForecastInternalAsync(model, latitude, longitude, forecastDays, pastDays, ServiceUrls.OpenMeteo.DailyForecastUrl, token);

        }

        /// <summary>
        /// Gets the supplemental hourly forecast for the next 48 hours asynchronously.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<DailyWeatherResponse?> GetDailyForecastSupplementalAsync(string latitude, string longitude, 
            int forecastDays = 1, int pastDays = 0, CancellationToken token = default)
            => await GetDailyForecastInternalAsync("gfs_seamless", latitude, longitude, forecastDays, pastDays,
                ServiceUrls.OpenMeteo.DailyForecast48HoursSupplementalUrl, token);

        /// <summary>
        /// Gets the daily forecast for the given coordinates and number of days using a specific model.
        /// </summary>
        /// <param name="model">The model.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="urlTemplate">The URL template.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        private async Task<DailyWeatherResponse?> GetDailyForecastInternalAsync(string model, string latitude, string longitude, 
            int forecastDays, int pastDays, string urlTemplate, CancellationToken token = default)
        {
            try
            {
                var url = string.Format(urlTemplate, latitude, longitude, model, forecastDays, pastDays);
                Logger.LogDebug("Fetching {ForecastDays}-day forecast for ({Latitude}, {Longitude}) using model {Model}", forecastDays, latitude, longitude, model);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for daily forecast at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<DailyWeatherResponse?>(stream, OpenMeteoJsonContext.Default.DailyWeatherResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching daily forecast for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Daily forecast request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize daily forecast response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching daily forecast for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        #endregion

        #region Air Quality Forecast

        /// <summary>
        /// Gets the current air quality data asynchronously.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<CurrentAirQualityResponse?> GetCurrentAirQualityAsync(string latitude, string longitude, 
            CancellationToken token = default)
        {
            try
            {
                var url = string.Format(ServiceUrls.OpenMeteo.CurrentAqiUrl, latitude, longitude);
                Logger.LogDebug("Fetching air quality data for ({Latitude}, {Longitude})", latitude, longitude);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for air quality at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<CurrentAirQualityResponse?>(stream, OpenMeteoJsonContext.Default.CurrentAirQualityResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching air quality for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Air quality request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize air quality response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching air quality for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Gets the hourly air quality forecast data asynchronously.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="forecastDays">The forecast days.</param>
        /// <param name="pastDays">The past days.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<HourlyAirQualityResponse?> GetHourlyAirQualityAsync(string latitude, string longitude, int forecastDays = 1, int pastDays = 0, 
            CancellationToken token = default)
        {
            try
            {
                var url = string.Format(ServiceUrls.OpenMeteo.HourlyAqiUrl, latitude, longitude, forecastDays, pastDays);
                Logger.LogDebug("Fetching hourly air quality data for ({Latitude}, {Longitude}) with {ForecastDays} forecast days and {PastDays} past days", latitude, longitude, forecastDays, pastDays);

                // Create and send HTTP request
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status code
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenMeteo API returned {StatusCode} for hourly air quality at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Simple streaming deserialize
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<HourlyAirQualityResponse?>(stream, OpenMeteoJsonContext.Default.HourlyAirQualityResponse, token);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching hourly air quality for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Hourly air quality request timed out or was cancelled for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Failed to deserialize hourly air quality response for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching hourly air quality for ({Latitude}, {Longitude})", latitude, longitude);
                return null;
            }
        }

        #endregion

        #region Model Selection

        /// <summary>
        /// Determines the best Open-Meteo model for 15-minute forecasts based on location.
        /// Optimized for the immediate 15-60 minute period using the highest temporal
        /// resolution model available through Open-Meteo.
        /// </summary>
        /// <param name="latitude">The latitude as a string.</param>
        /// <param name="longitude">The longitude as a string.</param>
        /// <returns>The Open-Meteo model name to use for the API request.</returns>
        private static string GetBestShortTermForecastModel(string latitude, string longitude)
        {
            if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) || 
                !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
            {
                return "gfs_seamless";
            }

            return lat switch
            {
                // Continental United States
                // HRRR 15-minute data provides the highest temporal resolution
                // available through Open-Meteo for CONUS.
                >= 21.0 and <= 52.0 when lon is >= -130.0 and <= -60.0
                    => "ncep_hrrr_conus_15min",

                // Canada
                // HRDPS provides high-resolution short-range forecasts.
                >= 41.0 and <= 84.0 when lon is >= -141.0 and <= -52.0
                    => "gem_hrdps_continental",

                // United Kingdom
                // UKMO Seamless blends the 2 km UK deterministic model with the global model (~7 days).
                >= 49.0 and <= 61.0 when lon is >= -11.0 and <= 3.0
                    => "ukmo_seamless",

                // France
                // Météo-France AROME HD is the 1.3 km high-resolution model (~96 h).
                >= 41.0 and <= 52.0 when lon is >= -6.0 and <= 10.0
                    => "meteofrance_arome_france_hd",

                // Germany / Central Europe
                // ICON-D2 is the 2 km high-resolution model (~48 h).
                >= 45.0 and <= 56.0 when lon is >= 5.0 and <= 15.5
                    => "icon_d2",

                // Switzerland
                // MeteoSwiss ICON-CH1 is the 1 km convection-allowing model (~33 h).
                >= 45.5 and <= 47.9 when lon is >= 5.8 and <= 10.6
                    => "meteoswiss_icon_ch1",

                // Austria
                // GeoSphere AROME Austria is the 2.5 km high-resolution model (~60 h).
                >= 46.0 and <= 49.0 when lon is >= 9.5 and <= 17.5
                    => "geosphere_arome_austria",

                // Japan
                // JMA MSM is the 5 km Meso-Scale Model (~39 h).
                >= 20.0 and <= 50.0 when lon is >= 120.0 and <= 150.0
                    => "jma_msm",

                // Australia / New Zealand
                // ECMWF IFS 0.25° global deterministic model: reliable data for all three
                // endpoints where bom_access_global returns null-valued fields.
                >= -48.0 and <= -10.0 when lon is >= 110.0 and <= 180.0
                    => "ecmwf_ifs025",

                // Global fallback
                _ => "gfs_seamless"
            };
        }

        /// <summary>
        /// Determines the best Open-Meteo model for current weather data based on location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns></returns>
        private static string GetBestCurrentWeatherModel(string latitude, string longitude)
        {
            if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) || 
                !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
            {
                return "gfs_seamless";
            }

            return lat switch
            {
                // CONUS - HRRR is the 3 km high-resolution rapid refresh model (~48 h).
                >= 21.0 and <= 52.0 when lon is >= -130.0 and <= -60.0
                    => "ncep_hrrr_conus",

                // UK / Ireland
                // UKMO Seamless blends the 2 km UK deterministic model with the global model.
                >= 49.0 and <= 61.0 when lon is >= -11.0 and <= 3.0
                    => "ukmo_seamless",

                // France
                // Météo-France AROME HD is the 1.3 km high-resolution model (~96 h).
                >= 41.0 and <= 52.0 when lon is >= -6.0 and <= 10.0
                    => "meteofrance_arome_france_hd",

                // Central Europe
                // ICON-D2 is the 2 km high-resolution model (~48 h).
                >= 45.0 and <= 56.0 when lon is >= 5.0 and <= 15.5
                    => "icon_d2",

                // Canada
                // GEM HRDPS is the 2.5 km high-resolution deterministic model (~48 h).
                >= 41.0 and <= 84.0 when lon is >= -141.0 and <= -52.0
                    => "gem_hrdps_continental",

                // Japan
                // JMA MSM is the 5 km Meso-Scale Model (~39 h).
                >= 20.0 and <= 50.0 when lon is >= 120.0 and <= 150.0
                    => "jma_msm",

                // Australia / New Zealand
                // ECMWF IFS 0.25° global deterministic model: reliable data for all three
                // endpoints where bom_access_global returns null-valued fields.
                >= -48.0 and <= -10.0 when lon is >= 110.0 and <= 180.0
                    => "ecmwf_ifs025",

                _ => "gfs_seamless"
            };
        }

        /// <summary>
        /// Determines the best Open-Meteo model for current weather data based on location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns></returns>
        private static string GetBestHourlyForecastModel(string latitude, string longitude)
        {
            if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) || 
                !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
            {
                return "gfs_seamless";
            }

            return lat switch
            {
                // CONUS - NBM blends multiple models for full 7-day probabilistic guidance.
                >= 24.0 and <= 49.5 when lon is >= -125.0 and <= -66.0
                    => "ncep_nbm_conus",

                // UK / Ireland
                // UKMO Seamless blends the 2 km UK deterministic model with the global for 7-day range.
                >= 49.0 and <= 61.0 when lon is >= -11.0 and <= 3.0
                    => "ukmo_seamless",

                // France
                // Météo-France Seamless blends AROME + ARPEGE for full 7-day range.
                >= 41.0 and <= 52.0 when lon is >= -6.0 and <= 10.0
                    => "meteofrance_seamless",

                // Central Europe
                // ICON Seamless blends ICON-D2 + ICON-EU + ICON-Global for full 7-day range.
                >= 45.0 and <= 56.0 when lon is >= 5.0 and <= 15.5
                    => "icon_seamless",

                // Canada
                // GEM Seamless blends HRDPS + RDPS + GDPS for full 7-day range.
                >= 41.0 and <= 84.0 when lon is >= -141.0 and <= -52.0
                    => "gem_seamless",

                // Japan
                // JMA Seamless blends MSM + GSM for full 7-day range.
                >= 20.0 and <= 50.0 when lon is >= 120.0 and <= 150.0
                    => "jma_seamless",

                // Australia / New Zealand
                // ECMWF IFS 0.25° global deterministic model: reliable data for all three
                // endpoints where bom_access_global returns null-valued arrays.
                >= -48.0 and <= -10.0 when lon is >= 110.0 and <= 180.0
                    => "ecmwf_ifs025",

                _ => "gfs_seamless"
            };
        }

        /// <summary>
        /// Determines the best Open-Meteo model for daily forecasts based on location.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns></returns>
        private static string GetBestDailyForecastModel(string latitude, string longitude)
        {
            if (!double.TryParse(latitude, CultureInfo.InvariantCulture, out var lat) || 
                !double.TryParse(longitude, CultureInfo.InvariantCulture, out var lon))
            {
                return "gfs_seamless";
            }

            return lat switch
            {
                // CONUS - NBM blends multiple models for full 7-day probabilistic guidance.
                >= 24.0 and <= 49.5 when lon is >= -125.0 and <= -66.0
                    => "ncep_nbm_conus",

                // UK / Ireland
                // UKMO Seamless blends the 2 km UK deterministic model with the global for full range.
                >= 49.0 and <= 61.0 when lon is >= -11.0 and <= 3.0
                    => "ukmo_seamless",

                // France
                // Météo-France Seamless blends AROME + ARPEGE for full daily range.
                >= 41.0 and <= 52.0 when lon is >= -6.0 and <= 10.0
                    => "meteofrance_seamless",

                // Central Europe
                // ICON Seamless blends ICON-D2 + ICON-EU + ICON-Global for full daily range.
                >= 45.0 and <= 56.0 when lon is >= 5.0 and <= 15.5
                    => "icon_seamless",

                // Canada
                // Canada
                // GEM Seamless blends HRDPS + RDPS + GDPS for full daily range.
                >= 41.0 and <= 84.0 when lon is >= -141.0 and <= -52.0
                    => "gem_seamless",

                // Japan
                // JMA Seamless blends MSM + GSM for full daily range.
                >= 20.0 and <= 50.0 when lon is >= 120.0 and <= 150.0
                    => "jma_seamless",

                // Australia / New Zealand
                // BOM ACCESS Global is the 12 km global model (~7 days).
                >= -48.0 and <= -10.0 when lon is >= 110.0 and <= 180.0
                    => "bom_access_global",

                // Africa / Asia / South America - GFS is the best available global model.
                _ => "gfs_seamless"
            };
        }

        #endregion

        #endregion
    }

    /// <summary>
    /// JSON serialization context for CurrentWeatherResponse.
    /// </summary>
    /// <seealso cref="System.Text.Json.Serialization.JsonSerializerContext" />
    /// <seealso cref="System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver" />
    [JsonSerializable(typeof(CurrentWeatherResponse))]
    [JsonSerializable(typeof(HourlyWeatherResponse))]
    [JsonSerializable(typeof(DailyWeatherResponse))]
    [JsonSerializable(typeof(CurrentAirQualityResponse))]
    [JsonSerializable(typeof(HourlyAirQualityResponse))]
    [JsonSerializable(typeof(ShortTermForecastResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class OpenMeteoJsonContext : JsonSerializerContext { }
}