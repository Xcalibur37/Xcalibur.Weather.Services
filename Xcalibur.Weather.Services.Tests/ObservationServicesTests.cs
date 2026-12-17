using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Models.Testing;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for observation services and orchestration.
    /// </summary>
    public sealed class ObservationServicesTests
    {
        [Theory]
        [InlineData(38.8894, -77.0352, WeatherRegion.UnitedStates)]
        [InlineData(51.0447, -114.0719, WeatherRegion.Canada)]
        [InlineData(51.5074, -0.1278, WeatherRegion.UnitedKingdom)]
        [InlineData(52.5200, 13.4050, WeatherRegion.Germany)]
        [InlineData(48.8566, 2.3522, WeatherRegion.France)]
        [InlineData(35.6762, 139.6503, WeatherRegion.Japan)]
        [InlineData(-33.8688, 151.2093, WeatherRegion.Australia)]
        [InlineData(-23.5505, -46.6333, WeatherRegion.GlobalFallback)]
        public void DetermineRegion_ReturnsExpectedRegion(double latitude, double longitude, WeatherRegion expectedRegion)
        {
            var region = ObservationRegionResolver.DetermineRegion(null, latitude, longitude);

            region.Should().Be(expectedRegion);
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_ReturnsNearestObservation_WhenHttpOk()
        {
            var json =
                """
                [
                  {
                    "icaoId": "KJFK",
                    "name": "John F Kennedy Intl",
                    "lat": 40.6398,
                    "lon": -73.7789,
                    "elev": 4.0,
                    "temp": 20.0,
                    "dewp": 10.0,
                    "wdir": 180,
                    "wspd": 12,
                    "wgst": 20,
                    "visib": "10.0",
                    "altim": 1015.2,
                    "slp": 1013.4,
                    "wx": "TSRA",
                    "cover": "OVC",
                    "obsTime": 1717200000
                  },
                  {
                    "icaoId": "KBOS",
                    "name": "Boston Logan",
                    "lat": 42.3656,
                    "lon": -71.0096,
                    "elev": 6.0,
                    "temp": 18.0,
                    "dewp": 8.0,
                    "wdir": 200,
                    "wspd": 8,
                    "visib": "8.0",
                    "altim": 1012.0,
                    "obsTime": 1717200000
                  }
                ]
                """;

            var handler = new RoutingHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(40.6413, -73.7781, CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("KJFK");
            result.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.GlobalFallback);
            result.VisibilityKm.Should().BeApproximately(16.0934, 0.0001);
            result.WindSpeedKmh.Should().BeApproximately(22.224, 0.001);
            result.WindGustKmh.Should().BeApproximately(37.04, 0.001);
            result.PressureHpa.Should().BeApproximately(1013.4, 0.0001);
            result.CloudCover.Should().Be("OVC");
            result.DistanceKm.Should().BeLessThan(1.0);
            result.Timestamp.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1717200000));
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_HandlesNumericVisib()
        {
            // Regression: METAR API can return visib as a JSON number, not a string.
            var json =
                """
                [
                  {
                    "icaoId": "KMRB",
                    "name": "Eastern WV Regional",
                    "lat": 39.4001,
                    "lon": -77.9847,
                    "elev": 230.0,
                    "temp": 22.0,
                    "dewp": 12.0,
                    "wdir": 270,
                    "wspd": 8,
                    "visib": 10,
                    "altim": 1018.0,
                    "slp": 1016.0,
                    "cover": "FEW",
                    "obsTime": 1717200000
                  }
                ]
                """;

            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("KMRB");
            result.VisibilityKm.Should().BeApproximately(16.0934, 0.0001);
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_WidensSearch_WhenInitialResponseHasNoContent()
        {
            var json =
                """
                [
                  {
                    "icaoId": "EGLL",
                    "name": "Heathrow",
                    "lat": 51.4700,
                    "lon": -0.4543,
                    "temp": 17.0,
                    "dewp": 11.0,
                    "wspd": 9,
                    "visib": "10.0",
                    "obsTime": 1717200000
                  }
                ]
                """;

            var handler = new RoutingHandler((_, callNumber) =>
                callNumber == 1
                    ? new HttpResponseMessage(HttpStatusCode.NoContent)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    });

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(51.5074, -0.1278, CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("EGLL");
            handler.CallCount.Should().Be(2);
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_ReturnsNull_WhenApiReturnsNonSuccessStatus()
        {
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.InternalServerError));

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(40.6413, -73.7781, CancellationToken.None);

            result.Should().BeNull();
            handler.CallCount.Should().Be(1);
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_ReturnsNull_WhenAllRadiiExhausted()
        {
            // Returns empty array for every search radius — all three widening attempts should be tried.
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]", Encoding.UTF8, "application/json")
                });

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(-23.5505, -46.6333, CancellationToken.None);

            result.Should().BeNull();
            handler.CallCount.Should().Be(3);
        }

        [Fact]
        public async Task MetarObservationService_GetObservationAsync_HandlesNullVisib()
        {
            var json =
                """
                [
                  {
                    "icaoId": "KMRB",
                    "name": "Eastern WV Regional",
                    "lat": 39.4001,
                    "lon": -77.9847,
                    "temp": 22.0,
                    "dewp": 12.0,
                    "wspd": 8,
                    "visib": null,
                    "obsTime": 1717200000
                  }
                ]
                """;

            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });

            using var http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(30);
            var service = new MetarObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().NotBeNull();
            result!.VisibilityKm.Should().BeNull();
        }

        [Fact]
        public async Task NwsObservationService_GetObservationAsync_ReturnsObservation_WhenResponsesAreValid()
        {
            var pointsJson =
                """
                {
                  "properties": {
                    "observationStations": "https://api.weather.gov/gridpoints/LWX/96,70/stations"
                  }
                }
                """;

            var stationsJson =
                """
                {
                  "features": [
                    {
                      "id": "https://api.weather.gov/stations/KMRB",
                      "properties": {
                        "stationIdentifier": "KMRB",
                        "name": "Eastern WV Regional",
                        "elevation": { "value": 168.0 },
                        "distance": { "value": 1520.0 }
                      },
                      "geometry": {
                        "type": "Point",
                        "coordinates": [-77.9846, 39.4019]
                      }
                    }
                  ]
                }
                """;

            var observationJson =
                """
                {
                  "properties": {
                    "timestamp": "2026-08-14T22:49:33-04:00",
                    "textDescription": "Clear",
                    "temperature": { "value": 27.2 },
                    "dewpoint": { "value": 18.1 },
                    "windDirection": { "value": 240.0 },
                    "windSpeed": { "value": 14.8 },
                    "windGust": { "value": 22.2 },
                    "seaLevelPressure": { "value": 101580.0 },
                    "visibility": { "value": 16093.4 },
                    "relativeHumidity": { "value": 58.0 },
                    "precipitationLastHour": { "value": 0.0 },
                    "cloudLayers": [
                      { "amount": "CLR" }
                    ]
                  }
                }
                """;

            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();

                if (uri.Contains("/points/", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(pointsJson, Encoding.UTF8, "application/json")
                    };
                }

                if (uri.Contains("/stations", StringComparison.OrdinalIgnoreCase)
                    && !uri.Contains("/observations/latest", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(stationsJson, Encoding.UTF8, "application/json")
                    };
                }

                if (uri.Contains("/observations/latest", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(observationJson, Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            using var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            var service = new NwsObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("KMRB");
            result.Source.Should().Be("NWS");
            result.Region.Should().Be(WeatherRegion.UnitedStates);
            result.Timestamp.Should().Be(DateTimeOffset.Parse("2026-08-14T22:49:33-04:00"));
            result.VisibilityKm.Should().BeApproximately(16.0934, 0.0001);
            result.PressureHpa.Should().BeApproximately(1015.8, 0.0001);
            result.DistanceKm.Should().BeApproximately(1.52, 0.0001);
            result.CloudCover.Should().Be("Clear");
        }

        [Fact]
        public async Task NwsObservationService_GetObservationAsync_ReturnsNull_WhenPointsEndpointFails()
        {
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.NotFound));

            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
            var service = new NwsObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().BeNull();
        }

        [Fact]
        public async Task NwsObservationService_GetObservationAsync_ReturnsNull_WhenStationsEndpointFails()
        {
            var pointsJson =
                """
                {
                  "properties": {
                    "observationStations": "https://api.weather.gov/gridpoints/LWX/96,70/stations"
                  }
                }
                """;

            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                if (uri.Contains("/points/", StringComparison.OrdinalIgnoreCase))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(pointsJson, Encoding.UTF8, "application/json")
                    };
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            });

            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
            var service = new NwsObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().BeNull();
        }

        [Fact]
        public async Task NwsObservationService_GetObservationAsync_ReturnsNull_WhenObservationEndpointFails()
        {
            var pointsJson =
                """
                {
                  "properties": {
                    "observationStations": "https://api.weather.gov/gridpoints/LWX/96,70/stations"
                  }
                }
                """;

            var stationsJson =
                """
                {
                  "features": [
                    {
                      "id": "https://api.weather.gov/stations/KMRB",
                      "properties": {
                        "stationIdentifier": "KMRB",
                        "name": "Eastern WV Regional",
                        "elevation": { "value": 168.0 },
                        "distance": { "value": 1520.0 }
                      },
                      "geometry": { "type": "Point", "coordinates": [-77.9846, 39.4019] }
                    }
                  ]
                }
                """;

            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                if (uri.Contains("/points/", StringComparison.OrdinalIgnoreCase))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(pointsJson, Encoding.UTF8, "application/json")
                    };
                if (uri.Contains("/stations", StringComparison.OrdinalIgnoreCase)
                    && !uri.Contains("/observations/latest", StringComparison.OrdinalIgnoreCase))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(stationsJson, Encoding.UTF8, "application/json")
                    };
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            });

            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
            var service = new NwsObservationService(http, NullLogger.Instance);

            var result = await service.GetAsync(39.4301, -77.8042, CancellationToken.None);

            result.Should().BeNull();
        }

        [Fact]
        public async Task WeatherObservationService_GetObservationAsync_UsesNwsForUnitedStates_AndNormalizesTimestampOffset()
        {
            var pointsJson =
                """
                {
                  "properties": {
                    "observationStations": "https://api.weather.gov/gridpoints/LWX/96,70/stations"
                  }
                }
                """;

            var stationsJson =
                """
                {
                  "features": [
                    {
                      "id": "https://api.weather.gov/stations/KDCA",
                      "properties": {
                        "stationIdentifier": "KDCA",
                        "name": "Reagan National Airport",
                        "elevation": { "value": 5.0 },
                        "distance": { "value": 3210.0 }
                      },
                      "geometry": {
                        "coordinates": [ -77.0377, 38.8521 ]
                      }
                    }
                  ]
                }
                """;

            var observationJson =
                """
                {
                  "properties": {
                    "timestamp": "2024-06-01T12:00:00+00:00",
                    "textDescription": "Light Rain",
                    "temperature": { "value": 22.5 },
                    "dewpoint": { "value": 18.0 },
                    "windDirection": { "value": 180.0 },
                    "windSpeed": { "value": 14.8 },
                    "windGust": { "value": 25.9 },
                    "seaLevelPressure": { "value": 101320.0 },
                    "visibility": { "value": 16093.4 },
                    "relativeHumidity": { "value": 73.0 },
                    "precipitationLastHour": { "value": 0.001 },
                    "precipitationLast3Hours": { "value": 0.003 },
                    "precipitationLast6Hours": { "value": 0.005 },
                    "cloudLayers": [
                      { "amount": "BKN" }
                    ]
                  }
                }
                """;

            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();

                if (uri.Contains("/points/", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(pointsJson, Encoding.UTF8, "application/json")
                    };
                }

                if (uri.Contains("/gridpoints/", StringComparison.OrdinalIgnoreCase) ||
                    uri.EndsWith("/stations", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(stationsJson, Encoding.UTF8, "application/json")
                    };
                }

                if (uri.Contains("/observations/latest", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(observationJson, Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var service = CreateWeatherObservationService(handler);

            var result = await service.GetObservationAsync(
                new Xcalibur.Weather.Models.Implementation.Geocoding.AddressLocationModel { Latitude = "38.8894", Longitude = "-77.0352" },
                CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("KDCA");
            result.Region.Should().Be(WeatherRegion.UnitedStates);
            result.Source.Should().Be("NWS");
            result.PressureHpa.Should().BeApproximately(1013.2, 0.0001);
            result.VisibilityKm.Should().BeApproximately(16.0934, 0.0001);
            result.PrecipitationLastHourMm.Should().BeApproximately(1.0, 0.0001);
            result.PrecipitationLast3HoursMm.Should().BeApproximately(3.0, 0.0001);
            result.PrecipitationLast6HoursMm.Should().BeApproximately(5.0, 0.0001);
            result.DistanceKm.Should().BeApproximately(3.21, 0.0001);
            result.Timestamp.Should().NotBeNull();
            result.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(-5));
        }

        [Fact]
        public async Task WeatherObservationService_GetObservationAsync_FallsBackToMetar_WhenRegionalServiceReturnsNull()
        {
            var metarJson =
                """
                [
                  {
                    "icaoId": "CYYC",
                    "name": "Calgary International",
                    "lat": 51.1315,
                    "lon": -114.0106,
                    "temp": 19.0,
                    "dewp": 14.0,
                    "wspd": 10,
                    "visib": "9.0",
                    "obsTime": 1717200000
                  }
                ]
                """;

            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();

                if (uri.Contains("api.weather.gc.ca/collections/swob-realtime", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                if (uri.Contains("aviationweather.gov/api/data/metar", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(metarJson, Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var service = CreateWeatherObservationService(handler);

            var result = await service.GetObservationAsync(
                new Xcalibur.Weather.Models.Implementation.Geocoding.AddressLocationModel { Latitude = "51.0447", Longitude = "-114.0719" },
                CancellationToken.None);

            result.Should().NotBeNull();
            result!.StationId.Should().Be("CYYC");
            result.Region.Should().Be(WeatherRegion.Canada);
            result.Source.Should().Be("METAR");
            result.Timestamp.Should().NotBeNull();
            result.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(-8));
        }

        private static WeatherObservationService CreateWeatherObservationService(HttpMessageHandler handler)
        {
            var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            var logger = NullLogger.Instance;
            var metarService = new MetarObservationService(http, logger);

            return new WeatherObservationService(
                logger,
                new NwsObservationService(http, logger),
                new EcccObservationService(http, logger),
                new MetOfficeObservationService(http, logger, metarService),
                new DwdObservationService(http, logger, metarService),
                new MeteoFranceObservationService(http, logger, metarService),
                new JmaObservationService(http, logger, metarService),
                new BomObservationService(http, logger, metarService),
                metarService);
        }

        /// <summary>
        /// HTTP handler that routes responses based on the incoming request.
        /// </summary>
        private sealed class RoutingHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responseFactory;
            private int _callCount;

            public RoutingHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responseFactory)
            {
                _responseFactory = responseFactory;
            }

            public int CallCount => _callCount;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var callNumber = Interlocked.Increment(ref _callCount);
                return Task.FromResult(_responseFactory(request, callNumber));
            }
        }

        // ── URL construction tests ─────────────────────────────────────────────
        // Each test uses RequestCapturingHandler to assert on the URI sent to the
        // HTTP client without making any live network requests.

        [Fact]
        public async Task MetarObservationService_SendsCorrectUrl_BboxFromCoordinates()
        {
            // Arrange – radius tier 0 = 0.9 degrees; bbox = (lat-r, lon-r, lat+r, lon+r)
            var handler = new RequestCapturingHandler(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            });
            using var http = new HttpClient(handler);
            var service = new MetarObservationService(http, NullLogger.Instance);

            // Act
            await service.GetAsync(40.0, -75.0, CancellationToken.None);

            // Assert – host and path are correct, bbox params are present
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("aviationweather.gov/api/data/metar");
            handler.CapturedRequestUri.Should().Contain("bbox=");
            handler.CapturedRequestUri.Should().Contain("format=json");
        }

        [Fact]
        public async Task NwsObservationService_SendsCorrectPointsUrl()
        {
            // Arrange – capture just the first (points) request; return failure so the
            // service exits early without making any further calls.
            var handler = new RequestCapturingHandler(
                new HttpResponseMessage(HttpStatusCode.NotFound));
            using var http = new HttpClient(handler);
            var service = new NwsObservationService(http, NullLogger.Instance);

            // Act
            await service.GetAsync(38.89, -77.04, CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("api.weather.gov/points/");
            handler.CapturedRequestUri.Should().Contain("38.89");
            handler.CapturedRequestUri.Should().Contain("-77.04");
        }

        [Fact]
        public async Task NwsObservationService_SendsCorrectStationObservationUrl()
        {
            // Arrange – route points → stations → observation; capture the final URL
            var pointsJson = """
                {
                  "properties": {
                    "observationStations": "https://api.weather.gov/gridpoints/LWX/96,70/stations"
                  }
                }
                """;
            var stationsJson = """
                {
                  "features": [
                    {
                      "id": "https://api.weather.gov/stations/KDCA",
                      "properties": {
                        "stationIdentifier": "KDCA",
                        "name": "Reagan National",
                        "elevation": { "value": 5.0 },
                        "distance": { "value": 3000.0 }
                      },
                      "geometry": { "type": "Point", "coordinates": [-77.04, 38.85] }
                    }
                  ]
                }
                """;

            string? lastUri = null;
            var routingHandler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                lastUri = uri;
                if (uri.Contains("/points/", StringComparison.OrdinalIgnoreCase))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(pointsJson, Encoding.UTF8, "application/json") };
                if (uri.Contains("/stations", StringComparison.OrdinalIgnoreCase)
                    && !uri.Contains("/observations/latest", StringComparison.OrdinalIgnoreCase))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(stationsJson, Encoding.UTF8, "application/json") };
                // observations/latest → 503 to exit cleanly
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            });

            using var http = new HttpClient(routingHandler);
            var service = new NwsObservationService(http, NullLogger.Instance);

            // Act
            await service.GetAsync(38.89, -77.04, CancellationToken.None);

            // Assert – last call must be the station observation URL
            lastUri.Should().NotBeNull();
            lastUri.Should().Contain("api.weather.gov/stations/KDCA/observations/latest");
        }

        [Fact]
        public async Task EcccObservationService_SendsCorrectUrl_WithBoundingBox()
        {
            // Arrange
            var handler = new RequestCapturingHandler(
                new HttpResponseMessage(HttpStatusCode.NotFound));
            using var http = new HttpClient(handler);
            var service = new EcccObservationService(http, NullLogger.Instance);

            // Act
            await service.GetAsync(43.65, -79.38, CancellationToken.None);

            // Assert – MSC GeoMet OGC API swob-realtime collection with bbox, time window and newest-first sort
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("api.weather.gc.ca/collections/swob-realtime/items");
            handler.CapturedRequestUri.Should().Contain("f=json");
            handler.CapturedRequestUri.Should().Contain("bbox=");
            handler.CapturedRequestUri.Should().Contain("datetime=");
            handler.CapturedRequestUri.Should().Contain("sortby=-obs_date_tm");
        }

        [Fact]
        public async Task EcccObservationService_GetObservationAsync_ReturnsNull_OnNonSuccessStatus()
        {
            // Arrange
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            using var http = new HttpClient(handler);
            var service = new EcccObservationService(http, NullLogger.Instance);

            // Act
            var result = await service.GetAsync(43.65, -79.38, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task EcccObservationService_GetObservationAsync_ReturnsNull_OnEmptyFeatures()
        {
            // Arrange – valid 200 but no features → should return null
            var json = """{"type":"FeatureCollection","features":[]}""";
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(json, Encoding.UTF8, "application/json") });
            using var http = new HttpClient(handler);
            var service = new EcccObservationService(http, NullLogger.Instance);

            // Act
            var result = await service.GetAsync(43.65, -79.38, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task DwdObservationService_SendsCorrectUrl_ForNearestStation()
        {
            // Arrange – Berlin (52.47, 13.40) → nearest station is 10637 (Berlin-Tempelhof)
            var handler = new RequestCapturingHandler(
                new HttpResponseMessage(HttpStatusCode.NotFound));
            var metarHandler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
            using var metarHttp = new HttpClient(metarHandler);
            var metarService = new MetarObservationService(metarHttp, NullLogger.Instance);
            using var http = new HttpClient(handler);
            var service = new DwdObservationService(http, NullLogger.Instance, metarService);

            // Act
            await service.GetAsync(52.47, 13.40, CancellationToken.None);

            // Assert – URL must use DWD Open Data POI base URL with stationId-BEOB.csv pattern
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("opendata.dwd.de/weather/weather_reports/poi/");
            handler.CapturedRequestUri.Should().Contain("-BEOB.csv");
        }

        [Fact]
        public async Task DwdObservationService_GetObservationAsync_ReturnsNull_WhenStationApiFails_AndMetarFails()
        {
            // Arrange – both DWD and METAR fallback return non-success
            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.InternalServerError));
            using var http = new HttpClient(handler);
            var metarService = new MetarObservationService(http, NullLogger.Instance);
            var service = new DwdObservationService(http, NullLogger.Instance, metarService);

            // Act
            var result = await service.GetAsync(52.47, 13.40, CancellationToken.None);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task DwdObservationService_GetObservationAsync_ReturnsObservation_WhenCsvValid()
        {
            // Arrange – minimal DWD POI CSV (4 lines, semicolon-separated); columns are located
            // by their English header name, so only the used columns need real names
            var csvFields = new string[38];
            Array.Fill(csvFields, "---");
            var headerFields = new string[csvFields.Length];
            for (var i = 0; i < headerFields.Length; i++) headerFields[i] = $"unused_{i}";

            void Set(int index, string name, string value)
            {
                headerFields[index] = name;
                csvFields[index] = value;
            }

            csvFields[0] = "15.08.26";   // date DD.MM.YY
            csvFields[1] = "12:00";       // time HH:MM UTC
            Set(2, "cloud_cover_total", "25");                                          // % → 2 oktas (Few)
            Set(5, "dew_point_temperature_at_2_meter_above_ground", "14,5");            // °C (decimal comma)
            Set(9, "dry_bulb_temperature_at_2_meter_above_ground", "22,3");             // °C
            Set(14, "horizontal_visibility", "10");                                     // km
            Set(18, "maximum_wind_speed_as_10_minutes_mean_during_last_hour", "30");    // not the gust
            Set(21, "maximum_wind_speed_last_hour", "50");                              // gust km/h
            Set(22, "mean_wind_direction_during_last_10 min_at_10_meters_above_ground", "270");
            Set(23, "mean_wind_speed_during last_10_min_at_10_meters_above_ground", "20");
            Set(33, "precipitation_amount_last_hour", "0");
            Set(35, "present_weather", "10");
            Set(36, "pressure_reduced_to_mean_sea_level", "1015,2");
            Set(37, "relative_humidity", "62");

            // DWD CSV: English header line, units line, German header, data line
            var header = string.Join(";", headerFields);
            var units = string.Join(";", Enumerable.Repeat("unit", csvFields.Length));
            var germanHeader = string.Join(";", Enumerable.Repeat("Feld", csvFields.Length));
            var dataLine = string.Join(";", csvFields);
            var csv = $"{header}\n{units}\n{germanHeader}\n{dataLine}\n";

            var handler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(csv, Encoding.UTF8, "text/csv") });
            using var http = new HttpClient(handler);
            var metarService = new MetarObservationService(http, NullLogger.Instance);
            var service = new DwdObservationService(http, NullLogger.Instance, metarService);

            // Act – Berlin coords route to station 10637
            var result = await service.GetAsync(52.47, 13.40, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.Source.Should().Be("DWD");
            result.Region.Should().Be(WeatherRegion.Germany);
            result.TemperatureCelsius.Should().BeApproximately(22.3, 0.001);
            result.DewPointCelsius.Should().BeApproximately(14.5, 0.001);
            result.WindSpeedKmh.Should().BeApproximately(20.0, 0.001);
            result.WindGustKmh.Should().BeApproximately(50.0, 0.001);
            result.WindDirectionDegrees.Should().BeApproximately(270.0, 0.001);
            result.PressureHpa.Should().BeApproximately(1015.2, 0.001);
            result.RelativeHumidity.Should().BeApproximately(62.0, 0.001);
            result.VisibilityKm.Should().BeApproximately(10.0, 0.001);
            result.CloudCover.Should().Be("Few");
            result.Timestamp.Should().Be(new DateTimeOffset(2026, 8, 15, 12, 0, 0, TimeSpan.Zero));
        }

        [Fact]
        public async Task JmaObservationService_SendsCorrectLatestTimeUrl()
        {
            // Arrange – capture the very first request (latest_time.txt); 404 causes
            // the service to fall back to METAR without making further JMA calls.
            var handler = new RequestCapturingHandler(
                new HttpResponseMessage(HttpStatusCode.NotFound));
            var metarHandler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
            using var metarHttp = new HttpClient(metarHandler);
            var metarService = new MetarObservationService(metarHttp, NullLogger.Instance);
            using var http = new HttpClient(handler);
            var service = new JmaObservationService(http, NullLogger.Instance, metarService);

            // Act
            await service.GetAsync(35.68, 139.77, CancellationToken.None);

            // Assert
            handler.CapturedRequestUri.Should().NotBeNull();
            handler.CapturedRequestUri.Should().Contain("jma.go.jp/bosai/amedas/data/latest_time.txt");
        }

        [Fact]
        public async Task JmaObservationService_SendsCorrectStationTableUrl()
        {
            // Arrange – latest_time returns a valid timestamp; station table and map snapshot
            // are fetched in parallel (Task.WhenAll), so collect all captured URIs.
            var timestamp = "2026-08-15T12:00:00+09:00";
            var capturedUris = new System.Collections.Concurrent.ConcurrentBag<string>();
            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                if (uri.Contains("latest_time.txt"))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(timestamp, Encoding.UTF8, "text/plain") };
                capturedUris.Add(uri);
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            var metarHandler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
            using var metarHttp = new HttpClient(metarHandler);
            var metarService = new MetarObservationService(metarHttp, NullLogger.Instance);
            using var http = new HttpClient(handler);
            var service = new JmaObservationService(http, NullLogger.Instance, metarService);

            // Act
            await service.GetAsync(35.68, 139.77, CancellationToken.None);

            // Assert – one of the parallel calls must be the station table URL
            capturedUris.Should().Contain(uri => uri.Contains("jma.go.jp/bosai/amedas/const/amedastable.json"));
        }

        [Fact]
        public async Task JmaObservationService_SendsCorrectMapDataUrl()
        {
            // Arrange – latest_time and station table succeed; map snapshot call is captured.
            var timestamp = "2026-08-15T12:00:00+09:00";   // → yyyyMMddHH0000 = 202608151200 0000
            var stationTableJson = """{"44132":{"lat":[35,41.4],"lon":[139,45.9],"alt":25,"kjName":"東京","enName":"Tokyo"}}""";

            string? mapUri = null;
            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                if (uri.Contains("latest_time.txt"))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(timestamp, Encoding.UTF8, "text/plain") };
                if (uri.Contains("amedastable.json"))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(stationTableJson, Encoding.UTF8, "application/json") };
                // map snapshot URL
                mapUri = uri;
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            var metarHandler = new RoutingHandler((_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
            using var metarHttp = new HttpClient(metarHandler);
            var metarService = new MetarObservationService(metarHttp, NullLogger.Instance);
            using var http = new HttpClient(handler);
            var service = new JmaObservationService(http, NullLogger.Instance, metarService);

            // Act
            await service.GetAsync(35.68, 139.77, CancellationToken.None);

            // Assert – URL must target the map snapshot with the formatted timestamp
            mapUri.Should().NotBeNull();
            mapUri.Should().Contain("jma.go.jp/bosai/amedas/data/map/");
            mapUri.Should().Contain("2026081512");  // yyyyMMddHH portion
            mapUri.Should().EndWith(".json");
        }

        [Fact]
        public async Task JmaObservationService_GetObservationAsync_FallsBackToMetar_WhenLatestTimeFails()
        {
            // Arrange – latest_time returns 503; METAR returns one station
            var metarJson = """
                [{"icaoId":"RJTT","name":"Tokyo Haneda","lat":35.55,"lon":139.78,"temp":28.0,"obsTime":1717200000}]
                """;
            var handler = new RoutingHandler((request, _) =>
            {
                var uri = request.RequestUri!.ToString();
                if (uri.Contains("latest_time.txt"))
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                return new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(metarJson, Encoding.UTF8, "application/json") };
            });
            using var http = new HttpClient(handler);
            var metarService = new MetarObservationService(http, NullLogger.Instance);
            var service = new JmaObservationService(http, NullLogger.Instance, metarService);

            // Act
            var result = await service.GetAsync(35.68, 139.77, CancellationToken.None);

            // Assert – fell back to METAR, region stamped as Japan
            result.Should().NotBeNull();
            result!.Source.Should().Be("METAR");
            result.Region.Should().Be(WeatherRegion.Japan);
        }
    }
}
