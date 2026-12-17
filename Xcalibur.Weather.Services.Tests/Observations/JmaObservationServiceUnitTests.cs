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
    /// Unit tests for <see cref="JmaObservationService"/> with mocked HTTP responses.
    /// Covers the three-step JMA AMeDAS flow: latest_time → amedastable → map snapshot,
    /// plus nearest-station selection, field mapping, dew-point derivation, wind conversion,
    /// and METAR fallback paths.
    /// </summary>
    public sealed class JmaObservationServiceUnitTests
    {
        private readonly ILogger _logger;

        // Coordinates used throughout — Tokyo
        private const double Lat = 35.6762;
        private const double Lon = 139.6503;

        private const string LatestTimeUrl = "https://www.jma.go.jp/bosai/amedas/data/latest_time.txt";
        private const string StationTableUrl = "https://www.jma.go.jp/bosai/amedas/const/amedastable.json";
        private const string MapDataUrl = "https://www.jma.go.jp/bosai/amedas/data/map/*";
        private const string MetarUrl = "https://aviationweather.gov/api/data/metar*";

        // Snapshot URLs for latest_time 18:40 JST: the 10-minute snapshot and the hourly one (present weather)
        private const string TenMinuteSnapshotUrl = "https://www.jma.go.jp/bosai/amedas/data/map/20250801184000.json";
        private const string HourlySnapshotUrl = "https://www.jma.go.jp/bosai/amedas/data/map/20250801180000.json";

        public JmaObservationServiceUnitTests()
        {
            var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
            _logger = loggerFactory.CreateLogger<JmaObservationServiceUnitTests>();
        }

        // latest_time.txt — returns ISO-8601 datetime
        private const string LatestTimeResponse = "2025-08-01T18:40:00+09:00";

        // Station table with two stations: one close (Tokyo), one far (Sapporo)
        private const string StationTableJson = """
            {
                "44132": {
                    "type": "A",
                    "elems": "11111",
                    "lat": [35, 41.4],
                    "lon": [139, 45.0],
                    "alt": 25.0,
                    "enName": "Tokyo"
                },
                "14163": {
                    "type": "A",
                    "elems": "11111",
                    "lat": [43, 3.6],
                    "lon": [141, 19.2],
                    "alt": 17.0,
                    "enName": "Sapporo"
                }
            }
            """;

        // Map snapshot — only Tokyo has temperature data; Sapporo has none
        private static string MapDataJson(
            double temp = 28.4, double humidity = 70.0,
            double pressure = 1007.5, double normalPressure = 1012.0,
            double wind = 3.5, int windDir = 5,     // E = 90°
            double maxWind = 6.2, int maxWindDir = 5,
            double precip1h = 1.2, double precip3h = 3.4, string? weather = null) => $$"""
            {
                "44132": {
                    {{WeatherElement(weather)}}
                    "temp": [{{temp}}, 0],
                    "humidity": [{{humidity}}, 0],
                    "pressure": [{{pressure}}, 0],
                    "normalPressure": [{{normalPressure}}, 0],
                    "wind": [{{wind}}, 0],
                    "windDirection": [{{windDir}}, 0],
                    "maxWind": [{{maxWind}}, 0],
                    "maxWindDirection": [{{maxWindDir}}, 0],
                    "precipitation1h": [{{precip1h}}, 0],
                    "precipitation3h": [{{precip3h}}, 0]
                },
                "14163": {
                    "temp": [null, 9]
                }
            }
            """;

        private static string WeatherElement(string? weather) =>
            weather is null ? string.Empty : "\"weather\": [" + weather + ", 0],";

        private static string MetarJson(long obsTime = 1753992000) => $$"""
            [
                {
                    "icaoId": "RJTT",
                    "name": "Tokyo Haneda",
                    "lat": 35.5494,
                    "lon": 139.7798,
                    "temp": 27.0,
                    "dewp": 18.0,
                    "wdir": 90.0,
                    "wspd": 8.0,
                    "slp": 1013.0,
                    "visib": "6",
                    "obsTime": {{obsTime}}
                }
            ]
            """;

        private MetarObservationService BuildMetarService(MockHttpMessageHandler mock) =>
            new(mock.ToHttpClient(), _logger);

        private static void SetupFullJmaResponses(MockHttpMessageHandler mock, string? mapData = null)
        {
            mock.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mock.When(StationTableUrl).Respond("application/json", StationTableJson);
            mock.When(MapDataUrl).Respond("application/json", mapData ?? MapDataJson());
        }

        #region Success path

        [Fact]
        public async Task GetObservationAsync_WithValidResponses_MapsAllFields()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp);

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("44132");
            result.StationName.Should().Be("Tokyo");

            // Coordinates decoded from [35, 41.4] and [139, 45.0]:
            //   lat = 35 + 41.4/60 ≈ 35.69; lon = 139 + 45.0/60 = 139.75
            result.Latitude.Should().BeApproximately(35.69, 0.01);
            result.Longitude.Should().BeApproximately(139.75, 0.01);
            result.ElevationMeters.Should().BeApproximately(25.0, 0.1);

            result.TemperatureCelsius.Should().BeApproximately(28.4, 0.001);
            result.RelativeHumidity.Should().BeApproximately(70.0, 0.001);

            // Dew point derived from temp=28.4, rh=70 — should be roughly 22°C
            result.DewPointCelsius.Should().NotBeNull();
            result.DewPointCelsius!.Value.Should().BeInRange(20.0, 25.0);

            // Pressure: normalPressure preferred over pressure
            result.PressureHpa.Should().BeApproximately(1012.0, 0.01);

            // Wind: 3.5 m/s → 12.6 km/h
            result.WindSpeedKmh.Should().BeApproximately(12.6, 0.1);

            // Wind direction: sector 5 (E) → 90°
            result.WindDirectionDegrees.Should().BeApproximately(90.0, 0.001);

            // Gust: 6.2 m/s → 22.32 km/h
            result.WindGustKmh.Should().BeApproximately(22.32, 0.1);

            result.PrecipitationLastHourMm.Should().BeApproximately(1.2, 0.001);
            result.PrecipitationLast3HoursMm.Should().BeApproximately(3.4, 0.001);

            result.Timestamp.Should().NotBeNull();
            result.Timestamp!.Value.Should().Be(new DateTimeOffset(2025, 8, 1, 18, 40, 0, TimeSpan.FromHours(9)));

            result.Region.Should().Be(WeatherRegion.Japan);
            result.Source.Should().Be("JMA");
            result.DistanceKm.Should().BeGreaterThanOrEqualTo(0);
        }

        [Fact]
        public async Task GetObservationAsync_SelectsNearestStationWithTemperature()
        {
            // Arrange — Sapporo has null temp so only Tokyo should be candidate
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp);

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("44132");
        }

        [Fact]
        public async Task GetObservationAsync_WithCalmWind_ReturnsNullWindDirection()
        {
            // Arrange — wind direction sector 0 = calm/variable
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, MapDataJson(windDir: 0));

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindDirectionDegrees.Should().BeNull();
        }

        [Theory]
        [InlineData(1, 0.0)]     // N
        [InlineData(9, 180.0)]   // S
        [InlineData(13, 270.0)]  // W
        [InlineData(5, 90.0)]    // E
        [InlineData(16, 337.5)]  // NNW
        public async Task GetObservationAsync_WindSectors_MappedToCorrectDegrees(int sector, double expectedDeg)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, MapDataJson(windDir: sector));

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindDirectionDegrees.Should().BeApproximately(expectedDeg, 0.001);
        }

        [Fact]
        public async Task GetObservationAsync_DoesNotSubstituteStationPressureWhenNormalPressureNull()
        {
            // Arrange — normalPressure not present in map data for this station
            const string mapJson = """
                {
                    "44132": {
                        "temp": [25.0, 0],
                        "pressure": [995.5, 0]
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            mockHttp.When(MapDataUrl).Respond("application/json", mapJson);

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — station pressure is not comparable to sea-level pressure, so it is not used
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(25.0, 0.001);
            result.PressureHpa.Should().BeNull();
        }

        [Fact]
        public async Task GetObservationAsync_DewPointDerivedFromTempAndHumidity()
        {
            // Arrange — temp=20°C, humidity=50% → dew point ≈ 9.3°C
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, MapDataJson(temp: 20.0, humidity: 50.0));

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.DewPointCelsius.Should().NotBeNull();
            result.DewPointCelsius!.Value.Should().BeInRange(7.0, 12.0);
        }

        #endregion

        #region METAR fallback paths

        [Fact]
        public async Task GetObservationAsync_WhenAmedasIsFresh_KeepsJmaAndFillsMissingFieldsFromMetar()
        {
            // Arrange — snapshot is 2025-08-01T09:00Z; "now" is 10:00Z; METAR (RJTT, ~18 km) observed at 09:50Z
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp);
            var metarHttp = new MockHttpMessageHandler();
            var metarRequest = metarHttp.When(MetarUrl).Respond("application/json", MetarJson(1754041800));

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(metarHttp),
                new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 10, 0, 0, TimeSpan.Zero)));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — AMeDAS values are kept; only visibility (which AMeDAS lacks) comes from METAR
            result.Should().NotBeNull();
            result!.Source.Should().Be("JMA");
            result.StationId.Should().Be("44132");
            result.TemperatureCelsius.Should().BeApproximately(28.4, 0.001);
            result.PressureHpa.Should().BeApproximately(1012.0, 0.01);
            result.WindSpeedKmh.Should().BeApproximately(12.6, 0.1);
            result.VisibilityKm.Should().BeApproximately(9.66, 0.01);
            metarHttp.GetMatchCount(metarRequest).Should().Be(1);

            var contribution = result.SupplementalSources.Should().ContainSingle().Subject;
            contribution.Source.Should().Be("METAR");
            contribution.StationId.Should().Be("RJTT");
            contribution.Fields.Should().Equal(nameof(WeatherObservation.VisibilityKm));
        }

        [Fact]
        public async Task GetObservationAsync_WhenAmedasIsFreshAndMetarFails_ReturnsJmaUnsupplemented()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp);
            var metarHttp = new MockHttpMessageHandler();
            metarHttp.When(MetarUrl).Respond(HttpStatusCode.InternalServerError);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(metarHttp),
                new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 10, 0, 0, TimeSpan.Zero)));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("JMA");
            result.VisibilityKm.Should().BeNull();
            result.SupplementalSources.Should().BeEmpty();
        }

        [Fact]
        public async Task GetObservationAsync_WhenNearestStationLacksPressure_FillsItFromNearbyStation()
        {
            // Arrange — Nerima-like station (~2 km) reports no sea-level pressure; Tokyo (~9 km) does
            const string stationTable = """
                {
                    "44132": { "type": "A", "elems": "11111", "lat": [35, 41.4], "lon": [139, 45.0], "alt": 25.0, "enName": "Tokyo" },
                    "44071": { "type": "B", "elems": "11110", "lat": [35, 40.0], "lon": [139, 40.0], "alt": 38.0, "enName": "Nerima" }
                }
                """;
            const string mapData = """
                {
                    "44132": {
                        "temp": [28.4, 0], "humidity": [70.0, 0], "normalPressure": [1012.0, 0],
                        "wind": [3.5, 0], "windDirection": [5, 0]
                    },
                    "44071": {
                        "temp": [29.1, 0], "humidity": [66.0, 0],
                        "wind": [2.0, 0], "windDirection": [9, 0]
                    }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", stationTable);
            mockHttp.When(MapDataUrl).Respond("application/json", mapData);
            var metarHttp = new MockHttpMessageHandler();
            metarHttp.When(MetarUrl).Respond(HttpStatusCode.InternalServerError);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(metarHttp),
                new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 10, 0, 0, TimeSpan.Zero)));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — the nearer station keeps its own temperature and wind; only pressure is borrowed
            result.Should().NotBeNull();
            result!.StationId.Should().Be("44071");
            result.TemperatureCelsius.Should().BeApproximately(29.1, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(180.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1012.0, 0.01);

            var contribution = result.SupplementalSources.Should().ContainSingle().Subject;
            contribution.StationId.Should().Be("44132");
            contribution.Fields.Should().Equal(nameof(WeatherObservation.PressureHpa));
        }

        [Fact]
        public async Task GetObservationAsync_WhenAmedasIsStaleAndMetarIsFresh_ReturnsMetar()
        {
            // Arrange — snapshot is 2025-08-01T09:40Z; "now" is 15:00Z; METAR observed at 14:50Z
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp);
            var metarHttp = new MockHttpMessageHandler();
            metarHttp.When(MetarUrl).Respond("application/json", MetarJson(1754059800));

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(metarHttp),
                new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 15, 0, 0, TimeSpan.Zero)));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
            result.StationId.Should().Be("RJTT");
        }

        [Fact]
        public async Task GetObservationAsync_WhenLatestTimeFails_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond(HttpStatusCode.ServiceUnavailable);
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
            result.StationId.Should().Be("RJTT");
        }

        [Fact]
        public async Task GetObservationAsync_WhenLatestTimeMalformed_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", "not-a-date");
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
        }

        [Fact]
        public async Task GetObservationAsync_WhenStationTableFails_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond(HttpStatusCode.NotFound);
            mockHttp.When(MapDataUrl).Respond("application/json", MapDataJson());
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
        }

        [Fact]
        public async Task GetObservationAsync_WhenMapDataFails_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            mockHttp.When(MapDataUrl).Respond(HttpStatusCode.NotFound);
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
        }

        [Fact]
        public async Task GetObservationAsync_WhenNoStationHasTemperature_FallsBackToMetar()
        {
            // Arrange — all stations have null temp
            const string noTempMap = """
                {
                    "44132": { "temp": [null, 9] },
                    "14163": { "temp": [null, 9] }
                }
                """;

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            mockHttp.When(MapDataUrl).Respond("application/json", noTempMap);
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
        }

        [Fact]
        public async Task GetObservationAsync_WhenAllFail_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond(HttpStatusCode.ServiceUnavailable);
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.ServiceUnavailable);

            var metar = BuildMetarService(mockHttp);
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Cancellation

        [Fact]
        public async Task GetObservationAsync_WhenCancelled_ReturnsNull()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Present weather

        [Theory]
        [InlineData("0", 1)]     // fine
        [InlineData("1", 3)]     // cloudy
        [InlineData("3", 45)]    // fog
        [InlineData("7", 63)]    // rain
        [InlineData("8", 67)]    // freezing rain
        [InlineData("10", 73)]   // snow
        [InlineData("13", 81)]   // rain showers
        [InlineData("16", 95)]   // thunder
        public async Task GetObservationAsync_DecodesWeather(string weather, int expected)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, MapDataJson(weather: weather));

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("null")]
        [InlineData("2")]    // haze has no matching code
        [InlineData("30")]   // weather unknown
        [InlineData("31")]   // missing
        public async Task GetObservationAsync_WithoutDecodableWeather_LeavesWeatherCodeUnknown(string? weather)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, MapDataJson(weather: weather));

            var metar = BuildMetarService(new MockHttpMessageHandler());
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, metar);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().BeNull();
        }

        #endregion

        #region Snapshots and caching

        private const string TokyoWithoutWeather = """
            { "44132": { "temp": [12.0, 0], "humidity": [60.0, 0], "normalPressure": [1015.0, 0] } }
            """;

        private const string TokyoHourlyWithRain = """
            { "44132": { "temp": [11.0, 0], "humidity": [65.0, 0], "normalPressure": [1014.0, 0], "weather": [7, 0] } }
            """;

        [Fact]
        public async Task GetObservationAsync_UsesTenMinuteSnapshot_WithPresentWeatherFromHourlySnapshot()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            var tenMinute = mockHttp.When(TenMinuteSnapshotUrl).Respond("application/json", TokyoWithoutWeather);
            var hourly = mockHttp.When(HourlySnapshotUrl).Respond("application/json", TokyoHourlyWithRain);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — measurements come from the 10-minute snapshot; only present weather from the hourly one
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(12.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1015.0, 0.01);
            result.WeatherCode.Should().Be(63);
            result.Timestamp.Should().Be(new DateTimeOffset(2025, 8, 1, 18, 40, 0, TimeSpan.FromHours(9)));
            mockHttp.GetMatchCount(tenMinute).Should().Be(1);
            mockHttp.GetMatchCount(hourly).Should().Be(1);
        }

        [Fact]
        public async Task GetObservationAsync_OnTheHour_FetchesSingleSnapshot()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", "2025-08-01T18:00:00+09:00");
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            var snapshot = mockHttp.When(MapDataUrl).Respond("application/json", TokyoHourlyWithRain);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().Be(63);
            mockHttp.GetMatchCount(snapshot).Should().Be(1);
        }

        [Fact]
        public async Task GetObservationAsync_WhenTenMinuteSnapshotFails_UsesHourlySnapshot()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            mockHttp.When(TenMinuteSnapshotUrl).Respond(HttpStatusCode.NotFound);
            mockHttp.When(HourlySnapshotUrl).Respond("application/json", TokyoHourlyWithRain);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("JMA");
            result.TemperatureCelsius.Should().BeApproximately(11.0, 0.001);
            result.WeatherCode.Should().Be(63);
            result.Timestamp.Should().Be(new DateTimeOffset(2025, 8, 1, 18, 0, 0, TimeSpan.FromHours(9)));
        }

        [Fact]
        public async Task GetObservationAsync_ReusesStationTableAndHourlySnapshot_WithinTheHour()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            var latestTime = mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            var stationTable = mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            var tenMinute = mockHttp.When(TenMinuteSnapshotUrl).Respond("application/json", TokyoWithoutWeather);
            var hourly = mockHttp.When(HourlySnapshotUrl).Respond("application/json", TokyoHourlyWithRain);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var first = await service.GetAsync(Lat, Lon, CancellationToken.None);
            var second = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — the latest snapshot is fetched each time; the station table and hourly snapshot only once
            first.Should().NotBeNull();
            second.Should().NotBeNull();
            second!.WeatherCode.Should().Be(63);
            mockHttp.GetMatchCount(latestTime).Should().Be(2);
            mockHttp.GetMatchCount(tenMinute).Should().Be(2);
            mockHttp.GetMatchCount(stationTable).Should().Be(1);
            mockHttp.GetMatchCount(hourly).Should().Be(1);
        }

        [Fact]
        public async Task GetObservationAsync_RefreshesStationTable_AfterCacheExpires()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            var stationTable = mockHttp.When(StationTableUrl).Respond("application/json", StationTableJson);
            mockHttp.When(MapDataUrl).Respond("application/json", MapDataJson());

            var time = new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 10, 0, 0, TimeSpan.Zero));
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()), time);

            // Act
            var first = await service.GetAsync(Lat, Lon, CancellationToken.None);
            time.Advance(TimeSpan.FromHours(1));
            var second = await service.GetAsync(Lat, Lon, CancellationToken.None);
            time.Advance(TimeSpan.FromHours(24));
            var third = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            first.Should().NotBeNull();
            second.Should().NotBeNull();
            third.Should().NotBeNull();
            mockHttp.GetMatchCount(stationTable).Should().Be(2);
        }

        [Fact]
        public async Task GetObservationAsync_WhenStationTableRefreshFails_UsesCachedTable()
        {
            // Arrange — the first station table request succeeds, later ones fail
            var stationTableRequests = 0;
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(LatestTimeUrl).Respond("text/plain", LatestTimeResponse);
            mockHttp.When(StationTableUrl).Respond(_ => ++stationTableRequests == 1
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(StationTableJson) }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            mockHttp.When(MapDataUrl).Respond("application/json", MapDataJson());

            var time = new FakeTimeProvider(new DateTimeOffset(2025, 8, 1, 10, 0, 0, TimeSpan.Zero));
            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()), time);

            // Act
            await service.GetAsync(Lat, Lon, CancellationToken.None);
            time.Advance(TimeSpan.FromHours(25));
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("JMA");
            result.StationId.Should().Be("44132");
            stationTableRequests.Should().Be(2);
        }

        #endregion

        #region Quality flags and visibility

        [Theory]
        [InlineData(0, true)]    // normal
        [InlineData(1, true)]    // quasi-normal
        [InlineData(2, false)]   // highly questionable
        [InlineData(3, false)]   // highly questionable
        [InlineData(4, false)]   // insufficient data
        [InlineData(5, false)]   // station suspended
        [InlineData(6, false)]   // missing
        public async Task GetObservationAsync_AppliesQualityFlags(int flag, bool accepted)
        {
            // Arrange
            var mapData = $$"""
                { "44132": { "temp": [12.0, 0], "humidity": [60.0, {{flag}}], "normalPressure": [1015.0, {{flag}}],
                             "wind": [3.0, {{flag}}], "windDirection": [9, {{flag}}], "precipitation1h": [0.5, {{flag}}] } }
                """;
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, mapData);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(12.0, 0.001);
            if (accepted)
            {
                result.RelativeHumidity.Should().BeApproximately(60.0, 0.001);
                result.DewPointCelsius.Should().NotBeNull();
                result.PressureHpa.Should().BeApproximately(1015.0, 0.01);
                result.WindSpeedKmh.Should().BeApproximately(10.8, 0.01);
                result.WindDirectionDegrees.Should().BeApproximately(180.0, 0.001);
                result.PrecipitationLastHourMm.Should().BeApproximately(0.5, 0.001);
            }
            else
            {
                result.RelativeHumidity.Should().BeNull();
                result.DewPointCelsius.Should().BeNull();
                result.PressureHpa.Should().BeNull();
                result.WindSpeedKmh.Should().BeNull();
                result.WindDirectionDegrees.Should().BeNull();
                result.PrecipitationLastHourMm.Should().BeNull();
            }
        }

        [Fact]
        public async Task GetObservationAsync_SkipsStationWhoseTemperatureIsFlagged()
        {
            // Arrange — Tokyo's temperature is flagged as missing; Sapporo's is valid
            const string mapData = """
                {
                    "44132": { "temp": [12.0, 6] },
                    "14163": { "temp": [2.0, 0] }
                }
                """;
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, mapData);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("14163");
            result.TemperatureCelsius.Should().BeApproximately(2.0, 0.001);
        }

        [Fact]
        public async Task GetObservationAsync_ConvertsVisibilityFromMetres()
        {
            // Arrange
            const string mapData = """
                { "44132": { "temp": [12.0, 0], "visibility": [8780, 0] } }
                """;
            var mockHttp = new MockHttpMessageHandler();
            SetupFullJmaResponses(mockHttp, mapData);

            var service = new JmaObservationService(mockHttp.ToHttpClient(), _logger, BuildMetarService(new MockHttpMessageHandler()));

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.VisibilityKm.Should().BeApproximately(8.78, 0.001);
        }

        #endregion
    }
}
