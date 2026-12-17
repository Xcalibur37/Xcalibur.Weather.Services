using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RichardSzalay.MockHttp;
using Xcalibur.Weather.Models.Implementation.Geocoding;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests.Observations;

public sealed class WeatherObservationServiceTests
{
    private const double DenverLatitude = 39.7392;
    private const double DenverLongitude = -104.9903;

    private const string PointsUrl = "https://api.weather.gov/points/*";
    private const string MetarUrl = "https://aviationweather.gov/api/data/metar*";

    private static string PointsJson(string stationsUrl) => $$"""
        {
            "properties": {
                "observationStations": "{{stationsUrl}}"
            }
        }
        """;

    private const string StationsListUrl = "https://api.weather.gov/gridpoints/BOU/62,60/stations";

    private static string StationsJson(params string[] stationIds)
    {
        if (stationIds.Length == 0) stationIds = ["KDEN"];
        var features = string.Join(",", stationIds.Select(id => $$"""
            {
                "id": "https://api.weather.gov/stations/{{id}}",
                "properties": {
                    "stationIdentifier": "{{id}}",
                    "name": "Denver International Airport",
                    "elevation": { "value": 1655.0, "unitCode": "wmoUnit:m" },
                    "distance": { "value": 14200.0, "unitCode": "wmoUnit:m" }
                },
                "geometry": {
                    "type": "Point",
                    "coordinates": [-104.6567, 39.8561]
                }
            }
            """));
        return $"{{\"features\": [{features}]}}";
    }

    private static string ObservationJson(DateTimeOffset timestamp, bool includeTemperature = true) => $$"""
        {
            "properties": {
                "timestamp": "{{timestamp.UtcDateTime:yyyy-MM-ddTHH:mm:ss}}+00:00",
                "textDescription": "Partly Cloudy"{{(includeTemperature ? ",\n                \"temperature\": { \"value\": 22.5, \"unitCode\": \"wmoUnit:degC\" }" : "")}}
            }
        }
        """;

    private static string MetarJson(DateTimeOffset obsTime) => $$"""
        [
            {
                "icaoId": "KDEN",
                "name": "Denver International Airport",
                "lat": 39.8561,
                "lon": -104.6567,
                "temp": 22.5,
                "dewp": 8.3,
                "wdir": 270.0,
                "wspd": 8.0,
                "slp": 1013.0,
                "visib": "6",
                "obsTime": {{obsTime.ToUnixTimeSeconds()}}
            }
        ]
        """;

    private static AddressLocationModel Location(string? country, string lat = "39.7392", string lon = "-104.9903") =>
        new() { Latitude = lat, Longitude = lon, Country = country, City = "Denver" };

    private static MockHttpMessageHandler NwsMock(DateTimeOffset obsTime, string stationId = "KDEN")
    {
        var nws = new MockHttpMessageHandler();
        nws.When(PointsUrl).Respond("application/geo+json", PointsJson(StationsListUrl));
        nws.When(StationsListUrl).Respond("application/geo+json", StationsJson(stationId));
        nws.When($"https://api.weather.gov/stations/{stationId}/observations/latest")
            .Respond("application/geo+json", ObservationJson(obsTime));
        return nws;
    }

