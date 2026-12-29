using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Models.Testing;
using Xcalibur.Weather.Services.Astronomy;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for <see cref="SunriseSunsetService"/>.
    /// </summary>
    public sealed class SunriseSunsetServiceTests
    {
        [Fact]
        public async Task GetSunriseSunsetAsync_ReturnsDeserializedResponse_WhenHttpOk()
        {
            // Arrange
            var json =
                """
                {
                  "results": {
                    "sunrise": "6:01:00 AM",
                    "sunset": "8:02:00 PM",
                    "solar_noon": "1:01:30 PM",
                    "day_length": "14:01:00",
                    "timezone": "America/New_York"
                  },
                  "status": "OK"
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new SunriseSunsetService(http, NullLogger<SunriseSunsetService>.Instance);

            // Act
            var result = await service.GetAsync("12.34", "56.78", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Results.Should().NotBeNull();
            result.Results!.Sunrise.Should().Be("6:01:00 AM");
            result.Results.Sunset.Should().Be("8:02:00 PM");
            result.Results.DayLength.Should().Be("14:01:00");
            result.Results.SolarNoon.Should().Be("1:01:30 PM");
        }

        [Fact]
        public async Task GetSunriseSunsetAsync_ReturnsNull_WhenStatusNotSuccess()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("bad request")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new SunriseSunsetService(http, NullLogger<SunriseSunsetService>.Instance);

            // Act
            var result = await service.GetAsync("12.34", "56.78", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetSunriseSunsetAsync_ReturnsNull_WhenResponseInvalidJson()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{ invalid-json ", Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);

            var service = new SunriseSunsetService(http, NullLogger<SunriseSunsetService>.Instance);

            // Act
            var result = await service.GetAsync("12.34", "56.78", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetSunriseSunsetAsync_DeserializesSunAndMoonFields()
        {
            // Arrange — representative JSON matching the real API shape
            var json =
                """
                {
                  "results": {
                    "date": "2026-04-30",
                    "sunrise": "6:14:04 AM",
                    "sunset": "8:05:25 PM",
                    "first_light": "4:32:24 AM",
                    "last_light": "9:47:05 PM",
                    "dawn": "5:45:08 AM",
                    "dusk": "8:34:21 PM",
                    "solar_noon": "1:09:45 PM",
                    "golden_hour": "7:28:24 PM",
                    "day_length": "13:51:20",
                    "nautical_twilight_begin": "5:10:02 AM",
                    "nautical_twilight_end": "9:09:28 PM",
                    "timezone": "America/New_York",
                    "utc_offset": -240,
                    "sun_altitude": 65.05,
                    "sun_azimuth": 180.48,
                    "sunrise_azimuth": 70.25,
                    "sunset_azimuth": 290.16,
                    "moonrise": "7:31:39 PM",
                    "moonset": "5:27:04 AM",
                    "moon_illumination": 97.61,
                    "moon_phase": "Full Moon",
                    "moon_phase_value": 0.45,
                    "moon_always_up": false,
                    "moon_always_down": false,
                    "elevation": 116
                  },
                  "status": "OK",
                  "tzid": "America/New_York"
                }
                """;

            var httpResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            var http = new HttpClient(new DelegatingHandlerStub(httpResponse))
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            var logger = NullLogger<SunriseSunsetService>.Instance;
            var service = new SunriseSunsetService(http, logger);

            // Act
            var result = await service.GetAsync("39.4300996", "-77.804161", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Status.Should().Be("OK");
            result.Results.Should().NotBeNull();

            var r = result.Results!;
            r.Sunrise.Should().Be("6:14:04 AM");
            r.Sunset.Should().Be("8:05:25 PM");
            r.DayLength.Should().Be("13:51:20");
            r.Moonrise.Should().Be("7:31:39 PM");
            r.Moonset.Should().Be("5:27:04 AM");
            r.MoonPhase.Should().Be("Full Moon");
            r.MoonIllumination.Should().BeApproximately(97.61, 1e-6);
            r.MoonPhaseValue.Should().BeApproximately(0.45, 1e-6);
        }
    }
}
