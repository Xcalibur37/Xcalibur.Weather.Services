using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using RichardSzalay.MockHttp;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests.Observations
{
    /// <summary>
    /// Unit tests for the intentional METAR-fallback regional observation services:
    /// <see cref="MeteoFranceObservationService"/>, <see cref="BomObservationService"/>, and
    /// <see cref="MetOfficeObservationService"/>.
    ///
    /// These services deliberately delegate to METAR because their native APIs require
    /// authentication or are otherwise blocked. Tests verify that:
    ///   1. A valid METAR response is returned with the correct region override.
    ///   2. A METAR failure returns null.
    ///   3. An already-cancelled token is handled gracefully.
    /// </summary>
    public sealed class MetarFallbackObservationServicesUnitTests
    {
        private readonly ILogger _logger;

        private const string MetarUrl = "https://aviationweather.gov/api/data/metar*";

        public MetarFallbackObservationServicesUnitTests()
        {
            var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
            _logger = loggerFactory.CreateLogger<MetarFallbackObservationServicesUnitTests>();
        }

        // Re-usable METAR JSON fixture — flat array as returned by the current API
        private static string MetarJson(
            string icaoId, string name, double lat, double lon,
            double temp = 18.0, double dewp = 10.0,
            double wdir = 200.0, double wspd = 15.0,
            double slp = 1013.0, string visib = "10",
            string? wxString = null, string? cover = null) => $$"""
            [
                {
                    "icaoId": "{{icaoId}}",
                    "name": "{{name}}",
                    "lat": {{lat}},
                    "lon": {{lon}},
                    "temp": {{temp}},
                    "dewp": {{dewp}},
                    "wdir": {{wdir}},
                    "wspd": {{wspd}},
                    "slp": {{slp}},
                    "visib": "{{visib}}",
                    "wxString": {{JsonString(wxString)}},
                    "cover": {{JsonString(cover)}},
                    "obsTime": 1753992000
                }
            ]
            """;

        private static string JsonString(string? value) => value is null ? "null" : $"\"{value}\"";

        private MetarObservationService BuildMetarService(MockHttpMessageHandler mock) =>
            new(mock.ToHttpClient(), _logger);

        #region MeteoFrance

        [Fact]
        public async Task MeteoFrance_WithValidMetarResponse_ReturnsFranceRegion()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("LFPG", "Paris Charles de Gaulle", 49.0097, 2.5479));

            var service = new MeteoFranceObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(48.8566, 2.3522, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Region.Should().Be(WeatherRegion.France);
            result.Source.Should().Be("METAR");
            result.StationId.Should().Be("LFPG");
            result.TemperatureCelsius.Should().BeApproximately(18.0, 0.001);
        }

        [Fact]
        public async Task MeteoFrance_WhenMetarFails_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.ServiceUnavailable);

            var service = new MeteoFranceObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(48.8566, 2.3522, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task MeteoFrance_WhenCancelled_ReturnsNull()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("LFPG", "Paris CDG", 49.0097, 2.5479));

            var service = new MeteoFranceObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(48.8566, 2.3522, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region BOM (Australia)

        [Fact]
        public async Task Bom_WithValidMetarResponse_ReturnsAustraliaRegion()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("YSSY", "Sydney Kingsford Smith", -33.9399, 151.1753));

            var service = new BomObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(-33.8688, 151.2093, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Region.Should().Be(WeatherRegion.Australia);
            result.Source.Should().Be("METAR");
            result.StationId.Should().Be("YSSY");
        }

        [Fact]
        public async Task Bom_WhenMetarFails_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.NotFound);

            var service = new BomObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(-33.8688, 151.2093, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task Bom_WhenCancelled_ReturnsNull()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("YSSY", "Sydney", -33.9399, 151.1753));

            var service = new BomObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(-33.8688, 151.2093, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region METAR 204 progressive widening

        [Fact]
        public async Task Metar_WhenFirstRadiusReturns204_WidenesAndReturnsResult()
        {
            // Simulate a sparse region like the Australian interior:
            // the narrow box returns 204; the wider box returns a valid station.
            var mockHttp = new MockHttpMessageHandler();

            // First call (radius 0.9°) → 204 No Content
            mockHttp.Expect(MetarUrl).Respond(HttpStatusCode.NoContent);

            // Second call (radius 2.0°) → valid station
            mockHttp.Expect(MetarUrl).Respond("application/json",
                MetarJson("YBAS", "Alice Springs", -23.795, 133.889));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(-24.7761, 134.755, CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("YBAS");
            mockHttp.VerifyNoOutstandingExpectation();
        }

        [Fact]
        public async Task Metar_WhenAllRadiiReturn204_ReturnsNull()
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.NoContent);

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(-24.7761, 134.755, CancellationToken.None);

            result.Should().BeNull();
        }

        #endregion

        #region METAR visibility

        [Theory]
        [InlineData("10+", 16.09)] // unlimited visibility is reported as a lower bound
        [InlineData("6", 9.66)]
        [InlineData("0.25", 0.40)]
        public async Task Metar_Visibility_ParsesNumericAndOpenEndedValues(string visib, double expectedKm)
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("KDEN", "Denver Intl", 39.8617, -104.6731, visib: visib));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(39.7392, -104.9903, CancellationToken.None);

            result.Should().NotBeNull();
            result!.VisibilityKm.Should().BeApproximately(expectedKm, 0.01);
        }

        [Fact]
        public async Task Metar_PresentWeather_IsReadFromWxStringAndDecoded()
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("KJFK", "New York/JF Kennedy Intl", 40.6398, -73.7789, wxString: "-RA BR", cover: "OVC"));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(40.6413, -73.7781, CancellationToken.None);

            result.Should().NotBeNull();
            result!.Conditions.Should().Be("-RA BR");
            result.WeatherCode.Should().Be(61);
            result.CloudCover.Should().Be("OVC");
            result.CloudCoverPercent.Should().Be(100);
        }

        [Fact]
        public async Task Metar_ThunderstormInWxString_SetsThunderstormFlagAndCode()
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("KDEN", "Denver Intl", 39.8617, -104.6731, wxString: "+TSRAGR", cover: "BKN"));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(39.7392, -104.9903, CancellationToken.None);

            result.Should().NotBeNull();
            result!.HasThunderstorms.Should().BeTrue();
            result.ThunderStormCondition.Should().Be(ThunderStormCondition.ThunderstormWithHail);
            result.WeatherCode.Should().Be(99);
        }

        [Theory]
        [InlineData("CLR", 0)]
        [InlineData("FEW", 0)]
        [InlineData("SCT", 1)]
        [InlineData("BKN", 2)]
        [InlineData("OVC", 3)]
        public async Task Metar_WithoutPresentWeather_UsesSkyStateFromCloudCover(string cover, int expectedCode)
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("KDEN", "Denver Intl", 39.8617, -104.6731, cover: cover));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(39.7392, -104.9903, CancellationToken.None);

            result.Should().NotBeNull();
            result!.Conditions.Should().BeNull();
            result.WeatherCode.Should().Be(expectedCode);
        }

        [Fact]
        public async Task Metar_WithoutPresentWeatherOrCloud_LeavesWeatherCodeUnknown()
        {
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("KDEN", "Denver Intl", 39.8617, -104.6731));

            var service = BuildMetarService(mockHttp);

            var result = await service.GetAsync(39.7392, -104.9903, CancellationToken.None);

            result.Should().NotBeNull();
            result!.WeatherCode.Should().BeNull();
            result.CloudCoverPercent.Should().BeNull();
        }

        #endregion

        #region MetOffice (UK)

        [Fact]
        public async Task MetOffice_WithValidMetarResponse_ReturnsUnitedKingdomRegion()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("EGLL", "London Heathrow", 51.4775, -0.4614));

            var service = new MetOfficeObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(51.5074, -0.1278, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Region.Should().Be(WeatherRegion.UnitedKingdom);
            result.Source.Should().Be("METAR");
            result.StationId.Should().Be("EGLL");
        }

        [Fact]
        public async Task MetOffice_WhenMetarFails_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.InternalServerError);

            var service = new MetOfficeObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(51.5074, -0.1278, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task MetOffice_WhenCancelled_ReturnsNull()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("EGLL", "London Heathrow", 51.4775, -0.4614));

            var service = new MetOfficeObservationService(
                mockHttp.ToHttpClient(), _logger, BuildMetarService(mockHttp));

            // Act
            var result = await service.GetAsync(51.5074, -0.1278, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region METAR region override correctness

        [Fact]
        public async Task AllFallbackServices_OverrideMetarRegionToTheirOwnRegion()
        {
            // Arrange — METAR always assigns GlobalFallback; each service must override
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(MetarUrl).Respond("application/json",
                MetarJson("XXXX", "Generic Station", 0.0, 0.0));

            var metar = BuildMetarService(mockHttp);

            var france = new MeteoFranceObservationService(mockHttp.ToHttpClient(), _logger, metar);
            var australia = new BomObservationService(mockHttp.ToHttpClient(), _logger, metar);
            var uk = new MetOfficeObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var frResult = await france.GetAsync(0, 0, CancellationToken.None);
            var auResult = await australia.GetAsync(0, 0, CancellationToken.None);
            var ukResult = await uk.GetAsync(0, 0, CancellationToken.None);

            // Assert
            frResult.Should().NotBeNull();
            frResult!.Region.Should().Be(WeatherRegion.France);

            auResult.Should().NotBeNull();
            auResult!.Region.Should().Be(WeatherRegion.Australia);

            ukResult.Should().NotBeNull();
            ukResult!.Region.Should().Be(WeatherRegion.UnitedKingdom);
        }

        #endregion
    }
}
