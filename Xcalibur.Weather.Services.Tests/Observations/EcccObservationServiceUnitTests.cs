using System.Globalization;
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
    /// Unit tests for <see cref="EcccObservationService"/> with mocked HTTP responses.
    /// Covers the OGC API query, QA filtering, newest-record-per-station, nearest-station selection,
    /// field mapping, and error paths.
    /// </summary>
    public sealed class EcccObservationServiceUnitTests
    {
        private readonly ILogger _logger;

        // Coordinates used throughout — Toronto, ON
        private const double Lat = 43.6532;
        private const double Lon = -79.3832;

        private const string SwobUrl = "https://api.weather.gc.ca/collections/swob-realtime*";

        private static readonly DateTimeOffset Now = new(2025, 8, 1, 18, 30, 0, TimeSpan.Zero);

        public EcccObservationServiceUnitTests()
        {
            var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
            _logger = loggerFactory.CreateLogger<EcccObservationServiceUnitTests>();
        }

        /// <summary>
        /// Builds a single SWOB feature using the OGC API field names.
        /// </summary>
        private static string Feature(
            string mscId = "6158731",
            string? icaoId = "CYYZ",
            string stationName = "Toronto Pearson Intl",
            double lat = 43.6772, double lon = -79.6306, double elev = 173.4,
            string obsTime = "2025-08-01T18:00:00.000Z",
            double? airTemp = 18.5, double airTempQa = 100,
            double? dewpoint = 10.2,
            double? relHum = 56.0,
            double? windSpd10 = 15.0, double? windDir10 = 240.0,
            double? windSpd2 = null, double? windDir2 = null,
            double? windSpd1 = null, double? windDir1 = null, double windQa1 = 100,
            double? gust10 = 28.0, double? maxSpd10 = null,
            double? mslp = 1016.0, double mslpQa = 100,
            double? visibility = 12.0,
            double? cloudPercent = 50,
            double? precip1h = 0.4, double? rain1h = null,
            double? precip3h = 1.2, double? precip6h = 2.5,
            int? presentWeather1 = null, int? presentWeather2 = null,
            int? cloudLayer1 = null, int? cloudLayer2 = null)
        {
            static string N(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "null";
            var icao = icaoId is null ? "null" : $"\"{icaoId}\"";

            return $$"""
                {
                    "type": "Feature",
                    "properties": {
                        "msc_id-value": "{{mscId}}",
                        "icao_stn_id-value": {{icao}},
                        "stn_nam-value": "{{stationName}}",
                        "obs_date_tm": "{{obsTime}}",
                        "air_temp": {{N(airTemp)}},
                        "air_temp-qa": {{N(airTempQa)}},
                        "dwpt_temp": {{N(dewpoint)}},
                        "dwpt_temp-qa": 100,
                        "rel_hum": {{N(relHum)}},
                        "rel_hum-qa": 100,
                        "avg_wnd_spd_10m_pst10mts": {{N(windSpd10)}},
                        "avg_wnd_dir_10m_pst10mts": {{N(windDir10)}},
                        "avg_wnd_spd_10m_pst2mts": {{N(windSpd2)}},
                        "avg_wnd_dir_10m_pst2mts": {{N(windDir2)}},
                        "avg_wnd_spd_10m_pst1mt": {{N(windSpd1)}},
                        "avg_wnd_spd_10m_pst1mt-qa": {{N(windQa1)}},
                        "avg_wnd_dir_10m_pst1mt": {{N(windDir1)}},
                        "avg_wnd_dir_10m_pst1mt-qa": {{N(windQa1)}},
                        "max_wnd_gst_spd_10m_pst10mts": {{N(gust10)}},
                        "max_wnd_spd_10m_pst10mts": {{N(maxSpd10)}},
                        "mslp": {{N(mslp)}},
                        "mslp-qa": {{N(mslpQa)}},
                        "vis": {{N(visibility)}},
                        "vis-qa": 100,
                        "tot_cld_amt": {{N(cloudPercent)}},
                        "cld_amt_code_1": {{N(cloudLayer1)}},
                        "cld_amt_code_2": {{N(cloudLayer2)}},
                        "prsnt_wx_1": {{N(presentWeather1)}},
                        "prsnt_wx_2": {{N(presentWeather2)}},
                        "pcpn_amt_pst1hr": {{N(precip1h)}},
                        "rnfl_amt_pst1hr": {{N(rain1h)}},
                        "pcpn_amt_pst3hrs": {{N(precip3h)}},
                        "pcpn_amt_pst6hrs": {{N(precip6h)}}
                    },
                    "geometry": {
                        "type": "Point",
                        "coordinates": [{{N(lon)}}, {{N(lat)}}, {{N(elev)}}]
                    }
                }
                """;
        }

        private static string Collection(params string[] features) =>
            $$"""{ "type": "FeatureCollection", "features": [{{string.Join(",", features)}}] }""";

        private EcccObservationService BuildService(MockHttpMessageHandler mockHttp) =>
            new(mockHttp.ToHttpClient(), _logger, new FakeTimeProvider(Now));

        #region Request

        [Fact]
        public async Task GetAsync_RequestsBoundingBoxAndRecentWindow()
        {
            // Arrange
            string? requestedUrl = null;
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond(request =>
            {
                requestedUrl = request.RequestUri!.ToString();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Collection()) };
            });

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — 90-minute look-back from the fake clock, newest first
            result.Should().BeNull();
            requestedUrl.Should().NotBeNull();
            requestedUrl.Should().Contain("/collections/swob-realtime/items");
            requestedUrl.Should().Contain("bbox=");
            requestedUrl.Should().Contain("datetime=2025-08-01T17:00:00Z/..");
            requestedUrl.Should().Contain("sortby=-obs_date_tm");
        }

        #endregion

        #region Success path

        [Fact]
        public async Task GetAsync_WithValidResponse_MapsAllFields()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature()));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("CYYZ");
            result.StationName.Should().Be("Toronto Pearson Intl");
            result.Latitude.Should().BeApproximately(43.6772, 0.001);
            result.Longitude.Should().BeApproximately(-79.6306, 0.001);
            result.ElevationMeters.Should().BeApproximately(173.4, 0.1);
            result.Timestamp.Should().Be(new DateTimeOffset(2025, 8, 1, 18, 0, 0, TimeSpan.Zero));
            result.TemperatureCelsius.Should().BeApproximately(18.5, 0.001);
            result.DewPointCelsius.Should().BeApproximately(10.2, 0.001);
            result.RelativeHumidity.Should().BeApproximately(56.0, 0.001);
            result.WindSpeedKmh.Should().BeApproximately(15.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(240.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(28.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1016.0, 0.01);
            result.VisibilityKm.Should().BeApproximately(12.0, 0.01);
            result.CloudCover.Should().Be("Scattered");
            result.PrecipitationLastHourMm.Should().BeApproximately(0.4, 0.001);
            result.PrecipitationLast3HoursMm.Should().BeApproximately(1.2, 0.001);
            result.PrecipitationLast6HoursMm.Should().BeApproximately(2.5, 0.001);
            result.Region.Should().Be(WeatherRegion.Canada);
            result.Source.Should().Be("ECCC");
        }

        [Fact]
        public async Task GetAsync_WithTwoStations_ReturnsNearest()
        {
            // Arrange — NEAR is ~10 km from Toronto, FAR is ~40 km away
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(
                Feature(mscId: "FAR", icaoId: null, lat: 43.85, lon: -79.75, airTemp: 5.0),
                Feature(mscId: "NEAR", icaoId: null, lat: 43.70, lon: -79.45, airTemp: 20.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("NEAR");
            result.TemperatureCelsius.Should().BeApproximately(20.0, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenNearestStationIsSparse_PrefersCompleteStationNearby()
        {
            // Arrange — SPARSE (~2 km) reports only temperature/humidity; CYTZ (~3 km) is complete
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(
                Feature(mscId: "SPARSE", icaoId: null, stationName: "Toronto City", lat: 43.6667, lon: -79.4000, airTemp: 21.0,
                    windSpd10: null, windDir10: null, gust10: null, mslp: null, visibility: null, cloudPercent: null),
                Feature(mscId: "6158355", icaoId: "CYTZ", stationName: "Toronto City Centre", lat: 43.6275, lon: -79.3962, airTemp: 19.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("CYTZ");
            result.TemperatureCelsius.Should().BeApproximately(19.0, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenOnlyCompleteStationIsFarther_FillsSparseStationFromIt()
        {
            // Arrange — SPARSE (~2 km) still scores best against CYYZ (~20 km), so CYYZ fills its gaps
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(
                Feature(mscId: "SPARSE", icaoId: null, stationName: "Toronto City", lat: 43.6667, lon: -79.4000, airTemp: 21.0,
                    windSpd10: null, windDir10: null, gust10: null, mslp: null, visibility: null, cloudPercent: null, precip1h: 0.0),
                Feature()));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — temperature/humidity stay local; wind, pressure, visibility and cloud come from CYYZ
            result.Should().NotBeNull();
            result!.StationId.Should().Be("SPARSE");
            result.TemperatureCelsius.Should().BeApproximately(21.0, 0.001);
            result.WindSpeedKmh.Should().BeApproximately(15.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(240.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(28.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1016.0, 0.01);
            result.VisibilityKm.Should().BeApproximately(12.0, 0.01);
            result.CloudCover.Should().Be("Scattered");
            result.CloudCoverPercent.Should().NotBeNull();
            result.PrecipitationLastHourMm.Should().Be(0.0);

            var contribution = result.SupplementalSources.Should().ContainSingle().Subject;
            contribution.Source.Should().Be("ECCC");
            contribution.StationId.Should().Be("CYYZ");
            contribution.DistanceKm.Should().BeInRange(15, 25);
            contribution.Fields.Should().BeEquivalentTo(
                nameof(WeatherObservation.WindSpeedKmh), nameof(WeatherObservation.WindDirectionDegrees),
                nameof(WeatherObservation.WindGustKmh), nameof(WeatherObservation.PressureHpa),
                nameof(WeatherObservation.VisibilityKm), nameof(WeatherObservation.CloudCover),
                nameof(WeatherObservation.CloudCoverPercent));
        }

        [Fact]
        public async Task GetAsync_WithMultipleRecordsPerStation_UsesNewest()
        {
            // Arrange — records are sorted newest first by the API
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(
                Feature(obsTime: "2025-08-01T18:20:00.000Z", airTemp: 19.0),
                Feature(obsTime: "2025-08-01T18:10:00.000Z", airTemp: 18.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(19.0, 0.001);
            result.Timestamp.Should().Be(new DateTimeOffset(2025, 8, 1, 18, 20, 0, TimeSpan.Zero));
        }

        [Fact]
        public async Task GetAsync_WhenNewestRecordFailsTemperatureQa_UsesPreviousRecord()
        {
            // Arrange — the newest record's temperature failed QC
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(
                Feature(obsTime: "2025-08-01T18:20:00.000Z", airTemp: -99.0, airTempQa: -10),
                Feature(obsTime: "2025-08-01T18:10:00.000Z", airTemp: 18.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(18.0, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenPressureFailsQa_LeavesPressureNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(mslp: 900.0, mslpQa: 0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.PressureHpa.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WithoutSeaLevelPressure_DoesNotSubstituteStationPressure()
        {
            // Arrange — minutely AUTO record: no MSLP (station pressure is ignored)
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(mslp: null)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.PressureHpa.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WithOnlyTwoMinuteWindAndMaxSpeed_UsesFallbackFields()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(
                windSpd10: null, windDir10: null, windSpd2: 12.0, windDir2: 180.0,
                gust10: null, maxSpd10: 22.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindSpeedKmh.Should().BeApproximately(12.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(180.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(22.0, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenLongerWindowDirectionsMissing_UsesCompleteOneMinutePair()
        {
            // Arrange: mirrors a live minutely record with 10/2-min speeds but blank directions
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(
                windSpd10: 14.1, windDir10: null, windSpd2: 12.5, windDir2: null,
                windSpd1: 12.5, windDir1: 335.0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindSpeedKmh.Should().BeApproximately(12.5, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(335.0, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenNoCompleteWindPair_KeepsSpeedWithoutDirection()
        {
            // Arrange: 1-minute pair failed QA, so no window has both values
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(
                windSpd10: 14.1, windDir10: null, windSpd1: 12.5, windDir1: 335.0, windQa1: 0)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindSpeedKmh.Should().BeApproximately(14.1, 0.001);
            result.WindDirectionDegrees.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WithoutHumidity_CalculatesFromTemperatureAndDewPoint()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(airTemp: 20.0, dewpoint: 10.0, relHum: null)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — Magnus formula gives ~52.6 % for 20 °C / 10 °C
            result.Should().NotBeNull();
            result!.RelativeHumidity.Should().BeApproximately(52.6, 1.0);
        }

        [Fact]
        public async Task GetAsync_WithoutPrecipitation_UsesRainfall()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(precip1h: null, rain1h: 0.8)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.PrecipitationLastHourMm.Should().BeApproximately(0.8, 0.001);
        }

        [Fact]
        public async Task GetAsync_SetsDistanceKm()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature()));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — station at (43.6772, -79.6306) is ~20 km from Toronto (43.6532, -79.3832)
            result.Should().NotBeNull();
            result!.DistanceKm.Should().BeGreaterThan(0).And.BeLessThan(50);
        }

        #endregion

        #region Empty / null responses

        [Fact]
        public async Task GetAsync_WithEmptyFeatures_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection());

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WhenNoRecordHasTemperature_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(airTemp: null)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Error paths

        [Theory]
        [InlineData(HttpStatusCode.NotFound)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public async Task GetAsync_WhenHttpError_ReturnsNull(HttpStatusCode statusCode)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond(statusCode);

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WithMalformedJson_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", "{ not valid }");

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Cancellation

        [Fact]
        public async Task GetAsync_WhenCancelled_ReturnsNull()
        {
            // Arrange
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature()));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Present weather

        [Theory]
        [InlineData(65, null, 50.0, 61)]     // manned: light rain
        [InlineData(364, null, 50.0, 61)]    // automated: light rain (WMO 4680 61)
        [InlineData(10, 79, 100.0, 71)]      // mist + light snow: the snow wins
        [InlineData(65, 121, 100.0, 96)]     // light rain + thunderstorm with hail
        [InlineData(405, null, 100.0, 99)]   // automated heavy thunderstorm with hail
        [InlineData(872, null, 100.0, 73)]   // rain and snow is reported as snow
        [InlineData(125, null, 10.0, 0)]     // no present weather: sky state from cloud cover
        [InlineData(300, null, 90.0, 3)]     // automated no significant weather
        [InlineData(183, null, 60.0, 2)]     // recent rain is not current weather
        public async Task GetAsync_DecodesPresentWeather(int wx1, int? wx2, double cloud, int expected)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json",
                Collection(Feature(cloudPercent: cloud, presentWeather1: wx1, presentWeather2: wx2)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(811)]   // missing value
        [InlineData(414)]   // error in present weather determination
        [InlineData(200)]   // reserved
        public async Task GetAsync_WithoutValidPresentWeather_LeavesWeatherCodeUnknown(int? wx1)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(presentWeather1: wx1)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().BeNull();
            result.CloudCoverPercent.Should().Be(50.0);
        }

        [Fact]
        public async Task GetAsync_NoSignificantWeatherWithoutCloudCover_LeavesWeatherCodeUnknown()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json", Collection(Feature(cloudPercent: null, presentWeather1: 125)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WithoutTotalCloudAmount_UsesLargestLayerAmount()
        {
            // Arrange — 1 okta and 7 oktas, as reported by hourly reports between synoptic hours
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json",
                Collection(Feature(cloudPercent: null, presentWeather1: 125, cloudLayer1: 32, cloudLayer2: 38)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCoverPercent.Should().Be(87.5);
            result.CloudCover.Should().NotBeNullOrEmpty();
            result.WeatherCode.Should().Be(3);
        }

        [Fact]
        public async Task GetAsync_TotalCloudAmount_TakesPrecedenceOverLayerAmounts()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(SwobUrl).Respond("application/json",
                Collection(Feature(cloudPercent: 10, presentWeather1: 125, cloudLayer1: 39)));

            var service = BuildService(mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCoverPercent.Should().Be(10.0);
            result.WeatherCode.Should().Be(0);
        }

        #endregion
    }
}
