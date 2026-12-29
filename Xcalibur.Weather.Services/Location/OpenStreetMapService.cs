using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.OpenStreetMap;
using Xcalibur.Weather.Models.Services.OpenStreetMap.Response;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Location
{
    /// <summary>
    /// Service to interact with the OpenStreetMap Nominatim geocoding API.
    /// No API key is required. A descriptive User-Agent is mandatory per OSM policy.
    /// </summary>
    public class OpenStreetMapService : ApiServiceBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OpenStreetMapService" /> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="logger">The logger.</param>
        public OpenStreetMapService(HttpClient httpClient, ILogger logger)
            : base(httpClient, logger)
        {
        }

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.OpenStreetMap.TestOpenStreetMapUrl;

        /// <summary>
        /// Searches for locations matching <paramref name="query" />.
        /// </summary>
        /// <param name="query">Free-form address or place query.</param>
        /// <param name="languageCode">The language code.</param>
        /// <param name="country">The country.</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// A list of <see cref="OpenStreetMapResult" /> entries, or <c>null</c> on failure.
        /// </returns>
        public async Task<List<OpenStreetMapResultResponse>?> GetAsync(
                string query, string? languageCode="en-US", string? country = null, CancellationToken token = default)
        {
            // Get country name (if specified)
            var countryName = country ?? "Not Specified";

            try
            {
                var url = country is not null
                    ? string.Format(ServiceUrls.OpenStreetMap.OpenStreetMapWithCountryUrl, languageCode, Uri.EscapeDataString(query), country)
                    : string.Format(ServiceUrls.OpenStreetMap.OpenStreetMapUrl, languageCode, Uri.EscapeDataString(query));
                Logger.LogDebug("Fetching location data for query: '{Query}' in country: '{Country}'", query, countryName);


                // Create the HTTP request with the required User-Agent header
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check if the response was successful
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenStreetMap API returned {StatusCode} for query: '{Query}' in country: '{Country}'",
                        response.StatusCode, query, countryName);
                    return null;
                }

                // Read the response stream and deserialize it
                await using var stream = await response.Content.ReadAsStreamAsync(token);

                try
                {
                    return await JsonSerializer.DeserializeAsync(
                        stream,
                        OpenStreetMapJsonContext.Default.ListOpenStreetMapResultResponse,
                        token);
                }
                catch (JsonException ex)
                {
                    Logger.LogError(ex, "Failed to deserialize Geocodio response for query: '{Query}' in country: '{Country}'",
                        query, countryName);
                    return null;
                }
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching location data for query: '{Query}' in country: '{Country}'",
                    query, countryName);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Location data request timed out or was cancelled for query: '{Query}' in country: '{Country}'",
                    query, countryName);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching location data for query: '{Query}' in country: '{Country}'",
                    query, countryName);
                return null;
            }
        }
        /// <summary>
        /// Gets the address at the coordinates.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="languageCode">The language code; when omitted, names are returned in the local language.</param>
        /// <param name="token">The token.</param>
        /// <returns>
        /// The matching <see cref="OpenStreetMapResultResponse" />, or <c>null</c> on failure.
        /// </returns>
        public async Task<OpenStreetMapResultResponse?> ReverseAsync(
            double latitude, double longitude, string? languageCode = null, CancellationToken token = default)
        {
            try
            {
                var url = string.Format(CultureInfo.InvariantCulture, ServiceUrls.OpenStreetMap.OpenStreetMapReverseUrl,
                    latitude, longitude);
                if (languageCode is not null) url += $"&accept-language={languageCode}";

                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("OpenStreetMap reverse lookup returned {StatusCode}", response.StatusCode);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(
                    stream, OpenStreetMapJsonContext.Default.OpenStreetMapResultResponse, token);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "OpenStreetMap reverse lookup failed");
                return null;
            }
        }
    }

    [JsonSerializable(typeof(List<OpenStreetMapResultResponse>))]
    [JsonSerializable(typeof(OpenStreetMapResultResponse))]
    [JsonSerializable(typeof(OpenStreetMapAddressResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class OpenStreetMapJsonContext : JsonSerializerContext { }
}
