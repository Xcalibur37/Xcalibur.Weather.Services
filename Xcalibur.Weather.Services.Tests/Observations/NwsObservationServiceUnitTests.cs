using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using RichardSzalay.MockHttp;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests.Observations
{
    /// <summary>
    /// Unit tests for the <see cref="NwsObservationService"/> class.
    /// </summary>
    public sealed class NwsObservationServiceUnitTests
    {
        private readonly ILogger _logger;

        // Coordinates used throughout — Denver, CO
        private const double Lat = 39.7392;
        private const double Lon = -104.9903;

        private const string PointsUrl = "https://api.weather.gov/points/*";
        private const string StationObsUrl = "https://api.weather.gov/stations/KDEN/observations/latest";

        public NwsObservationServiceUnitTests()
        {
            var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
            _logger = loggerFactory.CreateLogger<NwsObservationServiceUnitTests>();
        }

        private static string PointsJson(string stationsUrl) => $$"""
            {
                "properties": {
                    "observationStations": "{{stationsUrl}}"
                }
            }
            """;

        private static string StationsJson(string stationId = "KDEN") => $$"""
            {
                "features": [
                    {
                        "id": "https://api.weather.gov/stations/{{stationId}}",
                        "properties": {
                            "stationIdentifier": "{{stationId}}",
                            "name": "Denver International Airport",
                            "elevation": { "value": 1655.0, "unitCode": "wmoUnit:m" },
                            "distance": { "value": 14200.0, "unitCode": "wmoUnit:m" }
                        },
                        "geometry": {
                            "type": "Point",
                            "coordinates": [-104.6567, 39.8561]
                        }
                    }
                ]
            }
            """;

        private static string ObservationJson() => """
            {
                "properties": {
                    "timestamp": "2025-08-01T18:00:00+00:00",
                    "textDescription": "Partly Cloudy",
                    "temperature": { "value": 22.5, "unitCode": "wmoUnit:degC" },
                    "dewpoint": { "value": 8.3, "unitCode": "wmoUnit:degC" },
                    "relativeHumidity": { "value": 40.0, "unitCode": "wmoUnit:percent" },
                    "windDirection": { "value": 270.0, "unitCode": "wmoUnit:degree_(angle)" },
                    "windSpeed": { "value": 20.0, "unitCode": "wmoUnit:km_h-1" },
                    "windGust": { "value": 35.0, "unitCode": "wmoUnit:km_h-1" },
                    "seaLevelPressure": { "value": 102000.0, "unitCode": "wmoUnit:Pa" },
                    "visibility": { "value": 16093.0, "unitCode": "wmoUnit:m" },
                    "precipitationLastHour": { "value": 0.0, "unitCode": "wmoUnit:m" },
                    "precipitationLast3Hours": { "value": 0.001, "unitCode": "wmoUnit:m" },
                    "precipitationLast6Hours": { "value": 0.002, "unitCode": "wmoUnit:m" },
                    "cloudLayers": [
                        { "amount": "FEW", "base": { "value": 3000 } },
                        { "amount": "SCT", "base": { "value": 5000 } }
                    ]
                }
            }
            """;

        #region Success path

        [Fact]
        public async Task GetObservationAsync_WithValidResponses_MapsAllFields()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", ObservationJson());

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("KDEN");
            result.StationName.Should().Be("Denver International Airport");
            result.Latitude.Should().BeApproximately(39.8561, 0.001);
            result.Longitude.Should().BeApproximately(-104.6567, 0.001);
            result.ElevationMeters.Should().BeApproximately(1655.0, 0.1);
            result.TemperatureCelsius.Should().BeApproximately(22.5, 0.001);
            result.DewPointCelsius.Should().BeApproximately(8.3, 0.001);
            result.RelativeHumidity.Should().BeApproximately(40.0, 0.001);
            result.WindSpeedKmh.Should().BeApproximately(20.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(270.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(35.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1020.0, 0.1);   // 102000 Pa / 100
            result.VisibilityKm.Should().BeApproximately(16.093, 0.001);
            result.PrecipitationLastHourMm.Should().BeApproximately(0.0, 0.001);
            result.PrecipitationLast3HoursMm.Should().BeApproximately(1.0, 0.001);  // 0.001 m * 1000
            result.PrecipitationLast6HoursMm.Should().BeApproximately(2.0, 0.001);
            result.Conditions.Should().Be("Partly Cloudy");
            result.CloudCover.Should().Be("Scattered");
            result.Region.Should().Be(WeatherRegion.UnitedStates);
            result.Source.Should().Be("NWS");
            result.DistanceKm.Should().BeApproximately(14.2, 0.1);  // 14200 m / 1000
        }

        [Fact]
        public async Task GetObservationAsync_WithOvercastLayer_ReturnsOvercast()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            const string ovcObs = """
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "textDescription": "Overcast",
                        "temperature": { "value": 10.0, "unitCode": "wmoUnit:degC" },
                        "cloudLayers": [
                            { "amount": "OVC", "base": { "value": 800 } }
                        ]
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", ovcObs);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCover.Should().Be("Overcast");
        }

        [Fact]
        public async Task GetObservationAsync_WithClearLayer_ReturnsClear()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            const string clrObs = """
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 15.0, "unitCode": "wmoUnit:degC" },
                        "cloudLayers": [
                            { "amount": "CLR", "base": { "value": 0 } }
                        ]
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", clrObs);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCover.Should().Be("Clear");
        }

        [Fact]
        public async Task GetObservationAsync_WithNoCloudLayers_ReturnsNullCloudCover()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            const string noCloudObs = """
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 15.0, "unitCode": "wmoUnit:degC" },
                        "cloudLayers": []
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", noCloudObs);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCover.Should().BeNull();
        }

        [Theory]
        [InlineData("""[{ "intensity": "light", "weather": "rain", "rawString": "-RA" }, { "weather": "fog_mist", "rawString": "BR" }]""", 61)]
        [InlineData("""[{ "weather": "thunderstorms", "rawString": "TSRA" }]""", 95)]
        [InlineData("[]", 1)]
        public async Task GetObservationAsync_DecodesPresentWeatherOrSkyState(string presentWeather, int expectedCode)
        {
            var result = await GetWithObservationAsync($$"""
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 15.0, "unitCode": "wmoUnit:degC" },
                        "presentWeather": {{presentWeather}},
                        "cloudLayers": [
                            { "amount": "FEW", "base": { "value": 900 } },
                            { "amount": "SCT", "base": { "value": 3000 } }
                        ]
                    }
                }
                """);

            result.Should().NotBeNull();
            result!.CloudCoverPercent.Should().Be(43.75);
            result.WeatherCode.Should().Be(expectedCode);
        }

        [Fact]
        public async Task GetObservationAsync_WithoutPresentWeatherField_LeavesWeatherCodeUnknown()
        {
            var result = await GetWithObservationAsync("""
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 15.0, "unitCode": "wmoUnit:degC" },
                        "cloudLayers": [ { "amount": "OVC", "base": { "value": 900 } } ]
                    }
                }
                """);

            result.Should().NotBeNull();
            result!.CloudCoverPercent.Should().Be(100);
            result.WeatherCode.Should().BeNull();
        }

        private async Task<WeatherObservation?> GetWithObservationAsync(string observationJson)
        {
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", observationJson);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);
            return await service.GetAsync(Lat, Lon, CancellationToken.None);
        }

        #endregion

        #region Points step failures

        [Fact]
        public async Task GetObservationAsync_WhenPointsReturns404_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond(HttpStatusCode.NotFound);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetObservationAsync_WhenPointsMalformedJson_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/json", "{ bad json }");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetObservationAsync_WhenPointsReturnsNoStationsUrl_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/json", """{ "properties": {} }""");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Stations step failures

        [Fact]
        public async Task GetObservationAsync_WhenStationsReturns500_ReturnsNull()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond(HttpStatusCode.InternalServerError);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetObservationAsync_WhenStationsEmpty_ReturnsNull()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/json", """{ "features": [] }""");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Observation step failures

        [Fact]
        public async Task GetObservationAsync_WhenObservationReturns404_ReturnsNull()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond(HttpStatusCode.NotFound);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetObservationAsync_WhenObservationMalformedJson_ReturnsNull()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/json", "not json");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Station cache

        [Fact]
        public async Task GetObservationAsync_ReusesStationListForSameLocation()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            var points = mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            var stations = mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            var observation = mockHttp.When(StationObsUrl).Respond("application/geo+json", ObservationJson());

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var first = await service.GetAsync(Lat, Lon, CancellationToken.None);
            var second = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — the observation is fetched each time; the points and stations lookups only once
            first.Should().NotBeNull();
            second.Should().NotBeNull();
            second!.StationId.Should().Be("KDEN");
            mockHttp.GetMatchCount(points).Should().Be(1);
            mockHttp.GetMatchCount(stations).Should().Be(1);
            mockHttp.GetMatchCount(observation).Should().Be(2);
        }

        [Fact]
        public async Task GetObservationAsync_RefreshesStationList_AfterCacheExpires()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            var points = mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", ObservationJson());

            var time = new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 18, 30, 0, TimeSpan.Zero));
            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger, time);

            // Act
            var first = await service.GetAsync(Lat, Lon, CancellationToken.None);
            time.Advance(TimeSpan.FromHours(25));
            var second = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            first.Should().NotBeNull();
            second.Should().NotBeNull();
            mockHttp.GetMatchCount(points).Should().Be(2);
        }

        [Fact]
        public async Task GetObservationAsync_WhenStationListIsEmpty_DoesNotCacheIt()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";

            var mockHttp = new MockHttpMessageHandler();
            var points = mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", """{ "features": [] }""");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var first = await service.GetAsync(Lat, Lon, CancellationToken.None);
            var second = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            first.Should().BeNull();
            second.Should().BeNull();
            mockHttp.GetMatchCount(points).Should().Be(2);
        }

        #endregion

        #region Quality control

        [Theory]
        [InlineData("X", false)]   // rejected
        [InlineData("Q", false)]   // questioned
        [InlineData("B", false)]   // subjective bad
        [InlineData("V", true)]    // verified
        [InlineData("C", true)]    // coarse pass
        [InlineData("S", true)]    // screened
        [InlineData("G", true)]    // subjective good
        [InlineData("Z", true)]    // preliminary
        public async Task GetObservationAsync_AppliesMadisQualityControl(string flag, bool accepted)
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            var observationJson = $$"""
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 22.5, "qualityControl": "V" },
                        "dewpoint": { "value": 8.3, "qualityControl": "{{flag}}" },
                        "relativeHumidity": { "value": 40.0, "qualityControl": "{{flag}}" },
                        "windDirection": { "value": 270.0, "qualityControl": "{{flag}}" },
                        "windSpeed": { "value": 20.0, "qualityControl": "{{flag}}" },
                        "seaLevelPressure": { "value": 102000.0, "qualityControl": "{{flag}}" },
                        "visibility": { "value": 16093.0, "qualityControl": "{{flag}}" }
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", observationJson);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(22.5, 0.001);
            if (accepted)
            {
                result.DewPointCelsius.Should().BeApproximately(8.3, 0.001);
                result.RelativeHumidity.Should().BeApproximately(40.0, 0.001);
                result.WindDirectionDegrees.Should().BeApproximately(270.0, 0.001);
                result.WindSpeedKmh.Should().BeApproximately(20.0, 0.001);
                result.PressureHpa.Should().BeApproximately(1020.0, 0.1);
                result.VisibilityKm.Should().BeApproximately(16.093, 0.001);
            }
            else
            {
                result.DewPointCelsius.Should().BeNull();
                result.RelativeHumidity.Should().BeNull();
                result.WindDirectionDegrees.Should().BeNull();
                result.WindSpeedKmh.Should().BeNull();
                result.PressureHpa.Should().BeNull();
                result.VisibilityKm.Should().BeNull();
            }
        }

        [Fact]
        public async Task GetObservationAsync_WhenSeaLevelPressureHasNoValue_UsesBarometricPressure()
        {
            // Arrange — as published by most ASOS stations: seaLevelPressure present but null
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            const string observationJson = """
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 22.5, "qualityControl": "V" },
                        "barometricPressure": { "value": 102743.03, "qualityControl": "V" },
                        "seaLevelPressure": { "value": null, "qualityControl": "Z" }
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", observationJson);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.PressureHpa.Should().BeApproximately(1027.43, 0.01);
        }

        [Fact]
        public async Task GetObservationAsync_WhenSeaLevelPressureFailsQualityControl_UsesBarometricPressure()
        {
            // Arrange
            const string stationsListUrl = "https://api.weather.gov/stations/KDEN/list";
            const string observationJson = """
                {
                    "properties": {
                        "timestamp": "2025-08-01T18:00:00+00:00",
                        "temperature": { "value": 22.5, "qualityControl": "V" },
                        "barometricPressure": { "value": 101500.0, "qualityControl": "V" },
                        "seaLevelPressure": { "value": 110000.0, "qualityControl": "X" }
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/geo+json", PointsJson(stationsListUrl));
            mockHttp.When(stationsListUrl).Respond("application/geo+json", StationsJson());
            mockHttp.When(StationObsUrl).Respond("application/geo+json", observationJson);

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.PressureHpa.Should().BeApproximately(1015.0, 0.01);
        }

        #endregion

        #region Cancellation

        [Fact]
        public async Task GetObservationAsync_WhenCancelled_ReturnsNull()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(PointsUrl).Respond("application/json", "{}");

            var service = new NwsObservationService(mockHttp.ToHttpClient(), _logger);

            // Act
            var result = await service.GetAsync(Lat, Lon, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion
    }
}
