using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Models.Implementation.WeatherAlerts;
using Xcalibur.Weather.Models.Testing;
using Xcalibur.Weather.Services.Weather;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for <see cref="WeatherAlertService"/>.
    /// </summary>
    public sealed class WeatherAlertServiceTests
    {
        // ── URL construction tests ─────────────────────────────────────────────
        // Each test verifies that the correct URL (host + path + required query
        // parameters) is sent to the HTTP client. A 200 response with an empty
        // JSON body is returned so the handler reaches SendAsync; any subsequent
        // deserialization exception is swallowed by the service catch block.

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_SendsCorrectUrl()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – country name is lower-cased before use
            await service.GetMeteoalarmAlertsAsync("Austria", CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("feeds.meteoalarm.org/api/v1/warnings/feeds-austria");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_SendsCorrectUrl_ForMultiWordCountryName()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetMeteoalarmAlertsAsync("United Kingdom", CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("feeds.meteoalarm.org/api/v1/warnings/feeds-united-kingdom");
        }

        [Fact]
        public async Task GetNwsAlertsAsync_SendsCorrectUrl()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetNwsAlertsAsync("39.43", "-77.80", CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("api.weather.gov/alerts/active");
            handler.CapturedRequestUri.Should().Contain("point=39.43,-77.80");
        }

        [Fact]
        public async Task GetGdacsAlertsAsync_SendsCorrectUrl_WithEventTypeParameter()
        {
            // Arrange – GDACS MAP endpoint requires the eventtype query parameter;
            // without it the server returns HTTP 400.
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetGdacsAlertsAsync("39.43", "-77.80", CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("gdacs.org/gdacsapi/api/events/geteventlist/MAP");
            handler.CapturedRequestUri.Should().Contain("eventtype=EQ;TC;FL;VO;DR;WF&");
            handler.CapturedRequestUri.Should().Contain("lat=39.43");
            handler.CapturedRequestUri.Should().Contain("lon=-77.80");
        }

        [Fact]
        public async Task GetEnvironmentCanadaAlertsAsync_SendsCorrectUrl()
        {
            // Arrange – the GeoMet WFS endpoint returns a GeoJSON FeatureCollection
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetEnvironmentCanadaAlertsAsync(CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("geo.weather.gc.ca/geomet");
            handler.CapturedRequestUri.Should().Contain("typeNames=Current-Alerts");
            handler.CapturedRequestUri.Should().Contain("outputFormat=application/json");
        }

        [Fact]
        public async Task GetBomAlertsAsync_SendsCorrectUrl()
        {
            // Arrange – the v1 endpoint returns all Australian warnings; filter by state client-side
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetBomAlertsAsync(CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("api.weather.bom.gov.au/v1/warnings");
        }

        [Fact]
        public async Task GetEmscAlertsAsync_SendsCorrectUrl_WithDefaultRadius()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – default radiusKm = 500; expected maxradius = 500 / 111.0 ≈ 4.50 degrees
            await service.GetEmscAlertsAsync("48.8566", "2.3522", token: CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("seismicportal.eu/fdsnws/event/1/query");
            handler.CapturedRequestUri.Should().Contain("format=json");
            handler.CapturedRequestUri.Should().Contain("limit=100");
            handler.CapturedRequestUri.Should().Contain("latitude=48.8566");
            handler.CapturedRequestUri.Should().Contain("longitude=2.3522");
            handler.CapturedRequestUri.Should().Contain("maxradius=4.50");
        }

        [Fact]
        public async Task GetEmscAlertsAsync_SendsCorrectUrl_WithCustomRadius()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – radiusKm = 222; expected maxradius = 222 / 111.0 = 2.00 degrees
            await service.GetEmscAlertsAsync("48.8566", "2.3522", 222, CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("maxradius=2.00");
        }

        [Fact]
        public async Task GetDwdAlertsAsync_SendsCorrectUrl()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            var handler = new RequestCapturingHandler(response);
            using var http = new HttpClient(handler);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            await service.GetDwdAlertsAsync("48.1351", "11.5820", CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("dwd.de/DWD/warnungen/warnapp/json/warnings.json");
        }

        // ── Deserialization tests ──────────────────────────────────────────────

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – feeds API returns a CAP-wrapped warnings array
            var json =
                """
                {
                  "warnings": [
                    {
                      "alert": {
                        "identifier": "alert-001",
                        "incidents": "Alert",
                        "info": [
                          {
                            "language": "en-GB",
                            "event": "Wind",
                            "severity": "Moderate",
                            "certainty": "Likely",
                            "urgency": "Immediate",
                            "headline": "Strong winds expected",
                            "onset": "2026-01-15T06:00:00Z",
                            "expires": "2026-01-16T06:00:00Z"
                          }
                        ]
                      }
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("austria", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().HaveCount(1);
            result.Warnings![0].Alert.Should().NotBeNull();
            result.Warnings[0].Alert!.Identifier.Should().Be("alert-001");
            result.Warnings[0].Alert!.Info.Should().HaveCount(1);
            result.Warnings[0].Alert!.Info![0].Event.Should().Be("Wind");
            result.Warnings[0].Alert!.Info![0].Severity.Should().Be("Moderate");
            result.Warnings[0].Alert!.Info![0].Headline.Should().Be("Strong winds expected");
        }

        [Fact]
        public async Task GetEnvironmentCanadaAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – GeoMet returns a GeoJSON FeatureCollection
            var json =
                """
                {
                  "type": "FeatureCollection",
                  "numberMatched": 1,
                  "numberReturned": 1,
                  "features": [
                    {
                      "type": "Feature",
                      "id": "Current-Alerts.1",
                      "properties": {
                        "alert_code": "RA",
                        "alert_name_en": "RAINFALL WARNING",
                        "alert_text_en": "Heavy rainfall expected.",
                        "province_code": "ON",
                        "zone_name_en": "Toronto and Vicinity",
                        "issue_time": "2026-01-15T12:00:00Z",
                        "expiry_time": "2026-01-16T00:00:00Z"
                      }
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetEnvironmentCanadaAlertsAsync(CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Type.Should().Be("FeatureCollection");
            result.Features.Should().HaveCount(1);
            result.Features[0].Properties.Should().NotBeNull();
            result.Features[0].Properties!.AlertCode.Should().Be("RA");
            result.Features[0].Properties!.AlertNameEn.Should().Be("RAINFALL WARNING");
            result.Features[0].Properties!.ProvinceCode.Should().Be("ON");
        }

        [Fact]
        public async Task GetBomAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – v1 endpoint wraps warnings in a "data" array
            var json =
                """
                {
                  "data": [
                    {
                      "id": "IDN36615.20260115_0800",
                      "type": "severe-thunderstorm",
                      "phase": "alert",
                      "title": "Severe Thunderstorm Warning",
                      "state": "NSW",
                      "warning_level": "Yellow",
                      "areas": ["Sydney", "Newcastle"],
                      "issue_time": "2026-01-15T08:00:00Z",
                      "expiry_time": "2026-01-15T20:00:00Z"
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetBomAlertsAsync(CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Data.Should().HaveCount(1);
            result.Data[0].Id.Should().Be("IDN36615.20260115_0800");
            result.Data[0].Type.Should().Be("severe-thunderstorm");
            result.Data[0].State.Should().Be("NSW");
            result.Data[0].WarningLevel.Should().Be("Yellow");
            result.Data[0].Areas.Should().Equal("Sydney", "Newcastle");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("austria", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetNwsAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetNwsAlertsAsync("39.43", "-77.80", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetGdacsAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.InternalServerError);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetGdacsAlertsAsync("39.43", "-77.80", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetEnvironmentCanadaAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.NotFound);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetEnvironmentCanadaAlertsAsync(CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetBomAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.BadGateway);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetBomAlertsAsync(CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetEmscAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.RequestTimeout);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetEmscAlertsAsync("39.43", "-77.80", 100, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetDwdAlertsAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1351", "11.5820", CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetNwsAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – real NWS API returns a GeoJSON FeatureCollection
            var json =
                """
                {
                  "type": "FeatureCollection",
                  "features": [
                    {
                      "id": "https://api.weather.gov/alerts/NWS-IDP-PROD-001",
                      "type": "Feature",
                      "properties": {
                        "id": "NWS-IDP-PROD-001",
                        "areaDesc": "Washington DC Metro Area",
                        "event": "Winter Storm Warning",
                        "severity": "Extreme",
                        "certainty": "Likely",
                        "urgency": "Immediate",
                        "headline": "Winter Storm Warning issued for Washington DC Metro Area",
                        "status": "Actual",
                        "messageType": "Alert",
                        "senderName": "NWS Baltimore MD/Washington DC"
                      }
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetNwsAlertsAsync("38.89", "-77.03", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().HaveCount(1);
            result.Features![0].Properties.Should().NotBeNull();
            result.Features[0].Properties!.Id.Should().Be("NWS-IDP-PROD-001");
            result.Features[0].Properties!.Event.Should().Be("Winter Storm Warning");
            result.Features[0].Properties!.Severity.Should().Be("Extreme");
            result.Features[0].Properties!.AreaDesc.Should().Be("Washington DC Metro Area");
            result.Features[0].Properties!.Headline.Should().Be("Winter Storm Warning issued for Washington DC Metro Area");
            result.Features[0].Properties!.Status.Should().Be("Actual");
        }

        [Fact]
        public async Task GetGdacsAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – GDACS MAP endpoint returns a GeoJSON-like FeatureCollection
            var json =
                """
                {
                  "count": 1,
                  "features": [
                    {
                      "type": "Feature",
                      "properties": {
                        "eventid": 1001,
                        "eventname": "Earthquake 5.2 in Japan",
                        "eventtype": "EQ",
                        "alertlevel": "Orange",
                        "country": "Japan",
                        "iso3": "JPN",
                        "fromdate": "2026-01-15T04:00:00",
                        "todate": "2026-01-15T06:00:00"
                      }
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetGdacsAlertsAsync("35.68", "139.69", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Count.Should().Be(1);
            result.Features.Should().HaveCount(1);
            result.Features![0].Properties.Should().NotBeNull();
            result.Features[0].Properties!.EventName.Should().Be("Earthquake 5.2 in Japan");
            result.Features[0].Properties!.EventType.Should().Be("EQ");
            result.Features[0].Properties!.AlertLevel.Should().Be("Orange");
            result.Features[0].Properties!.Country.Should().Be("Japan");
        }

        [Fact]
        public async Task GetEmscAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – EMSC FDSN returns a GeoJSON FeatureCollection
            var json =
                """
                {
                  "type": "FeatureCollection",
                  "features": [
                    {
                      "type": "Feature",
                      "id": "20260115_0000001",
                      "properties": {
                        "mag": 4.5,
                        "magType": "ml",
                        "time": "2026-01-15T10:00:00.000Z",
                        "flynn_region": "Central Italy",
                        "depth": 10,
                        "evtype": "earthquake",
                        "auth": "INGV",
                        "unid": "20260115_0000001"
                      }
                    }
                  ]
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetEmscAlertsAsync("42.00", "13.00", 300, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().HaveCount(1);
            result.Features![0].Id.Should().Be("20260115_0000001");
            result.Features[0].Properties.Should().NotBeNull();
            result.Features[0].Properties!.Magnitude.Should().Be(4.5);
            result.Features[0].Properties!.Region.Should().Be("Central Italy");
            result.Features[0].Properties!.Depth.Should().Be(10);
            result.Features[0].Properties!.Authority.Should().Be("INGV");
        }

        [Fact]
        public async Task GetDwdAlertsAsync_DeserializesResponse_WhenHttpOk()
        {
            // Arrange – DWD returns all German warnings as nested dictionaries:
            // outer key = region code, value = list of DwdWarningResponse
            var json =
                """
                {
                  "time": 1736934000000,
                  "warnings": {
                    "105315000": [
                      {
                        "start": 1736931600000,
                        "end": 1736953200000,
                        "event": "FROST",
                        "headline": "Amtliche WARNUNG vor FROST",
                        "description": "Leichter Frost um -3 Grad.",
                        "instruction": "Schutz empfohlen.",
                        "level": 1,
                        "type": 22,
                        "stateShort": "BY",
                        "regionName": "München"
                      }
                    ]
                  }
                }
                """;

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var http = new HttpClient(new DelegatingHandlerStub(response));
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1351", "11.5820", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().ContainKey("105315000");
            var regionWarnings = result.Warnings!["105315000"];
            regionWarnings.Should().ContainSingle();
            var warning = regionWarnings.Single();
            warning.Event.Should().Be("FROST");
            warning.Level.Should().Be(1);
            warning.StateShort.Should().Be("BY");
            warning.RegionName.Should().Be("München");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_ReturnsNull_ForUnknownCountry()
        {
            // Arrange – country not present in the feed-slug dictionary
            using var http = new HttpClient(new DelegatingHandlerStub(new HttpResponseMessage(HttpStatusCode.OK)));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Narnia", CancellationToken.None);

            // Assert – no HTTP call should be attempted; null is returned immediately
            result.Should().BeNull();
        }

        [Theory]
        [InlineData(null, "0.00")]
        [InlineData("", "0.00")]
        [InlineData("  ", "0.00")]
        [InlineData("39.43", null)]
        [InlineData("39.43", "")]
        [InlineData("39.43", "  ")]
        public async Task GetNwsAlertsAsync_ReturnsNull_ForNullOrWhitespaceCoordinates(string? lat, string? lon)
        {
            // Arrange
            using var http = new HttpClient(new DelegatingHandlerStub(new HttpResponseMessage(HttpStatusCode.OK)));
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetNwsAlertsAsync(lat!, lon!, CancellationToken.None);

            // Assert – guard clause returns null without making an HTTP request
            result.Should().BeNull();
        }

        [Fact]
        public void Constructor_ThrowsArgumentNullException_ForNullHttpClient()
        {
            // Act
            var act = () => new WeatherAlertService(null!, NullLogger<WeatherAlertService>.Instance);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("httpClient");
        }

        [Fact]
        public void Constructor_ThrowsArgumentNullException_ForNullLogger()
        {
            // Act
            var act = () => new WeatherAlertService(new HttpClient(), null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("logger");
        }

        [Fact]
        public void Constructor_PreservesExistingUserAgent()
        {
            // Arrange
            using var http = new HttpClient();
            http.DefaultRequestHeaders.Add("User-Agent", "CustomAgent/1.0");

            // Act
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Assert
            var userAgent = http.DefaultRequestHeaders.GetValues("User-Agent").First();
            userAgent.Should().Be("CustomAgent/1.0");
        }

        #region Meteoalarm Area Filtering

        private const string MeteoalarmAreaJson =
            """
            {
              "warnings": [
                { "alert": { "identifier": "a1", "info": [ { "language": "en-GB", "event": "Wind", "area": [ { "areaDesc": "Bayern" } ] } ] } },
                { "alert": { "identifier": "a2", "info": [ { "language": "en-GB", "event": "Frost", "area": [ { "areaDesc": "Nordrhein-Westfalen" } ] } ] } },
                { "alert": { "identifier": "a3", "info": [ { "language": "en-GB", "event": "Fog", "area": [ { "areaDesc": "Münster" } ] } ] } }
              ]
            }
            """;

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithoutAreaNames_ReturnsAllWarnings()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Germany", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().HaveCount(3);
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithEmptyAreaNames_ReturnsAllWarnings()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Germany", CancellationToken.None, []);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().HaveCount(3);
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithMatchingArea_ReturnsOnlyMatches()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – matching is case-insensitive
            var result = await service.GetMeteoalarmAlertsAsync("Germany", CancellationToken.None, ["bayern"]);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().ContainSingle()
                .Which.Alert!.Identifier.Should().Be("a1");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithAreaName_IgnoresDiacritics()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act – "Munster" must match "Münster"
            var result = await service.GetMeteoalarmAlertsAsync("Germany", CancellationToken.None, ["Munster"]);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().ContainSingle()
                .Which.Alert!.Identifier.Should().Be("a3");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithSeveralAreaNames_MatchesAnyName()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync(
                "Germany", CancellationToken.None, ["Hamburg", "Nordrhein-Westfalen"]);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().ContainSingle()
                .Which.Alert!.Identifier.Should().Be("a2");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_WithNoMatchingArea_ReturnsNoWarnings()
        {
            // Arrange
            using var http = CreateStubClient(MeteoalarmAreaJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("Germany", CancellationToken.None, ["Berlin"]);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().BeEmpty();
        }

        #endregion

        #region DWD Parsing and State Filtering

        // Mirrors the real feed shape: warn-cell ID -> array of warnings
        private const string DwdStateJson =
            """
            {
              "time": 1700000000000,
              "warnings": {
                "809162000": [
                  { "event": "STURM", "level": 3, "stateShort": "BY", "regionName": "Stadt Muenchen", "start": 1700000000000, "end": 1700003600000 }
                ],
                "805315000": [
                  { "event": "FROST", "level": 2, "stateShort": "NW", "regionName": "Stadt Koeln" },
                  { "event": "NEBEL", "level": 1, "stateShort": "by", "regionName": "Kreis Dachau" }
                ],
                "811000000": [
                  { "event": "REGEN", "level": 2, "stateShort": "BE", "regionName": "Berlin" }
                ]
              },
              "vorabInformation": {
                "809162000": [
                  { "event": "STARKREGEN", "level": 2, "stateShort": "BY", "regionName": "Stadt Muenchen" }
                ],
                "811000000": [
                  { "event": "WIND", "level": 2, "stateShort": "BE", "regionName": "Berlin" }
                ]
              }
            }
            """;

        [Fact]
        public async Task GetDwdAlertsAsync_WithoutState_ReturnsAllWarnings()
        {
            // Arrange
            using var http = CreateStubClient(DwdStateJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1", "11.6", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Time.Should().Be(1700000000000);
            result.Warnings.Should().HaveCount(3);
            result.VorabInformation.Should().HaveCount(2);
            result.Warnings!["809162000"].Should().ContainSingle();
            result.Warnings["809162000"][0].Event.Should().Be("STURM");
            result.Warnings["809162000"][0].Level.Should().Be(3);
            result.Warnings["805315000"].Should().HaveCount(2);
        }

        [Fact]
        public async Task GetDwdAlertsAsync_WithJsonpWrapper_ParsesSuccessfully()
        {
            // Arrange
            using var http = CreateStubClient($"warnWetter.loadWarnings({DwdStateJson});");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1", "11.6", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().HaveCount(3);
            result.VorabInformation.Should().HaveCount(2);
        }

        [Fact]
        public async Task GetDwdAlertsAsync_WithState_KeepsOnlyMatchingState()
        {
            // Arrange
            using var http = CreateStubClient(DwdStateJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1", "11.6", CancellationToken.None, "BY");

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().NotBeNull();
            result.Warnings!.Keys.Should().BeEquivalentTo("809162000", "805315000");

            // Cell 805315000 contains NW and "by" (lower-case) - only the BY match remains
            result.Warnings["805315000"].Should().ContainSingle().Which.Event.Should().Be("NEBEL");
            result.Warnings.Values.SelectMany(v => v)
                .Should().OnlyContain(w => string.Equals(w.StateShort, "BY", StringComparison.OrdinalIgnoreCase));

            result.VorabInformation!.Keys.Should().BeEquivalentTo("809162000");
            result.VorabInformation["809162000"][0].Event.Should().Be("STARKREGEN");
        }

        [Fact]
        public async Task GetDwdAlertsAsync_WithStateWithNoMatches_ReturnsEmptyCollections()
        {
            // Arrange
            using var http = CreateStubClient(DwdStateJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("54.3", "10.1", CancellationToken.None, "SH");

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().BeEmpty();
            result.VorabInformation.Should().BeEmpty();
        }

        [Fact]
        public async Task GetDwdAlertsAsync_FilteredResponse_MapsToCombinedAlerts()
        {
            // Arrange
            using var http = CreateStubClient(DwdStateJson);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var dwd = await service.GetDwdAlertsAsync("52.52", "13.40", CancellationToken.None, "BE");
            var combined = new CombinedWeatherAlertInformation(null, null, null, null, null, null, dwd, "52.52", "13.40");

            // Assert
            dwd.Should().NotBeNull();
            combined.DataSources.Should().Contain("DWD");
            combined.Alerts.Should().ContainSingle();
            combined.Alerts[0].Source.Should().Be("DWD");
            combined.Alerts[0].AreaDescription.Should().Be("Berlin");
            combined.Alerts[0].Severity.Should().Be(AlertSeverity.Moderate);
        }

        [Fact]
        public async Task GetDwdAlertsAsync_ReturnsNull_ForInvalidJson()
        {
            // Arrange
            using var http = CreateStubClient("not json");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetDwdAlertsAsync("48.1", "11.6", CancellationToken.None, "BY");

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Combined Alert Classification

        [Theory]
        [InlineData("Special Weather Statement", AlertEventType.SpecialWeatherStatement)]
        [InlineData("Hurricane Force Wind Warning", AlertEventType.HighWind)]
        [InlineData("Extreme Wind Chill Warning", AlertEventType.ExtremeCold)]
        [InlineData("Wind Chill Advisory", AlertEventType.WindChill)]
        [InlineData("Lake Wind Advisory", AlertEventType.Wind)]
        [InlineData("Winter Weather Advisory", AlertEventType.WinterWeather)]
        [InlineData("Snow Squall Warning", AlertEventType.SnowSquall)]
        [InlineData("Freezing Fog Advisory", AlertEventType.Fog)]
        [InlineData("Freezing Rain Advisory", AlertEventType.Ice)]
        [InlineData("Storm Surge Warning", AlertEventType.StormSurge)]
        [InlineData("Beach Hazards Statement", AlertEventType.BeachHazards)]
        [InlineData("Hazardous Seas Warning", AlertEventType.HazardousSeas)]
        [InlineData("Blowing Dust Advisory", AlertEventType.Dust)]
        [InlineData("Ashfall Advisory", AlertEventType.VolcanicAsh)]
        public async Task GetNwsAlertsAsync_Response_ClassifiesEventInCombinedAlerts(
            string eventName, AlertEventType expected)
        {
            // Arrange
            using var http = CreateStubClient($$"""{ "features": [ { "properties": { "event": "{{eventName}}" } } ] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var nws = await service.GetNwsAlertsAsync("38.89", "-77.03", CancellationToken.None);
            var combined = new CombinedWeatherAlertInformation(null, nws, null, null, null, null, null, "38.89", "-77.03");

            // Assert
            combined.Alerts.Should().ContainSingle().Which.Event.Should().Be(expected);
        }

        [Theory]
        [InlineData("RAINFALL WARNING", AlertEventType.Rain)]
        [InlineData("SNOW SQUALL WATCH", AlertEventType.SnowSquall)]
        [InlineData("WIND WARNING", AlertEventType.Wind)]
        [InlineData("EXTREME COLD WARNING", AlertEventType.ExtremeCold)]
        public async Task GetEnvironmentCanadaAlertsAsync_Response_ClassifiesEventInCombinedAlerts(
            string alertName, AlertEventType expected)
        {
            // Arrange
            using var http = CreateStubClient($$"""{ "features": [ { "properties": { "alert_name_en": "{{alertName}}" } } ] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var canada = await service.GetEnvironmentCanadaAlertsAsync(CancellationToken.None);
            var combined = new CombinedWeatherAlertInformation(null, null, null, canada, null, null, null, "45.42", "-75.70");

            // Assert
            combined.Alerts.Should().ContainSingle().Which.Event.Should().Be(expected);
        }

        #endregion

        #region Response Shape Edge Cases

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_ReturnsEmptyWarnings_ForEmptyFeed()
        {
            // Arrange
            using var http = CreateStubClient("""{ "warnings": [] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("austria", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Warnings.Should().BeEmpty();
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_DeserializesAllInfoBlocks()
        {
            // Arrange – one CAP alert carrying a block per language
            var json =
                """
                {
                  "warnings": [
                    {
                      "alert": {
                        "identifier": "multi-1",
                        "info": [
                          { "language": "en-GB", "event": "Rain", "severity": "Minor" },
                          { "language": "fr-FR", "event": "Pluie", "severity": "Minor" }
                        ]
                      }
                    }
                  ]
                }
                """;
            using var http = CreateStubClient(json);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("austria", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            var info = result!.Warnings.Should().ContainSingle().Which.Alert!.Info;
            info.Should().HaveCount(2);
            info![0].Event.Should().Be("Rain");
            info[1].Event.Should().Be("Pluie");
        }

        [Fact]
        public async Task GetMeteoalarmAlertsAsync_ReturnsNull_ForNullJsonBody()
        {
            // Arrange
            using var http = CreateStubClient("null");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetMeteoalarmAlertsAsync("austria", CancellationToken.None, ["Wien"]);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetNwsAlertsAsync_ReturnsEmptyFeatures_WhenNoAlerts()
        {
            // Arrange
            using var http = CreateStubClient("""{ "features": [] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetNwsAlertsAsync("38.89", "-77.03", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().BeEmpty();
        }

        [Fact]
        public async Task GetNwsAlertsAsync_DeserializesAllFeatures()
        {
            // Arrange
            var json =
                """
                {
                  "features": [
                    { "id": "id-1", "properties": { "event": "Tornado Warning", "severity": "Extreme" } },
                    { "id": "id-2", "properties": { "event": "Flash Flood Watch", "severity": "Moderate" } }
                  ]
                }
                """;
            using var http = CreateStubClient(json);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetNwsAlertsAsync("38.89", "-77.03", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().HaveCount(2);
            result.Features![0].Properties!.Event.Should().Be("Tornado Warning");
            result.Features[1].Properties!.Event.Should().Be("Flash Flood Watch");
            result.Features[1].Properties!.Severity.Should().Be("Moderate");
        }

        [Fact]
        public async Task GetGdacsAlertsAsync_ReturnsEmptyFeatures_WhenNoEvents()
        {
            // Arrange
            using var http = CreateStubClient("""{ "features": [] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetGdacsAlertsAsync("35.68", "139.69", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().BeEmpty();
        }

        [Fact]
        public async Task GetGdacsAlertsAsync_DeserializesAllEvents()
        {
            // Arrange – GDACS emits eventid as either a string or a number
            var json =
                """
                {
                  "features": [
                    { "properties": { "eventid": "12345", "eventtype": "EQ", "severity": "Orange" } },
                    { "properties": { "eventid": 67890, "eventtype": "TC", "severity": "Red" } }
                  ]
                }
                """;
            using var http = CreateStubClient(json);
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetGdacsAlertsAsync("35.68", "139.69", CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Features.Should().HaveCount(2);
            result.Features![0].Properties!.EventType.Should().Be("EQ");
            result.Features[0].Properties!.Severity.Should().Be("Orange");
            result.Features[1].Properties!.EventType.Should().Be("TC");
            result.Features[1].Properties!.Severity.Should().Be("Red");
        }

        [Fact]
        public async Task GetBomAlertsAsync_ReturnsEmptyData_ForEmptyFeed()
        {
            // Arrange
            using var http = CreateStubClient("""{ "data": [] }""");
            var service = new WeatherAlertService(http, NullLogger<WeatherAlertService>.Instance);

            // Act
            var result = await service.GetBomAlertsAsync(CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Data.Should().BeEmpty();
        }

        #endregion

        private static HttpClient CreateStubClient(string body)
            => new(new DelegatingHandlerStub(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            }));

        private sealed class QueuedResponseHandler : HttpMessageHandler
        {
            private readonly Queue<HttpResponseMessage> _responses;

            public QueuedResponseHandler(Queue<HttpResponseMessage> responses)
            {
                _responses = responses;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_responses.Dequeue());
            }
        }
    }
}
