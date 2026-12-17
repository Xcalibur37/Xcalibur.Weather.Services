using System.Net;
using Microsoft.Extensions.Logging;

namespace Xcalibur.Weather.Services.Base
{
    /// <summary>
    /// Abstract base class for services that call external APIs.
    /// Provides the shared HTTP client, logger and (optional) API key, plus <see cref="TestApi"/>.
    /// </summary>
    public abstract class ApiServiceBase
    {
        /// <summary>
        /// Gets a value indicating whether an API key was supplied.
        /// </summary>
        private bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

        /// <summary>
        /// The API key (or token), if the API requires one.
        /// </summary>
        protected readonly string? ApiKey;

        /// <summary>
        /// The logger.
        /// </summary>
        protected readonly ILogger Logger;

        /// <summary>
        /// The HTTP client used to call the API.
        /// </summary>
        protected readonly HttpClient Http;

        /// <summary>
        /// Gets the endpoint template used to test the API when an API key exists; {0} is replaced by the key.
        /// Return <c>null</c> (the default) when the key is not part of the URL; <see cref="TestUrl"/> is used instead.
        /// </summary>
        protected virtual string? KeyedTestUrl => null;

        /// <summary>
        /// Gets the display name of the service used in log messages.
        /// </summary>
        protected virtual string ServiceName => GetType().Name;

        /// <summary>
        /// Gets the endpoint used to test the API when no API key exists.
        /// </summary>
        protected abstract string TestUrl { get; }
        
        /// <summary>
        /// Initializes a new instance of the <see cref="ApiServiceBase"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="logger">The logger.</param>
        /// <param name="apiKey">The API key, or <c>null</c> if the API does not use one.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> or <paramref name="logger"/> is <c>null</c>.</exception>
        protected ApiServiceBase(HttpClient httpClient, ILogger logger, string? apiKey = null)
        {
            Http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            Logger = logger ?? throw new ArgumentNullException(nameof(logger));
            ApiKey = apiKey;
        }

        /// <summary>
        /// Tests the API. When no API key exists, the endpoint is checked for a successful response;
        /// when a key exists, the endpoint is called with the key and an authentication failure results in <c>false</c>.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns>
        ///   <c>true</c> if the API (and key, if supplied) is usable; otherwise <c>false</c>.
        /// </returns>
        public async Task<bool> TestApi(CancellationToken token = default) =>
            await TestEndpointAsync(BuildTestUrl(), ServiceName, token);

        /// <summary>
        /// Tests a single endpoint. Services with several independent endpoints expose one public test method per endpoint that calls this.
        /// </summary>
        /// <param name="url">The fully-formed test URL.</param>
        /// <param name="endpointName">The name used in log messages.</param>
        /// <param name="token">The token.</param>
        /// <returns><c>true</c> if the endpoint (and key, if supplied) is usable; otherwise <c>false</c>.</returns>
        protected async Task<bool> TestEndpointAsync(string url, string endpointName, CancellationToken token = default)
        {
            try
            {
                Logger.LogDebug("Testing {ServiceName} API{KeyState}", endpointName, HasApiKey ? " with API key" : "");

                // Create the request and send it
                using var request = ServiceHelper.CreateRequest(url);
                ConfigureTestRequest(request);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // With a key, only authentication failures (e.g., 401 Unauthorized, 403 Forbidden) mean the test failed;
                // without a key, the endpoint itself must respond successfully.
                var isValid = HasApiKey
                    ? !IsAuthenticationFailure(response.StatusCode)
                    : response.IsSuccessStatusCode;

                if (!isValid)
                {
                    Logger.LogWarning("{ServiceName} API test failed with status {StatusCode}", endpointName, response.StatusCode);
                    return false;
                }

                Logger.LogDebug("{ServiceName} API test succeeded", endpointName);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Unexpected error testing {ServiceName} API", endpointName);
                return false;
            }
        }

        /// <summary>
        /// Allows derived services to customize the test request (for example, to add authentication headers).
        /// </summary>
        /// <param name="request">The test request.</param>
        protected virtual void ConfigureTestRequest(HttpRequestMessage request)
        {
        }

        /// <summary>
        /// Determines whether a status code indicates a rejected API key.
        /// </summary>
        /// <param name="statusCode">The response status code.</param>
        /// <returns><c>true</c> if the status code indicates an authentication failure.</returns>
        protected virtual bool IsAuthenticationFailure(HttpStatusCode statusCode) =>
            statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

        /// <summary>
        /// Builds the URL used by <see cref="TestApi"/>.
        /// </summary>
        /// <returns>The keyed test URL when a key exists and the service defines one; otherwise <see cref="TestUrl"/>.</returns>
        private string BuildTestUrl() =>
            HasApiKey && KeyedTestUrl is not null
                ? string.Format(KeyedTestUrl, Uri.EscapeDataString(ApiKey!))
                : TestUrl;
    }
}
