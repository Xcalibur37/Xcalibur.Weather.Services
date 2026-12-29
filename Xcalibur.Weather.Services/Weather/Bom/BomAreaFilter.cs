using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Services.WeatherAlert.Bom;
using Xcalibur.Weather.Services.Weather.Geo;

namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Determines which warnings cover a location, using the BOM area codes each warning names.
    /// </summary>
    internal static class BomAreaFilter
    {
        // Coastal waters do not reach inland, so marine warnings also apply to places this close to them
        private const double MarineRangeKm = 10;

        // Flood and marine warnings can matter across a state border
        private const double NearbyStateRangeKm = 50;

        private static readonly Regex AreaCode = new(@"^[A-Z]+_([A-Z]{2})\d+$");

        // Boundary product for each kind of area code
        private static readonly Dictionary<string, string> BoundaryProducts = new()
        {
            { "PW", "IDM00001" }, // Public weather districts
            { "MW", "IDM00003" }, // Marine zones
            { "FW", "IDM00007" }, // Fire weather districts
            { "ME", "IDM00014" }, // Metropolitan areas
            { "RC", "IDM00017" }, // River catchments
            { "FL", "IDM00020" }, // Flood watch areas
        };

        /// <summary>
        /// Finds the states with a forecast district at or near the location, as warnings are published per state.
        /// </summary>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="boundaries">The boundaries.</param>
        /// <param name="logger">The logger.</param>
        /// <param name="token">The token.</param>
        /// <returns>The state codes; empty when unknown.</returns>
        public static async Task<HashSet<string>> FindStatesAsync(
            double latitude, double longitude, IBomBoundarySource boundaries, ILogger logger, CancellationToken token)
        {
            var districts = await LocateAsync(
                BoundaryProducts["PW"], code => true, latitude, longitude, NearbyStateRangeKm, boundaries, logger, token);
            return (districts ?? []).Where(d => d.Value).Select(d => d.Key[..d.Key.IndexOf('_')]).ToHashSet();
        }

        /// <summary>
        /// Keeps the warnings whose areas cover the location.
        /// </summary>
        /// <param name="warnings">The warnings.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <param name="fallbackStates">The states to keep when a warning's areas cannot be checked; all states when empty.</param>
        /// <param name="boundaries">The boundaries.</param>
        /// <param name="logger">The logger.</param>
        /// <param name="token">The token.</param>
        /// <returns>The warnings for the location.</returns>
        public static async Task<List<BomWarningResponse>> FilterAsync(
            IReadOnlyCollection<(BomWarningResponse Warning, string State)> warnings, double latitude, double longitude,
            IReadOnlySet<string> fallbackStates, IBomBoundarySource boundaries, ILogger logger, CancellationToken token)
        {
            var products = warnings
                .SelectMany(w => w.Warning.AreaCodes)
                .Distinct()
                .Select(code => (Code: code, Product: GetBoundaryProduct(code)))
                .Where(c => c.Product is not null)
                .GroupBy(c => c.Product!, c => c.Code);

            var results = await Task.WhenAll(products.Select(async product =>
            {
                var codes = product.ToHashSet();
                var range = codes.First().Contains("_MW") ? MarineRangeKm : 0;
                return (Product: product.Key, Covers: await LocateAsync(
                    product.Key, codes.Contains, latitude, longitude, range, boundaries, logger, token));
            }));
            var covers = results.SelectMany(r => r.Covers ?? []).ToDictionary(r => r.Key, r => r.Value);
            var pending = results.Where(r => r.Covers is null).Select(r => r.Product).ToHashSet();

            return warnings
                .Where(w => Covers(w.Warning, covers, pending) ??
                            (fallbackStates.Count == 0 || fallbackStates.Contains(w.State)))
                .Select(w => w.Warning)
                .ToList();
        }

        // False while the boundaries needed are not downloaded, so warnings are never shown unfiltered meanwhile.
        // Null when the warning's areas cannot be checked at all.
        private static bool? Covers(BomWarningResponse warning, Dictionary<string, bool> covers, HashSet<string> pending)
        {
            var codes = warning.AreaCodes.Where(c => GetBoundaryProduct(c) is not null).ToList();
            if (codes.Any(c => covers.GetValueOrDefault(c))) return true;
            if (codes.Any(c => pending.Contains(GetBoundaryProduct(c)!))) return false;
            return codes.Count > 0 && codes.All(covers.ContainsKey) ? false : null;
        }

        private static string? GetBoundaryProduct(string code) =>
            AreaCode.Match(code) is { Success: true } match
                ? BoundaryProducts.GetValueOrDefault(match.Groups[1].Value)
                : null;

        // Whether each wanted area of the product is at the location (or within range of it). Null if the product
        // is not downloaded; empty if it cannot be read.
        private static async Task<Dictionary<string, bool>?> LocateAsync(
            string productCode, Func<string, bool> isWanted, double latitude, double longitude, double rangeKm,
            IBomBoundarySource boundaries, ILogger logger, CancellationToken token)
        {
            Stream? zip;
            try
            {
                zip = await boundaries.OpenAsync(productCode, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not download BOM boundaries {Product}", productCode);
                return null;
            }
            if (zip is null) return null;

            try
            {
                await using (zip)
                {
                    return Locate(zip, isWanted, latitude, longitude, rangeKm);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not read BOM boundaries {Product}", productCode);
                return [];
            }
        }

        private static Dictionary<string, bool> Locate(
            Stream zip, Func<string, bool> isWanted, double latitude, double longitude, double rangeKm)
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            var records = ReadRecordCodes(Entry(archive, ".dbf"));
            var covers = new Dictionary<string, bool>();

            using var shapes = Entry(archive, ".shp").Open();
            shapes.ReadExactly(new byte[100]);
            var header = new byte[8];
            for (var index = 0; index < records.Count; index++)
            {
                shapes.ReadExactly(header);
                var content = new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)) * 2];
                shapes.ReadExactly(content);

                var code = records[index];
                if (!isWanted(code)) continue;

                var rings = ReadRings(content);
                var isCovered = PolygonGeometry.Contains(rings, latitude, longitude) ||
                                (rangeKm > 0 &&
                                 PolygonGeometry.DistanceToEdgeKm(rings, latitude, longitude) <= rangeKm);
                covers[code] = isCovered || covers.GetValueOrDefault(code);
            }
            return covers;
        }

        private static ZipArchiveEntry Entry(ZipArchive archive, string extension) =>
            archive.Entries.First(e => e.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

        // Reads the "AAC" column of the dBASE table; rows are in the same order as the shapes
        private static List<string> ReadRecordCodes(ZipArchiveEntry entry)
        {
            using var content = new MemoryStream();
            using (var stream = entry.Open()) stream.CopyTo(content);
            var table = content.ToArray().AsSpan();

            var count = BinaryPrimitives.ReadInt32LittleEndian(table[4..]);
            var headerLength = BinaryPrimitives.ReadInt16LittleEndian(table[8..]);
            var recordLength = BinaryPrimitives.ReadInt16LittleEndian(table[10..]);

            // Records start with a deletion flag; field descriptors are 32 bytes each
            var offset = 1;
            for (var field = 32; table[field] != 0x0D; field += 32)
            {
                int length = table[field + 16];
                if (Encoding.ASCII.GetString(table.Slice(field, 11)).TrimEnd('\0') == "AAC")
                {
                    var codes = new List<string>(count);
                    for (var i = 0; i < count; i++)
                    {
                        codes.Add(Encoding.ASCII.GetString(table.Slice(headerLength + i * recordLength + offset, length)).Trim());
                    }
                    return codes;
                }
                offset += length;
            }
            throw new InvalidDataException("The boundary table has no AAC column.");
        }

        // Reads a shapefile polygon record: type, bounds, part and point counts, part offsets, then x/y points
        private static List<(double Latitude, double Longitude)[]> ReadRings(ReadOnlySpan<byte> content)
        {
            var rings = new List<(double, double)[]>();
            if (BinaryPrimitives.ReadInt32LittleEndian(content) == 0) return rings;

            var partCount = BinaryPrimitives.ReadInt32LittleEndian(content[36..]);
            var pointCount = BinaryPrimitives.ReadInt32LittleEndian(content[40..]);
            var points = 44 + partCount * 4;
            for (var part = 0; part < partCount; part++)
            {
                var start = BinaryPrimitives.ReadInt32LittleEndian(content[(44 + part * 4)..]);
                var end = part + 1 < partCount
                    ? BinaryPrimitives.ReadInt32LittleEndian(content[(48 + part * 4)..])
                    : pointCount;

                var ring = new (double, double)[end - start];
                for (var i = 0; i < ring.Length; i++)
                {
                    var point = content[(points + (start + i) * 16)..];
                    ring[i] = (BinaryPrimitives.ReadDoubleLittleEndian(point[8..]), BinaryPrimitives.ReadDoubleLittleEndian(point));
                }
                rings.Add(ring);
            }
            return rings;
        }
    }
}
