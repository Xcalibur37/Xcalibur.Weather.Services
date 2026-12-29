using System.Globalization;
using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Models.Testing;
using Xcalibur.Weather.Services.Location;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for <see cref="OpenStreetMapService"/>.
    /// </summary>
    public sealed class OpenStreetMapServiceTests
    {
        [Fact]
        public async Task GetLocationsAsync_ReturnsDeserializedResponse_WhenHttpOk()
        {
            // Arrange
            var json =
                """
                [
                  {
                    "place_id": 123,
                    "lat": "12.34",
                    "lon": "56.78",
                    "display_name": "Test Location",
                    "address": {
                      "city": "TestCity",
                      "state": "TS",
                      "country": "United States",
                      "country_code": "us"
                    }
                  }
                ]
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            var result = await service.GetAsync("query", "en-US", "us", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(1);
            result![0].DisplayName.Should().Be("Test Location");
            result[0].Lat.Should().Be("12.34");
            result[0].Lon.Should().Be("56.78");
            result[0].Address.Should().NotBeNull();
            result[0].Address!.City.Should().Be("TestCity");
        }

        [Fact]
        public async Task GetLocationsAsync_ReturnsNull_WhenStatusNotSuccess()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("bad request")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            var result = await service.GetAsync("query", "en-US", "us", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetLocationsAsync_ReturnsNull_WhenResponseInvalidJson()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{ invalid-json ", Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            var result = await service.GetAsync("query", "en-US", "us", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Theory]
        [InlineData(null, "")]
        [InlineData("de", "&accept-language=de")]
        public async Task ReverseAsync_SendsInvariantCoordinates_AndOptionalLanguage(string? languageCode, string expectedSuffix)
        {
            // Arrange – German formats decimals with a comma
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var handler = new RequestCapturingHandler(JsonResponse("{}"));
            using var http = new HttpClient(handler);
            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            await service.ReverseAsync(51.7989, -10.6156, languageCode, CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().Be(
                "https://nominatim.openstreetmap.org/reverse?format=json&addressdetails=1&zoom=10&lat=51.7989&lon=-10.6156" +
                expectedSuffix);
        }

        [Fact]
        public async Task ReverseAsync_ReturnsDeserializedAddress_WhenHttpOk()
        {
            // Arrange
            using var http = new HttpClient(new DelegatingHandlerStub(JsonResponse(
                """
                {
                  "lat": "48.1371",
                  "lon": "11.5754",
                  "display_name": "München, Bayern, Deutschland",
                  "address": {
                    "city": "München",
                    "state_district": "Oberbayern",
                    "state": "Bayern",
                    "country_code": "de"
                  }
                }
                """)));
            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            var result = await service.ReverseAsync(48.1371, 11.5754, token: CancellationToken.None);

            // Assert
            result.Should().BeEquivalentTo(new
            {
                Lat = "48.1371",
                Lon = "11.5754",
                DisplayName = "München, Bayern, Deutschland",
                Address = new { City = "München", StateDistrict = "Oberbayern", State = "Bayern", CountryCode = "de" }
            });
        }

        [Theory]
        [InlineData(HttpStatusCode.TooManyRequests, "{}")]
        [InlineData(HttpStatusCode.OK, "{ invalid-json ")]
        public async Task ReverseAsync_ReturnsNull_OnFailure(HttpStatusCode status, string content)
        {
            // Arrange
            using var http = new HttpClient(new DelegatingHandlerStub(JsonResponse(content, status)));
            var service = new OpenStreetMapService(http, NullLogger<OpenStreetMapService>.Instance);

            // Act
            var result = await service.ReverseAsync(48.1371, 11.5754, token: CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        private static HttpResponseMessage JsonResponse(string content, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
    }
}
