using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Models.Implementation.WeatherAlerts;
using Xcalibur.Weather.Services.Weather;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for the DWD point query of <see cref="WeatherAlertService"/>.
    /// </summary>
    public sealed class WeatherAlertServiceDwdTests
    {
        private const string Warnings =
            """
            {
              "type": "FeatureCollection",
              "features": [
                { "geometry": null, "properties": { "AREADESC": "Wernigerode", "NAME": "Stadt Wernigerode", "WARNCELLID": 815085370,
                  "EVENT": "SCHWERE STURMBÖEN", "HEADLINE": "Amtliche WARNUNG", "DESCRIPTION": "Böen", "INSTRUCTION": null,
                  "SEVERITY": "Severe", "STATUS": "Actual", "MSGTYPE": "Alert",
                  "ONSET": "2030-12-28T23:00:00Z", "EXPIRES": "2030-12-29T23:00:00Z" } },
                { "properties": { "AREADESC": "Wernigerode", "WARNCELLID": 815085370, "EVENT": "VORABINFORMATION UNWETTER",
                  "SEVERITY": "Severe", "STATUS": "Actual", "MSGTYPE": "Alert" } },
                { "properties": { "EVENT": "FROST", "STATUS": "Actual", "MSGTYPE": "Cancel" } },
                { "properties": { "EVENT": "NEBEL", "STATUS": "Test", "MSGTYPE": "Alert" } }
              ]
            }
            """;

        private const string IdentifiedWarning =
            """
            { "features": [ { "properties": {
              "IDENTIFIER": "2.49.0.0.276.0.DWD.PVW.1.abc.DEU", "WARNCELLID": 815085370,
              "EVENT": "SCHWERE STURMBÖEN", "HEADLINE": "Amtliche WARNUNG", "DESCRIPTION": "Böen",
              "STATUS": "Actual", "MSGTYPE": "Alert" } } ] }
            """;

        [Fact]
        public async Task GetDwdAlertsAsync_QueriesTheRequestedPoint()
        {
            // Arrange
            var handler = new StubHandler("""{ "features": [] }""");
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("54.0924", "12.0991", CancellationToken.None);

            // Assert – the layer expects latitude before longitude
            handler.RequestUri.Should().Contain("maps.dwd.de/geoserver/dwd/ows")
                .And.Contain("CONTAINS(THE_GEOM,POINT(54.0924%2012.0991))");
            result!.Warnings.Should().BeEmpty();
        }

        [Fact]
        public async Task GetDwdAlertsAsync_SeparatesWarningsFromPreWarnings()
        {
            // Arrange
            using var http = new HttpClient(new StubHandler(Warnings));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("51.7989", "10.6156", CancellationToken.None);

            // Assert – cancelled and test messages are ignored
            var warning = result!.Warnings!.Should().ContainKey("815085370").WhoseValue.Should().ContainSingle().Subject;
            result.Warnings.Should().HaveCount(1);
            warning.Event.Should().Be("SCHWERE STURMBÖEN");
            warning.Level.Should().Be(3);
            warning.RegionName.Should().Be("Wernigerode");
            warning.Start.Should().Be(new DateTimeOffset(2030, 12, 28, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
            result.VorabInformation!.Values.SelectMany(v => v).Should().ContainSingle();
        }

        [Fact]
        public async Task GetDwdAlertsAsync_MapsToCombinedAlerts_WithEventNameAndLocalTime()
        {
            // Arrange
            using var http = new HttpClient(new StubHandler(Warnings));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var dwd = await service.GetDwdAlertsAsync("51.7989", "10.6156", CancellationToken.None);
            var combined = new CombinedWeatherAlertInformation(null, null, null, null, null, null, dwd, "51.7989", "10.6156");

            // Assert
            var alert = combined.Alerts.Should().ContainSingle(a => a.Urgency == AlertUrgency.Expected).Subject;
            alert.Source.Should().Be("DWD");
            alert.EventName.Should().Be("Schwere Sturmböen");
            alert.Severity.Should().Be(AlertSeverity.Severe);
            alert.AreaDescription.Should().Be("Wernigerode");
            alert.PeriodEnd.Should().Be(new DateTimeOffset(2030, 12, 29, 23, 0, 0, TimeSpan.Zero).LocalDateTime);

            var notice = combined.Alerts.Should().ContainSingle(a => a.Urgency == AlertUrgency.Future).Subject;
            notice.EventName.Should().Be("Vorabinformation Unwetter");
            notice.Certainty.Should().Be(AlertCertainty.Possible);
        }

        [Theory]
        [InlineData("en-US", "EN")]
        [InlineData("ja-JP", "EN")]
        [InlineData("es-ES", "ES")]
        [InlineData("fr-FR", "FR")]
        public async Task GetDwdAlertsAsync_TranslatesTexts_ForTheUiLanguage(string culture, string expectedLanguage)
        {
            // Arrange
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var handler = new StubHandler(IdentifiedWarning, CreateTextArchive());
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("51.7989", "10.6156", CancellationToken.None);

            // Assert
            handler.RequestUri.Should().EndWith($"PREMIUMCELLS_COMMUNEUNION_{expectedLanguage}.zip");
            var warning = result!.Warnings!["815085370"].Should().ContainSingle().Subject;
            warning.Event.Should().Be("severe gale-force gusts");
            warning.Headline.Should().Be("Official WARNING");
            warning.Description.Should().Be("Gusts");
            warning.Instruction.Should().Be("Stay inside");
        }

        [Fact]
        public async Task GetDwdAlertsAsync_KeepsGermanTexts_ForGermanUsers()
        {
            // Arrange
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            var handler = new StubHandler(IdentifiedWarning, CreateTextArchive());
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("51.7989", "10.6156", CancellationToken.None);

            // Assert – only the warnings themselves are requested
            handler.RequestUri.Should().Contain("maps.dwd.de");
            result!.Warnings!["815085370"][0].Event.Should().Be("SCHWERE STURMBÖEN");
        }

        [Fact]
        public async Task GetDwdAlertsAsync_KeepsGermanTexts_WhenTranslationsCannotBeRead()
        {
            // Arrange
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            using var http = new HttpClient(new StubHandler(IdentifiedWarning, "not a zip"u8.ToArray()));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – the former state filter argument is still accepted
            var result = await service.GetDwdAlertsAsync("51.7989", "10.6156", CancellationToken.None, "ST");

            // Assert
            result!.Warnings!["815085370"][0].Event.Should().Be("SCHWERE STURMBÖEN");
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("<ows:ExceptionReport/>")]
        [InlineData("{}")]
        public async Task GetDwdAlertsAsync_ReturnsNull_ForUnexpectedContent(string content)
        {
            // Arrange
            using var http = new HttpClient(new StubHandler(content));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1", "11.6", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetDwdAlertsAsync_InvalidCoordinates_SendsNoRequest()
        {
            // Arrange
            var handler = new StubHandler("""{ "features": [] }""");
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1) OR 1=1", "11.6", CancellationToken.None);

            // Assert
            result.Should().BeNull();
            handler.RequestUri.Should().BeNull();
        }

        private static byte[] CreateTextArchive()
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                Add(zip, "2.49.0.0.276.0.DWD.PVW.1.abc.ENG.xml", "severe gale-force gusts");
                Add(zip, "2.49.0.0.276.0.DWD.PVW.1.other.ENG.xml", "frost");
            }
            return buffer.ToArray();

            static void Add(ZipArchive zip, string name, string eventName)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(
                    $"""
                    <alert xmlns="urn:oasis:names:tc:emergency:cap:1.2">
                      <info><event>{eventName}</event><headline>Official WARNING</headline>
                        <description>Gusts</description><instruction>Stay inside</instruction></info>
                    </alert>
                    """);
            }
        }

        private sealed class StubHandler(string content, byte[]? archive = null) : HttpMessageHandler
        {
            public string? RequestUri { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestUri = request.RequestUri?.AbsoluteUri;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = archive is not null && RequestUri!.EndsWith(".zip", StringComparison.Ordinal)
                        ? new ByteArrayContent(archive)
                        : new StringContent(content, Encoding.UTF8, "application/json")
                });
            }
        }
    }
}
