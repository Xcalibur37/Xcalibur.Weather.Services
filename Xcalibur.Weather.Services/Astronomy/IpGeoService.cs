using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.Astronomy.Response;
using Xcalibur.Weather.Services.Base;

namespace Xcalibur.Weather.Services.Astronomy
{
    /// <summary>
    /// Service to interact with the IpGeo Astronomy API.
    /// </summary>
    public class IpGeoService : ApiServiceBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="IpGeoService" /> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="token">The token.</param>
        /// <param name="logger">The logger.</param>
        public IpGeoService(HttpClient httpClient, string token, ILogger<IpGeoService> logger)
            : base(httpClient, logger, token)
        {
        }

        /// <inheritdoc />
        protected override string TestUrl => ServiceUrls.IpGeo.TestIpGeoUrl;

        /// <inheritdoc />
        protected override string KeyedTestUrl => ServiceUrls.IpGeo.TestIpGeoUrl;

        /// <inheritdoc />
        protected override bool IsAuthenticationFailure(HttpStatusCode statusCode) =>
            statusCode == HttpStatusCode.Unauthorized;

        /// <summary>
        /// Gets the sun and moon data from the Astronomy API.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="token">The token.</param>
        /// <returns></returns>
        public async Task<SunMoonDataResponse?> GetAsync(string latitude, string longitude, CancellationToken token = default)
        {
            try
            {
                var url = string.Format(ServiceUrls.IpGeo.AstronomyUrl, ApiKey, latitude, longitude);
                Logger.LogDebug("Fetching sun/moon data for ({Latitude}, {Longitude})", latitude, longitude);

                // Create the request and send it
                using var request = ServiceHelper.CreateRequest(url);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning("IpGeo API returned {StatusCode} for sun/moon data at ({Latitude}, {Longitude})",
                        response.StatusCode, latitude, longitude);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);

                // Simple streaming deserialize
                try
                {
                    return await JsonSerializer.DeserializeAsync(stream,
                        IpGeoJsonContext.Default.SunMoonDataResponse, token);
                }
                catch (JsonException ex)
                {
                    Logger.LogError(ex, "Failed to deserialize IpGeo sun/moon response for ({Latitude}, {Longitude})",
                        latitude, longitude);
                    return null;
                }
            }
            catch (HttpRequestException ex)
            {
                Logger.LogError(ex, "HTTP request failed while fetching sun/moon data for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Logger.LogWarning(ex, "Sun/moon data request timed out or was cancelled for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error fetching sun/moon data for ({Latitude}, {Longitude})",
                    latitude, longitude);
                return null;
            }
        }
    }

    [JsonSerializable(typeof(SunMoonDataResponse))]
    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    internal partial class IpGeoJsonContext : JsonSerializerContext
    {
    }
}