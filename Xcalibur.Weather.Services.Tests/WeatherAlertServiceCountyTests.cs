using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Services.Weather;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for <see cref="WeatherAlertService.GetNwsAlertsWithCountyAsync"/>.
    /// </summary>
    public sealed class WeatherAlertServiceCountyTests
    {
        private const string Points =
            """{ "properties": { "county": "https://api.weather.gov/zones/county/WVC037", "forecastZone": "https://api.weather.gov/zones/forecast/WVZ053" } }""";

        private const string OneAlert = """{ "features": [ { "properties": { "id": "a" } } ] }""";
        private const string TwoAlerts = """{ "features": [ { "properties": { "id": "a" } }, { "properties": { "id": "b" } } ] }""";
        private const string NoAlerts = """{ "features": [] }""";

        [Fact]
        public async Task QueriesCountyAndForecastZone_AndFlagsAlertsNotAtThePoint()
        {
            var handler = new RoutingHandler(Ok(Points), Ok(OneAlert), Ok(TwoAlerts));
            using var http = new HttpClient(handler);

            var result = await Get(http, "39.4300996", "-77.804161");

            result!.Features.Should().HaveCount(2);
            result.Features!.Select(f => (f.Properties!.Id, f.IsElsewhereInCounty)).Should().Equal(("a", false), ("b", true));
            handler.Requests.Should().Contain(u => u.EndsWith("/points/39.4301,-77.8042"));
            handler.Requests.Should().Contain(u => u.Contains("zone=WVC037"));
        }

        [Fact]
        public async Task PointOutsideCoverage_ReturnsEmptyInsteadOfFailure()
        {
            using var http = new HttpClient(new RoutingHandler(
                Status(HttpStatusCode.NotFound), Status(HttpStatusCode.BadRequest), Ok(TwoAlerts)));

            var result = await Get(http, "43.65", "-79.38");

            result!.Features.Should().BeEmpty();
        }

        [Fact]
        public async Task PointQueryFails_ReturnsNull()
        {
            using var http = new HttpClient(new RoutingHandler(Ok(Points), Status(HttpStatusCode.ServiceUnavailable), Ok(TwoAlerts)));

            (await Get(http, "39.43", "-77.80")).Should().BeNull();
        }

        [Fact]
        public async Task ZoneQueryFails_WithAlertsAtPoint_ReturnsPointAlerts()
        {
            using var http = new HttpClient(new RoutingHandler(Ok(Points), Ok(OneAlert), Status(HttpStatusCode.ServiceUnavailable)));

            (await Get(http, "39.43", "-77.80"))!.Features.Should().ContainSingle();
        }

        [Fact]
        public async Task ZoneQueryFails_WithNoAlertsAtPoint_ReturnsNull()
        {
            using var http = new HttpClient(new RoutingHandler(Ok(Points), Ok(NoAlerts), Status(HttpStatusCode.ServiceUnavailable)));

            (await Get(http, "39.43", "-77.80")).Should().BeNull();
        }

        private static Task<Models.Services.WeatherAlert.Nws.NwsAlertsResponse?> Get(HttpClient http, string lat, string lon) =>
            new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance)
                .GetNwsAlertsWithCountyAsync(lat, lon, TestContext.Current.CancellationToken);

        private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

        private static (HttpStatusCode, string) Status(HttpStatusCode status) => (status, "{}");

        private sealed class RoutingHandler(
            (HttpStatusCode Status, string Body) points,
            (HttpStatusCode Status, string Body) point,
            (HttpStatusCode Status, string Body) zone) : HttpMessageHandler
        {
            public System.Collections.Concurrent.ConcurrentBag<string> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.ToString();
                Requests.Add(url);
                var (status, body) = url.Contains("/points/") ? points : url.Contains("?zone=") ? zone : point;
                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                });
            }
        }
    }
}