    [Fact]
    public async Task GetObservationAsync_ConvertsRegionalTimestampToStationLocalOffset()
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddMinutes(-10)), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(Location(null), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Region.Should().Be(WeatherRegion.UnitedStates);
        observation.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(-7));
    }

    [Fact]
    public async Task GetObservationAsync_WhenRegionalServiceFails_UsesMetarFallbackAndPreservesRegion()
    {
        var nws = new MockHttpMessageHandler();
        nws.When(PointsUrl).Respond(HttpStatusCode.InternalServerError);
        var metar = new MockHttpMessageHandler();
        metar.When(MetarUrl).Respond("application/json", MetarJson(DateTimeOffset.UtcNow.AddMinutes(-10)));

        var observation = await BuildService(nws, metar)
            .GetObservationAsync(Location(null), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Region.Should().Be(WeatherRegion.UnitedStates);
        observation.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(-7));
    }

    [Fact]
    public async Task GetObservationAsync_WhenRegionalObservationIsStale_PrefersRecentMetar()
    {
        var nws = NwsMock(DateTimeOffset.UtcNow.AddHours(-10));
        var metar = new MockHttpMessageHandler();
        metar.When(MetarUrl).Respond("application/json", MetarJson(DateTimeOffset.UtcNow.AddMinutes(-5)));

        var observation = await BuildService(nws, metar)
            .GetObservationAsync(Location(null), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Source.Should().NotBe("NWS");
        observation.Region.Should().Be(WeatherRegion.UnitedStates);
    }

    [Fact]
    public async Task GetObservationAsync_WhenRegionalIsStaleAndMetarUnavailable_ReturnsRegionalObservation()
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddHours(-10)), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(Location(null), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Source.Should().Be("NWS");
    }

    [Fact]
    public async Task GetObservationAsync_WhenNearestNwsStationIsStale_UsesNextStation()
    {
        var nws = new MockHttpMessageHandler();
        nws.When(PointsUrl).Respond("application/geo+json", PointsJson(StationsListUrl));
        nws.When(StationsListUrl).Respond("application/geo+json", StationsJson("KAAA", "KBBB"));
        nws.When("https://api.weather.gov/stations/KAAA/observations/latest")
            .Respond("application/geo+json", ObservationJson(DateTimeOffset.UtcNow.AddHours(-12)));
        nws.When("https://api.weather.gov/stations/KBBB/observations/latest")
            .Respond("application/geo+json", ObservationJson(DateTimeOffset.UtcNow.AddMinutes(-15)));

        var observation = await BuildService(nws, new MockHttpMessageHandler())
            .GetObservationAsync(Location(null), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.StationId.Should().Be("KBBB");
    }

    [Fact]
    public async Task GetObservationAsync_WithLocation_UsesCountryToSelectRegion()
    {
        var nws = new MockHttpMessageHandler();
        var points = nws.When(PointsUrl).Respond("application/geo+json", PointsJson(StationsListUrl));
        var metar = new MockHttpMessageHandler();
        metar.When(MetarUrl).Respond("application/json", MetarJson(DateTimeOffset.UtcNow.AddMinutes(-5)));

        // US-style coordinates, but the country is Mexico: NWS must not be queried
        var observation = await BuildService(nws, metar)
            .GetObservationAsync(Location("Mexico"), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Region.Should().Be(WeatherRegion.GlobalFallback);
        nws.GetMatchCount(points).Should().Be(0);
    }

    [Theory]
    [InlineData("US")]
    [InlineData("United States")]
    [InlineData(null)]
    public async Task GetObservationAsync_WithUsLocation_UsesNws(string? country)
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddMinutes(-10)), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(Location(country), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Source.Should().Be("NWS");
        observation.Region.Should().Be(WeatherRegion.UnitedStates);
    }

    [Fact]
    public async Task GetObservationAsync_WithTimeZoneId_UsesTimeZoneOffset()
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddMinutes(-10)), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(Location("US"), CancellationToken.None, "Asia/Kolkata");

        observation.Should().NotBeNull();
        observation!.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(5.5));
    }

    [Fact]
    public async Task GetObservationAsync_WithInvalidTimeZoneId_FallsBackToLongitudeOffset()
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddMinutes(-10)), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(Location("US"), CancellationToken.None, "Not/AZone");

        observation.Should().NotBeNull();
        observation!.Timestamp!.Value.Offset.Should().Be(TimeSpan.FromHours(-7));
    }

    [Theory]
    [InlineData(null, "-104.9")]
    [InlineData("39.7", null)]
    [InlineData("abc", "def")]
    public async Task GetObservationAsync_WithInvalidCoordinates_ReturnsNull(string? lat, string? lon)
    {
        var service = BuildService(new MockHttpMessageHandler(), new MockHttpMessageHandler());

        var observation = await service.GetObservationAsync(
            new AddressLocationModel { Latitude = lat, Longitude = lon, Country = "US" }, CancellationToken.None);

        observation.Should().BeNull();
    }

    [Fact]
    public async Task GetObservationAsync_WithNullLocation_Throws()
    {
        var service = BuildService(new MockHttpMessageHandler(), new MockHttpMessageHandler());

        var act = () => service.GetObservationAsync((AddressLocationModel)null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Theory]
    [InlineData("US", WeatherRegion.UnitedStates)]
    [InlineData("Canada", WeatherRegion.Canada)]
    [InlineData("GB", WeatherRegion.UnitedKingdom)]
    [InlineData("Deutschland", WeatherRegion.Germany)]
    [InlineData("France", WeatherRegion.France)]
    [InlineData("JP", WeatherRegion.Japan)]
    [InlineData("Australia", WeatherRegion.Australia)]
    [InlineData("Ireland", WeatherRegion.GlobalFallback)]
    public void ObservationRegionResolver_WithCountry_OverridesCoordinateBoxes(string country, WeatherRegion expected)
    {
        // Toronto coordinates fall inside the US box; the country must win
        ObservationRegionResolver.DetermineRegion(Location(country, "43.65", "-79.38"), 43.65, -79.38)
            .Should().Be(expected);
    }

    [Fact]
    public async Task GetObservationAsync_WhenCancelled_Throws()
    {
        var service = BuildService(NwsMock(DateTimeOffset.UtcNow.AddMinutes(-10)), new MockHttpMessageHandler());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = () => service.GetObservationAsync(Location("US"), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task GetObservationAsync_RepeatedCall_UsesCacheUntilItExpires()
    {
        var time = new MutableTimeProvider();
        var nws = new MockHttpMessageHandler();
        nws.When(PointsUrl).Respond("application/geo+json", PointsJson(StationsListUrl));
        nws.When(StationsListUrl).Respond("application/geo+json", StationsJson("KDEN"));
        var observation = nws.When("https://api.weather.gov/stations/KDEN/observations/latest")
            .Respond("application/geo+json", ObservationJson(time.GetUtcNow().AddMinutes(-10)));
        var service = BuildService(nws, new MockHttpMessageHandler(), time);

        var first = await service.GetObservationAsync(Location("US"), CancellationToken.None);
        var second = await service.GetObservationAsync(Location("US"), CancellationToken.None);

        first.Should().NotBeNull();
        second.Should().BeSameAs(first);
        nws.GetMatchCount(observation).Should().Be(1);

        time.Advance(TimeSpan.FromMinutes(6));
        await service.GetObservationAsync(Location("US"), CancellationToken.None);

        nws.GetMatchCount(observation).Should().Be(2);
    }

    [Fact]
    public async Task GetObservationAsync_WhenStationIsTooFar_PrefersNearbyMetar()
    {
        var nws = new MockHttpMessageHandler();
        nws.When(PointsUrl).Respond("application/geo+json", PointsJson(StationsListUrl));
        nws.When(StationsListUrl).Respond("application/geo+json", StationsJson("KDEN").Replace("14200.0", "250000.0"));
        nws.When("https://api.weather.gov/stations/KDEN/observations/latest")
            .Respond("application/geo+json", ObservationJson(DateTimeOffset.UtcNow.AddMinutes(-10)));
        var metar = new MockHttpMessageHandler();
        metar.When(MetarUrl).Respond("application/json", MetarJson(DateTimeOffset.UtcNow.AddMinutes(-5)));

        var observation = await BuildService(nws, metar).GetObservationAsync(Location("US"), CancellationToken.None);

        observation.Should().NotBeNull();
        observation!.Source.Should().NotBe("NWS");
        observation.Region.Should().Be(WeatherRegion.UnitedStates);
    }

    [Fact]
    public async Task GetObservationAsync_ForRegionWithBuiltInFallback_DoesNotCallMetarAgain()
    {
        var metar = new MockHttpMessageHandler();
        var metarRequest = metar.When(MetarUrl).Respond("application/json", MetarJson(DateTimeOffset.UtcNow));

        await BuildService(new MockHttpMessageHandler(), metar)
            .GetObservationAsync(Location("Germany", "52.52", "13.40"), CancellationToken.None);

        metar.GetMatchCount(metarRequest).Should().Be(0);
    }

    [Fact]
    public async Task GetObservationAsync_WithCustomProviders_UsesRegionalProviderThenFallback()
    {
        var regional = new StubProvider(null);
        var fallback = new StubProvider(new WeatherObservation
        {
            StationId = "FALLBACK",
            TemperatureCelsius = 10,
            Timestamp = DateTimeOffset.UtcNow.AddMinutes(-5),
            Latitude = 39.8,
            Longitude = -104.6
        });
        var service = new WeatherObservationService(NullLogger.Instance,
            new Dictionary<WeatherRegion, IObservationProvider> { [WeatherRegion.UnitedStates] = regional },
            fallback);

        var observation = await service.GetObservationAsync(Location("US"), CancellationToken.None);

        regional.Calls.Should().Be(1);
        fallback.Calls.Should().Be(1);
        observation!.StationId.Should().Be("FALLBACK");
        observation.Region.Should().Be(WeatherRegion.UnitedStates);
    }

    private sealed class StubProvider(WeatherObservation? result) : IObservationProvider
    {
        public int Calls { get; private set; }

        public Task<WeatherObservation?> GetAsync(
            double latitude, double longitude, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public void ObservationRegionResolver_WithoutCountry_UsesCoordinates()
    {
        ObservationRegionResolver.DetermineRegion(Location(null), DenverLatitude, DenverLongitude)
            .Should().Be(WeatherRegion.UnitedStates);
    }

    private static WeatherObservationService BuildService(
        MockHttpMessageHandler nwsMock, MockHttpMessageHandler metarMock, TimeProvider? timeProvider = null)
    {
        var logger = NullLogger.Instance;
        var noopMock = new MockHttpMessageHandler();
        var noopMetar = new MetarObservationService(noopMock.ToHttpClient(), logger);

        return new WeatherObservationService(
            logger,
            new NwsObservationService(nwsMock.ToHttpClient(), logger, timeProvider),
            new EcccObservationService(noopMock.ToHttpClient(), logger),
            new MetOfficeObservationService(noopMock.ToHttpClient(), logger, noopMetar),
            new DwdObservationService(noopMock.ToHttpClient(), logger, noopMetar),
            new MeteoFranceObservationService(noopMock.ToHttpClient(), logger, noopMetar),
            new JmaObservationService(noopMock.ToHttpClient(), logger, noopMetar),
            new BomObservationService(noopMock.ToHttpClient(), logger, noopMetar),
            new MetarObservationService(metarMock.ToHttpClient(), logger),
            timeProvider);
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
