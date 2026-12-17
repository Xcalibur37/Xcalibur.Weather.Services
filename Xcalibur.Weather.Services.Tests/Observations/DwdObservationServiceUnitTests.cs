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
    /// Unit tests for <see cref="DwdObservationService"/> with mocked HTTP responses.
    /// Covers header-based CSV parsing, unit handling, row selection, stale-aware METAR fallback,
    /// and error cases.
    /// </summary>
    public sealed class DwdObservationServiceUnitTests
    {
        private readonly ILogger _logger;

        // Berlin coordinates — nearest DWD stations are Berlin-Tempelhof (10384), Tegel (10382) and Dahlem (10381)
        private const double Lat = 52.5200;
        private const double Lon = 13.4050;

        // Seesen — the nearest stations (E864_, E871_, E897_) are sparse; Alfeld (10442, ~27 km) and
        // Brocken (10453, ~32 km) are the nearest synoptic stations
        private const double SeesenLat = 51.9;
        private const double SeesenLon = 10.1833;

        private const string DwdPoiBaseUrl = "https://opendata.dwd.de/weather/weather_reports/poi/";

        // DWD POI CSV base URL pattern
        private const string DwdPoiUrl = "https://opendata.dwd.de/weather/weather_reports/poi/*";
        // METAR fallback URL pattern
        private const string MetarUrl = "https://aviationweather.gov/api/data/metar*";

        // 30 minutes after the default row time (01.08.25 18:00 UTC)
        private static readonly DateTimeOffset FreshNow = new(2025, 8, 1, 18, 30, 0, TimeSpan.Zero);

        // 5 hours after the default row time
        private static readonly DateTimeOffset StaleNow = new(2025, 8, 1, 23, 0, 0, TimeSpan.Zero);

        /// <summary>
        /// English header line exactly as published by DWD (including its irregular spaces).
        /// </summary>
        private static readonly string[] Headers =
        [
            "surface observations", "Parameter description", "cloud_cover_total",
            "daily_mean_of_temperature_previous_day", "depth_of_new_snow",
            "dew_point_temperature_at_2_meter_above_ground", "diffuse_solar_radiation_last_hour",
            "direct_solar_radiation_last_24_hours", "direct_solar_radiation_last_hour",
            "dry_bulb_temperature_at_2_meter_above_ground", "evaporation/evapotranspiration_last_24_hours",
            "global_radiation_last_hour", "global_radiation_past_24_hours",
            "height_of_base_of_lowest_cloud_above_station", "horizontal_visibility",
            "maximum_of_10_minutes_mean_of_wind_speed_for_previous_day", "maximum_of_temperature_for_previous_day",
            "maximum_temperature_last_12_hours_2_meters_above_ground",
            "maximum_wind_speed_as_10_minutes_mean_during_last_hour", "maximum_wind_speed_during_last_6_hours",
            "maximum_wind_speed_for_previous_day", "maximum_wind_speed_last_hour",
            "mean_wind_direction_during_last_10 min_at_10_meters_above_ground",
            "mean_wind_speed_during last_10_min_at_10_meters_above_ground",
            "minimum_of_temperature_at_5_cm_above_ground_for_previous_day", "minimum_of_temperature_for_previous_day",
            "minimum_temperature_last_12_hours_2_meters_above_ground",
            "minimum_temperature_last_12_hours_5_cm_above_ground", "past_weather_1", "past_weather_2",
            "precipitation_amount_last_24_hours", "precipitation_amount_last_3_hours",
            "precipitation_amount_last_6_hours", "precipitation_amount_last_hour", "precipitation_last_12_hours",
            "present_weather", "pressure_reduced_to_mean_sea_level", "relative_humidity", "sea/water_temperature",
            "temperature_at_5_cm_above_ground", "total_snow_depth", "total_time_of_sunshine_during_last_hour",
            "total_time_of_sunshine_past_day"
        ];

        public DwdObservationServiceUnitTests()
        {
            var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
            _logger = loggerFactory.CreateLogger<DwdObservationServiceUnitTests>();
        }

        /// <summary>
        /// Builds one DWD POI data row using the published column positions.
        /// </summary>
        private static string BuildRow(
            string date = "01.08.25",
            string time = "18:00",
            string cloud = "50",          // percent -> 4 oktas -> Scattered
            string dewpoint = "8,5",
            string temp = "22,3",
            string visibility = "63",     // already km
            string tenMinuteMaxWind = "20",
            string gust = "35",
            string windDir = "270",
            string windSpd = "18",
            string precip3h = "0",
            string precip6h = "0,2",
            string precip1h = "0,5",
            string weather = "4",
            string pressure = "1013,5",
            string humidity = "45",
            string groundTemp = "19,8")
        {
            var fields = new string[Headers.Length];
            Array.Fill(fields, "---");

            fields[0] = date;
            fields[1] = time;
            fields[2] = cloud;
            fields[5] = dewpoint;
            fields[9] = temp;
            fields[14] = visibility;
            fields[18] = tenMinuteMaxWind;
            fields[21] = gust;
            fields[22] = windDir;
            fields[23] = windSpd;
            fields[31] = precip3h;
            fields[32] = precip6h;
            fields[33] = precip1h;
            fields[35] = weather;
            fields[36] = pressure;
            fields[37] = humidity;
            fields[39] = groundTemp;

            return string.Join(";", fields);
        }

        /// <summary>
        /// Builds a DWD POI CSV with the real header lines and the given data rows (newest first).
        /// </summary>
        private static string BuildDwdCsv(params string[] rows)
        {
            if (rows.Length == 0) rows = [BuildRow()];

            var units = new string[Headers.Length];
            Array.Fill(units, "unit");
            var german = new string[Headers.Length];
            Array.Fill(german, "feld");

            return $"{string.Join(";", Headers)}\n{string.Join(";", units)}\n{string.Join(";", german)}\n{string.Join("\n", rows)}\n";
        }

        private static string MetarJson(long obsTime = 1753992000) => $$"""
            [
                {
                    "icaoId": "EDDB",
                    "name": "Berlin Brandenburg",
                    "lat": 52.3667,
                    "lon": 13.5006,
                    "temp": 21.0,
                    "dewp": 9.0,
                    "wdir": 260.0,
                    "wspd": 10.0,
                    "slp": 1014.0,
                    "visib": "6",
                    "obsTime": {{obsTime}}
                }
            ]
            """;

        private MetarObservationService BuildMetarService(MockHttpMessageHandler mock) =>
            new(mock.ToHttpClient(), _logger);

        private DwdObservationService BuildService(MockHttpMessageHandler dwdHttp, MockHttpMessageHandler metarHttp,
            DateTimeOffset? now = null) =>
            new(dwdHttp.ToHttpClient(), _logger, BuildMetarService(metarHttp), new FakeTimeProvider(now ?? FreshNow));

        #region Success path

        [Fact]
        public async Task GetAsync_WithValidCsv_MapsAllFields()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("10384");
            result.StationName.Should().Be("Berlin-Tempelhof");
            result.ElevationMeters.Should().Be(50);
            result.Latitude.Should().BeApproximately(52.4667, 0.0001);
            result.Longitude.Should().BeApproximately(13.4, 0.0001);
            result.DistanceKm.Should().BeApproximately(5.9, 0.1);
            result.TemperatureCelsius.Should().BeApproximately(22.3, 0.001);
            result.DewPointCelsius.Should().BeApproximately(8.5, 0.001);
            result.RelativeHumidity.Should().BeApproximately(45.0, 0.001);
            result.WindSpeedKmh.Should().BeApproximately(18.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(270.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(35.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1013.5, 0.01);
            result.VisibilityKm.Should().BeApproximately(63.0, 0.01);
            result.PrecipitationLastHourMm.Should().BeApproximately(0.5, 0.001);
            result.PrecipitationLast3HoursMm.Should().BeApproximately(0.0, 0.001);
            result.PrecipitationLast6HoursMm.Should().BeApproximately(0.2, 0.001);
            result.Conditions.Should().Be("Overcast");
            result.CloudCover.Should().Be("Scattered");
            result.CloudCoverPercent.Should().Be(50.0);

            // The sky state is graded from the measured cloud cover with the forecast thresholds
            result.WeatherCode.Should().Be(2);

            var ground = result.TemperaturesAtHeight.Should().ContainSingle().Subject;
            ground.HeightAboveGroundMeters.Should().Be(0.05);
            ground.TemperatureCelsius.Should().BeApproximately(19.8, 0.001);
            result.Region.Should().Be(WeatherRegion.Germany);
            result.Source.Should().Be("DWD");
        }

        [Fact]
        public async Task GetAsync_UsesLastHourMaximumAsGust_NotTenMinuteMeanMaximum()
        {
            // Arrange — column 18 is the maximum 10-minute mean, column 21 is the actual gust
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(tenMinuteMaxWind: "13", gust: "41")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WindGustKmh.Should().BeApproximately(41.0, 0.001);
        }

        [Theory]
        [InlineData("63", 63.0)]
        [InlineData("68,7", 68.7)]
        [InlineData("0,8", 0.8)]
        public async Task GetAsync_Visibility_IsPublishedInKilometres(string visibility, double expectedKm)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(visibility: visibility)));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.VisibilityKm.Should().BeApproximately(expectedKm, 0.001);
        }

        [Fact]
        public async Task GetAsync_WhenColumnsAreReordered_StillMapsByHeaderName()
        {
            // Arrange — swap temperature and dew point columns (both header and data)
            var headers = (string[])Headers.Clone();
            (headers[5], headers[9]) = (headers[9], headers[5]);
            var row = BuildRow(temp: "22,3", dewpoint: "8,5").Split(';');
            (row[5], row[9]) = (row[9], row[5]);

            var csv = BuildDwdCsv(string.Join(";", row)).Replace(string.Join(";", Headers), string.Join(";", headers));

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", csv);

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(22.3, 0.001);
            result.DewPointCelsius.Should().BeApproximately(8.5, 0.001);
        }

        [Fact]
        public async Task GetAsync_WithMissingOptionalValues_TreatsAsMissing()
        {
            // Arrange — humidity and dew point missing ("---")
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(humidity: "---", dewpoint: "---")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(22.3, 0.001);
            result.DewPointCelsius.Should().BeNull();
            result.RelativeHumidity.Should().BeNull();
        }

        [Fact]
        public async Task GetAsync_WhenNewestRowHasNoTemperature_UsesNextRow()
        {
            // Arrange — newest row has not been filled in yet
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(
                BuildRow(time: "19:00", temp: "---"),
                BuildRow(time: "18:00", temp: "21,1")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.TemperatureCelsius.Should().BeApproximately(21.1, 0.001);
            result.Timestamp!.Value.Hour.Should().Be(18);
        }

        [Fact]
        public async Task GetAsync_ParsesTimestampCorrectly()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(date: "15.06.25", time: "12:30")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Timestamp.Should().Be(new DateTimeOffset(2025, 6, 15, 12, 30, 0, TimeSpan.Zero));
        }

        #region Cloud cover descriptions

        [Theory]
        [InlineData("0", "Clear")]
        [InlineData("13", "Few")]
        [InlineData("25", "Few")]
        [InlineData("38", "Scattered")]
        [InlineData("50", "Scattered")]
        [InlineData("63", "Broken")]
        [InlineData("88", "Broken")]
        [InlineData("100", "Overcast")]
        public async Task GetAsync_CloudCoverPercent_MappedCorrectly(string percent, string expected)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(cloud: percent)));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.CloudCover.Should().Be(expected);
        }

        #endregion

        #region Present weather

        [Theory]
        [InlineData("8", "100", 63, "Rain")]
        [InlineData("16", "100", 75, "Heavy snow")]
        [InlineData("19", "88", 82, "Heavy rain showers")]
        [InlineData("10", "100", 67, "Freezing rain")]
        [InlineData("5", "100", 45, "Fog")]
        [InlineData("29", "100", 96, "Thunderstorm with hail")]
        [InlineData("1", "0", 0, "Clear")]
        [InlineData("4", "100", 3, "Overcast")]
        [InlineData("4", "---", 3, "Overcast")]
        [InlineData("31", "30", 1, "Gusts")]
        public async Task GetAsync_DecodesPresentWeather(string weather, string cloud, int expectedCode, string expectedConditions)
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(weather: weather, cloud: cloud)));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().Be(expectedCode);
            result.Conditions.Should().Be(expectedConditions);
        }

        [Fact]
        public async Task GetAsync_ThunderstormPresentWeather_SetsThunderstormFlag()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(weather: "27")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().Be(95);
            result.HasThunderstorms.Should().BeTrue();
        }

        [Fact]
        public async Task GetAsync_WithoutPresentWeatherOrGroundTemperature_LeavesThemUnset()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(weather: "---", groundTemp: "---")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.WeatherCode.Should().BeNull();
            result.Conditions.Should().BeNull();
            result.CloudCoverPercent.Should().Be(50.0);
            result.TemperaturesAtHeight.Should().BeEmpty();
        }

        #endregion

        #endregion

        #region Station selection

        [Fact]
        public async Task GetAsync_FetchesOnlyTheNearestStations_WhenTheyAreSynoptic()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            var request = mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            mockHttp.GetMatchCount(request).Should().Be(3);
        }

        [Fact]
        public async Task GetAsync_WhenNearestStationsAreSparse_FillsGapsFromNearestSynopticStation()
        {
            // Arrange — the sparse stations report temperature only
            var sparseCsv = BuildDwdCsv(BuildRow(temp: "6,5", cloud: "---", dewpoint: "---", visibility: "---",
                gust: "---", windDir: "---", windSpd: "---", weather: "---", pressure: "---", humidity: "---"));

            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When($"{DwdPoiBaseUrl}E864_-BEOB.csv").Respond("text/plain", sparseCsv);
            mockHttp.When($"{DwdPoiBaseUrl}E871_-BEOB.csv").Respond("text/plain", sparseCsv);
            mockHttp.When($"{DwdPoiBaseUrl}E897_-BEOB.csv").Respond("text/plain", sparseCsv);
            var alfeld = mockHttp.When($"{DwdPoiBaseUrl}10442-BEOB.csv")
                .Respond("text/plain", BuildDwdCsv(BuildRow(temp: "7,0", pressure: "1001,0")));
            var brocken = mockHttp.When($"{DwdPoiBaseUrl}10453-BEOB.csv")
                .Respond("text/plain", BuildDwdCsv(BuildRow(temp: "-2,0", pressure: "1002,0")));

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(SeesenLat, SeesenLon, CancellationToken.None);

            // Assert — the local station supplies the temperature; pressure comes from the nearest synoptic station
            result.Should().NotBeNull();
            result!.StationId.Should().Be("E864");
            result.StationName.Should().Be("Seesen");
            result.TemperatureCelsius.Should().BeApproximately(6.5, 0.001);
            result.PressureHpa.Should().BeApproximately(1001.0, 0.001);

            var contribution = result.SupplementalSources.Should().ContainSingle().Subject;
            contribution.StationId.Should().Be("10442");
            contribution.Fields.Should().Contain(nameof(WeatherObservation.PressureHpa));

            mockHttp.GetMatchCount(alfeld).Should().Be(1);
            mockHttp.GetMatchCount(brocken).Should().Be(1);
        }

        [Fact]
        public async Task GetAsync_WhenNearestStationReturns404_UsesNextStation()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When($"{DwdPoiBaseUrl}10384-BEOB.csv").Respond(HttpStatusCode.NotFound);
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.StationId.Should().Be("10382");
            result.StationName.Should().Be("Berlin-Tegel");
            result.Source.Should().Be("DWD");
        }

        #endregion

        #region METAR fallback paths

        [Fact]
        public async Task GetAsync_WhenDwdIsFresh_DoesNotCallMetar()
        {
            // Arrange
            var dwdHttp = new MockHttpMessageHandler();
            dwdHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());
            var metarHttp = new MockHttpMessageHandler();
            var metarRequest = metarHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var service = BuildService(dwdHttp, metarHttp, FreshNow);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("DWD");
            metarHttp.GetMatchCount(metarRequest).Should().Be(0);
        }

        [Fact]
        public async Task GetAsync_WhenDwdIsStaleAndMetarIsFresh_ReturnsMetar()
        {
            // Arrange — METAR observed at 2025-08-01T22:50:00Z, ten minutes before "now"
            var dwdHttp = new MockHttpMessageHandler();
            dwdHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());
            var metarHttp = new MockHttpMessageHandler();
            metarHttp.When(MetarUrl).Respond("application/json", MetarJson(1754088600));

            var service = BuildService(dwdHttp, metarHttp, StaleNow);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Germany);
            result.StationId.Should().Be("EDDB");
        }

        [Fact]
        public async Task GetAsync_WhenDwdIsStaleAndMetarIsOlder_KeepsDwd()
        {
            // Arrange — METAR observed the previous day
            var dwdHttp = new MockHttpMessageHandler();
            dwdHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());
            var metarHttp = new MockHttpMessageHandler();
            metarHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var service = BuildService(dwdHttp, metarHttp, StaleNow);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("DWD");
        }

        [Fact]
        public async Task GetAsync_WhenCsvReturns404_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond(HttpStatusCode.NotFound);
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var service = BuildService(mockHttp, mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert — fell back to METAR with region overridden to Germany
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Germany);
            result.StationId.Should().Be("EDDB");
        }

        [Fact]
        public async Task GetAsync_WhenCsvTooShort_FallsBackToMetar()
        {
            // Arrange — insufficient lines
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", "line0\nline1\n");
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var service = BuildService(mockHttp, mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Germany);
        }

        [Fact]
        public async Task GetAsync_WhenNoRowHasTemperature_FallsBackToMetar()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv(BuildRow(temp: "---")));
            mockHttp.When(MetarUrl).Respond("application/json", MetarJson());

            var service = BuildService(mockHttp, mockHttp);

            // Act
            var result = await service.GetAsync(Lat, Lon, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
        }

        [Fact]
        public async Task GetAsync_WhenBothDwdAndMetarFail_ReturnsNull()
        {
            // Arrange
            var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(DwdPoiUrl).Respond(HttpStatusCode.ServiceUnavailable);
            mockHttp.When(MetarUrl).Respond(HttpStatusCode.ServiceUnavailable);

            var service = BuildService(mockHttp, mockHttp);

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
            mockHttp.When(DwdPoiUrl).Respond("text/plain", BuildDwdCsv());

            var service = BuildService(mockHttp, new MockHttpMessageHandler());

            // Act
            var result = await service.GetAsync(Lat, Lon, cts.Token);

            // Assert
            result.Should().BeNull();
        }

        #endregion
    }
}
