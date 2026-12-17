using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Extensions.V2;
using Xcalibur.Weather.Models.Services.Atmospore.Response;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Pollen
{
    /// <summary>
    /// Service to interact with the Atmospore pollen API.
    /// </summary>
    public class AtmosporeService : ApiServiceBase
    {
        private Dictionary<string, string> _headers = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="AtmosporeService" /> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="apiKey">The API key.</param>
        /// <param name="logger">The logger.</param>
        public AtmosporeService(HttpClient httpClient, string apiKey, ILogger<AtmosporeService> logger)
            : base(httpClient, logger, apiKey)
        {
            // Headers
            BuildHeaders();
        }

        /// <inheritdoc />
        protected override string ServiceName => "Atmospore";

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.Atmospore.TestAtmosporeUrl;

        /// <summary>
        /// The Atmospore API uses the x-api-key header for authentication, so the test request must include it.
        /// </summary>
        /// <param name="request">The test request.</param>
        protected override void ConfigureTestRequest(HttpRequestMessage request) => SetHeaders(request);

        /// <summary>
        /// Gets the pollen forecast for the specified coordinates and date.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="date">The forecast date (yyyy-MM-dd). Defaults to today if null or empty.</param>
        /// <param name="forecastDays">The number of forecast days.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<PollenResponse?> GetAsync(string latitude, string longitude,
            string? date = null, int forecastDays = 1, CancellationToken token = default)
        {
            try
            {
                // Validate input parameters
                var dt = string.IsNullOrWhiteSpace(date)
                    ? DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : date;

                // Construct the API URL with query parameters
                var url = string.Format(ServiceUrls.Atmospore.ForecastUrl, longitude, latitude, dt, forecastDays);
                Logger.LogDebug("Fetching Atmospore pollen forecast for ({Latitude}, {Longitude}) on {Date}", latitude, longitude, dt);

                // The Atmospore API uses the x-api-key header for authentication, so we need to include that in our request
                using var request = ServiceHelper.CreateRequest(url);
                
                // Set headers for the request
                SetHeaders(request);

                // Call service
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status codes
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("Atmospore API returned {StatusCode} for forecast at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                // Read and deserialize the response stream
                await using var stream = await response.Content.ReadAsStreamAsync(token);

                try
                {
                    return await JsonSerializer.DeserializeAsync(stream,
                        AtmosporeJsonContext.Default.PollenResponse, token);
                }
                catch (JsonException ex)
                {
                    Logger.LogError(ex, "Failed to deserialize Atmospore pollen response for ({Latitude}, {Longitude})",
                        latitude, longitude);
                    return null;
                }
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching Atmospore pollen forecast for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Atmospore pollen forecast request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching Atmospore pollen forecast for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }

        /// <summary>
        /// Builds the headers.
        /// </summary>
        private void BuildHeaders()
        {
            _headers = new Dictionary<string, string>()
            {
                {"x-api-key", ApiKey ?? string.Empty},
                {"accept", "application/json"}
            };
        }

        /// <summary>
        /// Sets the headers.
        /// </summary>
        /// <param name="request">The request.</param>
        private void SetHeaders(HttpRequestMessage? request)
        {
            if (request == null) return;
            _headers.Apply(x => request.Headers.TryAddWithoutValidation(x.Key, x.Value));
        }
    }

    [JsonSerializable(typeof(PollenResponse))]
    [JsonSerializable(typeof(PollenMetaResponse))]
    [JsonSerializable(typeof(PollenLocationResponse))]
    [JsonSerializable(typeof(PollenEntryResponse))]
    [JsonSerializable(typeof(List<PollenEntryResponse>))]
    [JsonSerializable(typeof(PollenSpeciesEntryResponse))]
    [JsonSerializable(typeof(Dictionary<string, PollenSpeciesEntryResponse>))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class AtmosporeJsonContext : JsonSerializerContext
    {
    }
}
