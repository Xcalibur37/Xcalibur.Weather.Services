using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Services.Weather;
using Xcalibur.Weather.Services.Weather.Bom;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for the BOM warnings and Meteoalarm country support in <see cref="WeatherAlertService"/>.
    /// </summary>
    public sealed class WeatherAlertServiceBomTests
    {
        private const string Future = "2099-01-01T00:00:00+00:00";

        [Fact]
        public async Task GetBomAlertsAsync_DownloadsOnlyWarningsForTheState()
        {
            var source = new FakeBomFileSource(new Dictionary<string, string?>
            {
                ["IDN21013.cap.xml"] = Cap(Info("Severe heatwave warning for New South Wales")),
                ["IDV21037.cap.xml"] = Cap(Info("Severe Weather Warning for Mallee")),
                ["IDN21013.amoc.xml"] = null,
                ["IDN11060.xml"] = null,
            });

            var result = await Service(source).GetBomAlertsAsync(TestContext.Current.CancellationToken, "nsw");

            source.Downloads.Should().Equal("IDN21013.cap.xml");
            var warning = result!.Data.Should().ContainSingle().Which;
            warning.Type.Should().Be("Severe heatwave warning");
            warning.Category.Should().Be("Met");
            warning.State.Should().Be("NSW");
            warning.WarningLevel.Should().Be("Severe");
            warning.Areas.Should().Equal("New South Wales: Hunter");
            warning.Instruction.Should().Be("Stay cool.\nDrink water.");
        }

        [Fact]
        public async Task GetBomAlertsAsync_UsesNewSouthWalesProducts_ForTheAct()
        {
            var source = new FakeBomFileSource(new Dictionary<string, string?>
            {
                ["IDN21013.cap.xml"] = Cap(Info("Severe heatwave warning for New South Wales")),
            });

            var result = await Service(source).GetBomAlertsAsync(TestContext.Current.CancellationToken, "act");

            result!.Data.Should().ContainSingle().Which.State.Should().Be("ACT");
        }

        [Fact]
        public async Task GetBomAlertsAsync_SkipsCancelledExpiredAndAllClearWarnings()
        {
            var source = new FakeBomFileSource(new Dictionary<string, string?>
            {
                ["IDQ20900.cap.xml"] = Cap(
                    Info("Flood Watch for Stewart River"),
                    Info("Flood Watch for Normanby River", expires: "2000-01-01T00:00:00+00:00"),
                    Info("Flood Watch for Jeannie River", responseType: "AllClear")),
                ["IDQ21013.cap.xml"] = CapMessage("Cancel", Info("Severe heatwave warning for Queensland")),
            });

            var result = await Service(source).GetBomAlertsAsync(TestContext.Current.CancellationToken, "qld");

            result!.Data.Should().ContainSingle().Which.Title.Should().Be("Flood Watch for Stewart River");
        }

        [Fact]
        public async Task GetBomAlertsAsync_KeepsOtherWarnings_WhenOneDownloadFails()
        {
            var source = new FakeBomFileSource(new Dictionary<string, string?>
            {
                ["IDS21038.cap.xml"] = Cap(Info("Severe Weather Warning for Riverland")),
                ["IDS20290.cap.xml"] = null,
            });

            var result = await Service(source).GetBomAlertsAsync(TestContext.Current.CancellationToken, "sa");

            result!.Data.Should().ContainSingle();
        }

        [Fact]
        public async Task GetBomAlertsAsync_ReturnsNull_WhenEveryDownloadFails()
        {
            var source = new FakeBomFileSource(new Dictionary<string, string?> { ["IDS20290.cap.xml"] = null });

            var result = await Service(source).GetBomAlertsAsync(TestContext.Current.CancellationToken, "sa");

            result.Should().BeNull();
        }

        [Fact]
        public async Task GetBomAlertsAsync_ReturnsNull_WhenListingFails()
        {
            var result = await Service(new FakeBomFileSource(null)).GetBomAlertsAsync(TestContext.Current.CancellationToken);

            result.Should().BeNull();
        }

        [Fact]
        public async Task TestBomAlertsApi_ReflectsWhetherProductsCanBeListed()
        {
            var available = new FakeBomFileSource(new Dictionary<string, string?> { ["IDS20290.cap.xml"] = null });

            (await Service(available).TestBomAlertsApi(TestContext.Current.CancellationToken)).Should().BeTrue();
            (await Service(new FakeBomFileSource(null)).TestBomAlertsApi(TestContext.Current.CancellationToken))
                .Should().BeFalse();
        }

        [Theory]
        [InlineData("AT", true)]
        [InlineData("gb", true)]
        [InlineData("Czech Republic", true)]
        [InlineData("US", false)]
        public void IsMeteoalarmCountrySupported_AcceptsNamesAndIsoCodes(string country, bool expected)
        {
            WeatherAlertService.IsMeteoalarmCountrySupported(country).Should().Be(expected);
        }

        private static WeatherAlertService Service(IBomFileSource source) =>
            new(new HttpClient(), NullLogger<WeatherAlertService>.Instance, source);

        private static string Info(string headline, string expires = Future, string responseType = "Prepare") =>
            $"""
             <info>
               <category>Met</category>
               <event>Weather</event>
               <responseType>{responseType}</responseType>
               <severity>Severe</severity>
               <expires>{expires}</expires>
               <headline>{headline}</headline>
               <instruction>  Stay cool.
                 Drink water.  </instruction>
               <area><areaDesc>New South Wales: Hunter</areaDesc></area>
             </info>
             """;

        private static string Cap(params string[] infos) => CapMessage("Alert", infos);

        private static string CapMessage(string messageType, params string[] infos) =>
            $"""
             <alert xmlns="urn:oasis:names:tc:emergency:cap:1.2">
               <identifier>test</identifier>
               <status>Actual</status>
               <msgType>{messageType}</msgType>
               {string.Concat(infos)}
             </alert>
             """;

        private sealed class FakeBomFileSource(Dictionary<string, string?>? files) : IBomFileSource
        {
            public List<string> Downloads { get; } = [];

            public Task<IReadOnlyList<string>> ListFilesAsync(CancellationToken token) =>
                files is null
                    ? Task.FromException<IReadOnlyList<string>>(new WebException("unavailable"))
                    : Task.FromResult<IReadOnlyList<string>>(files.Keys.ToList());

            public Task<Stream> DownloadAsync(string fileName, CancellationToken token)
            {
                lock (Downloads) Downloads.Add(fileName);
                return files![fileName] is { } content
                    ? Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(content)))
                    : Task.FromException<Stream>(new WebException("missing"));
            }
        }
    }
}
