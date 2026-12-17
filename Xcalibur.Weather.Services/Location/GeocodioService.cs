using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.Geocodio.Response;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Location
{
    /// <summary>
    /// Service to interact with the Geocodio Geocoding API.
    /// </summary>
    public class GeocodioService : ApiServiceBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="GeocodioService" /> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="token">The token.</param>
        /// <param name="logger">The logger.</param>
        public GeocodioService(HttpClient httpClient, string token, ILogger logger)
            : base(httpClient, logger, token)
        {
        }

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.Geocodio.TestGeocodioUrl;

        /// <inheritdoc />
        protected override string KeyedTestUrl => ServiceUrls.Geocodio.TestGeocodioUrl;

        /// <inheritdoc />
        protected override bool IsAuthenticationFailure(HttpStatusCode statusCode) =>
            statusCode == HttpStatusCode.Forbidden;

        /// <summary>
        /// Gets the locations asynchronous.
        /// </summary>
        /// <param name="query">The query.</param>
        /// <param name="country">The country.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<GeocodioResponse?> GetAsync(string query, string country, CancellationToken token = default)
        {
            try
            {
                var url = string.Format(ServiceUrls.Geocodio.GeocodioUrl, ApiKey, query, country);
                Logger.LogDebug("Fetching location data for query: '{Query}' in country: '{Country}'", query, country);

                // Create the request and send it
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check for non-success status codes (e.g., 400 Bad Request, 404 Not Found)
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("Geocodio API returned {StatusCode} for query: '{Query}' in country: '{Country}'",
                        response.StatusCode, query, country);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);

                // Simple streaming deserialize
                try
                {
                    return await JsonSerializer.DeserializeAsync(stream,
                        GeocodioJsonContext.Default.GeocodioResponse, token);
                }
                catch (JsonException ex)
                {
                    Logger.LogError(ex, "Failed to deserialize Geocodio response for query: '{Query}' in country: '{Country}'",
                        query, country);
                    return null;
                }
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching location data for query: '{Query}' in country: '{Country}'",
                    query, country);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Location data request timed out or was cancelled for query: '{Query}' in country: '{Country}'",
                    query, country);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching location data for query: '{Query}' in country: '{Country}'",
                    query, country);
                return null;
            }
        }
    }

    [JsonSerializable(typeof(GeocodioResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class GeocodioJsonContext : JsonSerializerContext
    {
    }
}