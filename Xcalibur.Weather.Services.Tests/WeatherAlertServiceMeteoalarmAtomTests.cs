using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Services.Weather;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for the Meteoalarm Atom feed used by <see cref="WeatherAlertService"/> for the Netherlands.
    /// </summary>
    public sealed class WeatherAlertServiceMeteoalarmAtomTests
    {
        private const string CapBaseUrl = "https://feeds.meteoalarm.org/api/v1/warnings/feeds-netherlands/";

        private static readonly string Feed =
            $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom" xmlns:cap="urn:oasis:names:tc:emergency:cap:1.2">
              {Entry("texel", "Texel", "Alert", "index_geocode=0")}
              {Entry("ijmuiden", "IJmuiden", "Update", "index_geocode=0")}
              {Entry("ijmuiden", "IJmuiden", "Update", "index_polygon=0")}
              {Entry("cancelled", "IJmuiden", "Cancel", "index_geocode=0")}
            </feed>
            """;

        private const string Cap =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <alert xmlns="urn:oasis:names:tc:emergency:cap:1.2">
              <info>
                <language>en-GB</language>
                <category>Met</category>
                <event>Moderate Wind</event>
                <severity>Moderate</severity>
                <expires>2030-12-29T21:48:21+00:00</expires>
                <headline>Chance of wind</headline>
                <description>Full description</description>
                <parameter><valueName>awareness_level</valueName><value>2; yellow; Moderate</value></parameter>
                <area><areaDesc>IJmuiden</areaDesc></area>
              </info>
              <info>
                <language>nl-NL</language>
                <event>Matige Wind</event>
              </info>
            </alert>
            """;

        private static string Entry(string id, string area, string messageType, string index) =>
            $"""
            <entry>
              <cap:areaDesc>{area}</cap:areaDesc>
              <cap:event>Moderate Wind</cap:event>
              <cap:expires>2030-12-29T21:48:21+00:00</cap:expires>
              <cap:severity>Moderate</cap:severity>
              <cap:message_type>{messageType}</cap:message_type>
              <cap:status>Actual</cap:status>
              <cap:identifier>{id}</cap:identifier>
              <link type="application/cap+xml" href="{CapBaseUrl}{id}"/>
              <id>{CapBaseUrl}{id}?{index}</id>
              <title>Yellow Wind Warning issued for The Netherlands - {area}</title>
            </entry>
            """;

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_Netherlands_ReadsDetailsOfMatchingWarningsOnly()
        {
            // Arrange
            var handler = new RoutingHandler(url => url.StartsWith(CapBaseUrl, StringComparison.Ordinal) ? Cap : Feed);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("NL", CancellationToken.None, ["IJmuiden"]);

            // Assert
            handler.Requests.Should().Equal(
                "https://feeds.meteoalarm.org/feeds/meteoalarm-legacy-atom-netherlands",
                CapBaseUrl + "ijmuiden");
            var info = result!.Warnings.Should().ContainSingle().Which.Alert!.Info!;
            info.Should().HaveCount(2);
            info[0].Description.Should().Be("Full description");
            info[0].Area.Should().ContainSingle().Which.AreaDesc.Should().Be("IJmuiden");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_Netherlands_KeepsSummary_WhenDetailsFail()
        {
            // Arrange
            var handler = new RoutingHandler(url => url.StartsWith(CapBaseUrl, StringComparison.Ordinal) ? null : Feed);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Netherlands", CancellationToken.None, ["Texel"]);

            // Assert
            var info = result!.Warnings.Should().ContainSingle().Which.Alert!.Info!.Should().ContainSingle().Subject;
            info.Event.Should().Be("Moderate Wind");
            info.Severity.Should().Be("Moderate");
            info.Headline.Should().Be("Yellow Wind Warning issued for The Netherlands - Texel");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_Netherlands_ReturnsNull_ForNonFeedContent()
        {
            // Arrange
            using var http = new HttpClient(new RoutingHandler(_ => "<html/>"));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Netherlands", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        private sealed class RoutingHandler(Func<string, string?> route) : HttpMessageHandler
        {
            public List<string> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.AbsoluteUri;
                Requests.Add(url);
                return Task.FromResult(route(url) is { } content
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "application/xml") }
                    : new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }
        }
    }
}
