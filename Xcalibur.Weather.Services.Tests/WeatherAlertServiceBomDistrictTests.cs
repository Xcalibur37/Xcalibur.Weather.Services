using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xcalibur.Weather.Services.Weather;
using Xcalibur.Weather.Services.Weather.Bom;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Tests for limiting BOM warnings to the districts that cover a location.
    /// </summary>
    public sealed class WeatherAlertServiceBomDistrictTests
    {
        private const string Latitude = "-33.5";
        private const string Longitude = "151.5";

        [Fact]
        public async Task GetBomAlertsAsync_KeepsOnlyWarningsCoveringTheLocation()
        {
            var files = new FakeFiles(new()
            {
                ["IDN21000.cap.xml"] = Cap("Here", "NSW_PW001"),
                ["IDN21001.cap.xml"] = Cap("Elsewhere", "NSW_PW002"),
                ["IDN21002.cap.xml"] = Cap("Both", "NSW_PW002", "NSW_PW001"),
                ["IDN21003.cap.xml"] = Cap("Unknown area", "NSW_RS123"),
                ["IDV21000.cap.xml"] = Cap("Far away", "VIC_PW001"),
            });

            var result = await Service(files, Districts()).GetBomAlertsAsync(
                TestContext.Current.CancellationToken, "nsw", Latitude, Longitude);

            result!.Data.Select(w => w.Title).Should().BeEquivalentTo("Here", "Both", "Unknown area");
            files.Downloads.Should().NotContain("IDV21000.cap.xml");
        }

        [Fact]
        public async Task GetBomAlertsAsync_TakesTheStateFromTheDistricts_NotTheGivenCode()
        {
            var files = new FakeFiles(new()
            {
                ["IDN21000.cap.xml"] = Cap("New South Wales", "NSW_PW001"),
                ["IDV21000.cap.xml"] = Cap("Victoria", "VIC_PW001"),
            });

            var result = await Service(files, Districts()).GetBomAlertsAsync(
                TestContext.Current.CancellationToken, "vic", Latitude, Longitude);

            result!.Data.Should().ContainSingle().Which.State.Should().Be("NSW");
            files.Downloads.Should().Equal("IDN21000.cap.xml");
        }

        [Theory]
        [InlineData("151.95", 1)] // About 5 km outside the marine zone
        [InlineData("151.5", 0)]  // Far inland of it
        public async Task GetBomAlertsAsync_AppliesMarineWarningsNearTheZone(string longitude, int expected)
        {
            var files = new FakeFiles(new() { ["IDN20400.cap.xml"] = Cap("Marine", "NSW_MW001") });
            var boundaries = Districts();
            boundaries.Add("IDM00003", ("NSW_MW001", Square(-33.5, 152.5, 0.5)));

            var result = await Service(files, boundaries).GetBomAlertsAsync(
                TestContext.Current.CancellationToken, "nsw", Latitude, longitude);

            result!.Data.Should().HaveCount(expected);
        }

        [Theory]
        [InlineData(151.8, true)]  // Victoria's district starts about 28 km away
        [InlineData(152.3, false)] // About 74 km away
        public async Task GetBomAlertsAsync_ChecksNeighbouringStatesWithin50Km(double districtEdge, bool expected)
        {
            var files = new FakeFiles(new()
            {
                ["IDN21000.cap.xml"] = Cap("Here", "NSW_PW001"),
                ["IDV21000.cap.xml"] = Cap("Next door", "VIC_PW002"),
            });
            var boundaries = new FakeBoundaries();
            boundaries.Add("IDM00001",
                ("NSW_PW001", Square(-33.5, 151.5, 0.2)),
                ("VIC_PW002", Square(-33.5, districtEdge + 0.2, 0.2)));

            await Service(files, boundaries).GetBomAlertsAsync(
                TestContext.Current.CancellationToken, "nsw", Latitude, Longitude);

            files.Downloads.Contains("IDV21000.cap.xml").Should().Be(expected);
        }

        [Fact]
        public async Task GetBomAlertsAsync_HidesDistrictWarnings_UntilBoundariesAreDownloaded()
        {
            var files = new FakeFiles(new()
            {
                ["IDN21000.cap.xml"] = Cap("Here", "NSW_PW001"),
                ["IDN21001.cap.xml"] = Cap("Elsewhere", "NSW_PW002"),
                ["IDN21002.cap.xml"] = Cap("No district", "NSW_RS123"),
            });

            var result = await Service(files, new FakeBoundaries()).GetBomAlertsAsync(
                TestContext.Current.CancellationToken, "nsw", Latitude, Longitude);

            result!.Data.Select(w => w.Title).Should().Equal("No district");
        }

        [Fact]
        public async Task BomBoundaryCache_DownloadsOnce()
        {
            var directory = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var files = new FakeFiles([]) { Archive = EmptyZip() };
                var cache = new BomBoundaryCache(files, directory);

                for (var i = 0; i < 2; i++)
                {
                    await using var stream = await cache.OpenAsync("IDM00001", TestContext.Current.CancellationToken);
                    stream!.Length.Should().Be(EmptyZip().Length);
                }

                files.Downloads.Should().ContainSingle();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public async Task BomBoundaryCache_ServesAnOldFile_WhileRefreshingIt()
        {
            var directory = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var path = Path.Combine(directory, "IDM00001.zip");
                await File.WriteAllTextAsync(path, "old", TestContext.Current.CancellationToken);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-31));
                var release = new TaskCompletionSource();
                var files = new FakeFiles([]) { Archive = EmptyZip(), Delay = release.Task };
                var cache = new BomBoundaryCache(files, directory);

                await using (var stream = await cache.OpenAsync("IDM00001", TestContext.Current.CancellationToken))
                {
                    stream!.Length.Should().Be(3);
                }

                release.SetResult();
                Func<Task> isRefreshed = () =>
                {
                    new FileInfo(path).Length.Should().Be(EmptyZip().Length);
                    return Task.CompletedTask;
                };
                await isRefreshed.Should().NotThrowAfterAsync(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public async Task BomBoundaryCache_DoesNotKeepATruncatedDownload()
        {
            var directory = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var files = new FakeFiles([]) { Archive = EmptyZip()[..10] };
                var cache = new BomBoundaryCache(files, directory);

                var act = () => cache.OpenAsync("IDM00001", TestContext.Current.CancellationToken);

                await act.Should().ThrowAsync<InvalidDataException>();
                Directory.GetFiles(directory).Should().BeEmpty();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public async Task BomBoundaryCache_ReturnsNull_ThenNotifies_WhenTheFirstDownloadIsSlow()
        {
            var directory = Directory.CreateTempSubdirectory().FullName;
            var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler handler = (_, _) => notified.TrySetResult();
            BomBoundaryCache.LateDownloadCompleted += handler;
            try
            {
                var release = new TaskCompletionSource();
                var files = new FakeFiles([]) { Archive = EmptyZip(), Delay = release.Task };
                var cache = new BomBoundaryCache(files, directory, TimeSpan.FromMilliseconds(50));

                (await cache.OpenAsync("IDM00001", TestContext.Current.CancellationToken)).Should().BeNull();
                notified.Task.IsCompleted.Should().BeFalse();

                // The download carries on and serves a later request
                release.SetResult();
                await notified.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

                var later = new BomBoundaryCache(new FakeFiles([]), directory);
                await using var stream = await later.OpenAsync("IDM00001", TestContext.Current.CancellationToken);
                stream.Should().NotBeNull();
            }
            finally
            {
                BomBoundaryCache.LateDownloadCompleted -= handler;
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void BomBoundaryCache_DeletesAbandonedDownloads_OnLoad()
        {
            var directory = Directory.CreateTempSubdirectory().FullName;
            try
            {
                var abandoned = Path.Combine(directory, "IDM00001.zip.abandoned.tmp");
                var active = Path.Combine(directory, "IDM00007.zip.active.tmp");
                var cached = Path.Combine(directory, "IDM00003.zip");
                foreach (var file in new[] { abandoned, active, cached }) File.WriteAllText(file, "content");
                File.SetLastWriteTimeUtc(abandoned, DateTime.UtcNow.AddHours(-1));
                File.SetLastWriteTimeUtc(cached, DateTime.UtcNow.AddHours(-1));

                var cache = new BomBoundaryCache(new FakeFiles([]), directory);

                cache.Should().NotBeNull();
                Directory.GetFiles(directory).Should().BeEquivalentTo(active, cached);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static byte[] EmptyZip()
        {
            using var zip = new MemoryStream();
            new ZipArchive(zip, ZipArchiveMode.Create, true).Dispose();
            return zip.ToArray();
        }

        private static WeatherAlertService Service(IBomFileSource files, IBomBoundarySource boundaries) =>
            new(new HttpClient(), NullLogger<WeatherAlertService>.Instance, files, boundaries);

        private static FakeBoundaries Districts()
        {
            var boundaries = new FakeBoundaries();
            boundaries.Add("IDM00001",
                ("NSW_PW001", Square(-33.5, 151.5, 0.4)),
                ("NSW_PW002", Square(-30.0, 148.0, 0.4)),
                ("VIC_PW001", Square(-37.0, 145.0, 0.4)));
            return boundaries;
        }

        private static (double Latitude, double Longitude)[] Square(double latitude, double longitude, double half) =>
        [
            (latitude - half, longitude - half), (latitude + half, longitude - half),
            (latitude + half, longitude + half), (latitude - half, longitude + half),
            (latitude - half, longitude - half),
        ];

        private static string Cap(string headline, params string[] areaCodes) =>
            $"""
             <alert xmlns="urn:oasis:names:tc:emergency:cap:1.2">
               <identifier>{headline}</identifier>
               <status>Actual</status>
               <msgType>Alert</msgType>
               <info>
                 <headline>{headline}</headline>
                 {string.Concat(areaCodes.Select(code =>
                     $"<area><geocode><valueName>AMOC-AreaCode</valueName><value>{code}</value></geocode></area>"))}
               </info>
             </alert>
             """;

        private sealed class FakeFiles(Dictionary<string, string> files) : IBomFileSource
        {
            public List<string> Downloads { get; } = [];

            public Task Delay { get; init; } = Task.CompletedTask;

            public byte[]? Archive { get; init; }

            public Task<IReadOnlyList<string>> ListFilesAsync(CancellationToken token) =>
                Task.FromResult<IReadOnlyList<string>>(files.Keys.ToList());

            public async Task<Stream> DownloadAsync(string fileName, CancellationToken token)
            {
                lock (Downloads) Downloads.Add(fileName);
                await Delay;
                if (Archive is not null) return new MemoryStream(Archive);
                return files.TryGetValue(fileName, out var content)
                    ? new MemoryStream(Encoding.UTF8.GetBytes(content))
                    : throw new WebException("missing");
            }
        }

        // Builds the zipped shapefile and attribute table that BOM publishes
        private sealed class FakeBoundaries : IBomBoundarySource
        {
            private readonly Dictionary<string, byte[]> _products = [];

            public void Add(string productCode, params (string Code, (double Latitude, double Longitude)[] Ring)[] areas)
            {
                using var zip = new MemoryStream();
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
                {
                    using (var shapes = archive.CreateEntry($"{productCode}.shp").Open())
                    {
                        shapes.Write(new byte[100]);
                        foreach (var (_, ring) in areas) WriteShape(shapes, ring);
                    }
                    using var table = archive.CreateEntry($"{productCode}.dbf").Open();
                    WriteTable(table, areas.Select(a => a.Code).ToList());
                }
                _products[productCode] = zip.ToArray();
            }

            public Task<Stream?> OpenAsync(string productCode, CancellationToken token) =>
                Task.FromResult<Stream?>(
                    _products.TryGetValue(productCode, out var content) ? new MemoryStream(content) : null);

            private static void WriteShape(Stream stream, (double Latitude, double Longitude)[] ring)
            {
                var content = new byte[48 + ring.Length * 16];
                BinaryPrimitives.WriteInt32LittleEndian(content, 5);
                BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(36), 1);
                BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(40), ring.Length);
                for (var i = 0; i < ring.Length; i++)
                {
                    BinaryPrimitives.WriteDoubleLittleEndian(content.AsSpan(48 + i * 16), ring[i].Longitude);
                    BinaryPrimitives.WriteDoubleLittleEndian(content.AsSpan(56 + i * 16), ring[i].Latitude);
                }

                var header = new byte[8];
                BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), content.Length / 2);
                stream.Write(header);
                stream.Write(content);
            }

            private static void WriteTable(Stream stream, List<string> codes)
            {
                const int length = 12;
                var header = new byte[65];
                BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), codes.Count);
                BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(8), (short)header.Length);
                BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(10), length + 1);
                "AAC"u8.CopyTo(header.AsSpan(32));
                header[48] = length;
                header[64] = 0x0D;
                stream.Write(header);
                foreach (var code in codes) stream.Write(Encoding.ASCII.GetBytes($" {code.PadRight(length)}"));
            }
        }
    }
}
