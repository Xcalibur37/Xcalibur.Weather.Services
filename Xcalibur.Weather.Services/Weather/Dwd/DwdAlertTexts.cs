using System.IO.Compression;
using System.Xml.Linq;
using Xcalibur.Weather.Models.Services.WeatherAlert.Meteoalarm;
using Xcalibur.Weather.Services.Weather.Meteoalarm;

namespace Xcalibur.Weather.Services.Weather.Dwd
{
    /// <summary>
    /// Reads translated warning texts from DWD's zipped CAP documents, named "{identifier}.{language}.xml".
    /// </summary>
    internal static class DwdAlertTexts
    {
        /// <summary>
        /// Gets the part of a warning identifier that is the same in every language.
        /// </summary>
        /// <param name="identifier">The identifier, ending in a language code.</param>
        /// <returns>The identifier without its language code.</returns>
        public static string GetKey(string identifier)
        {
            var end = identifier.LastIndexOf('.');
            return end < 0 ? identifier : identifier[..end];
        }

        /// <summary>
        /// Reads the texts of the requested warnings.
        /// </summary>
        /// <param name="archive">The zip archive.</param>
        /// <param name="keys">The language-independent identifiers of the warnings.</param>
        /// <param name="token">The token.</param>
        /// <returns>The texts found, by identifier key.</returns>
        public static async Task<Dictionary<string, MeteoalarmCapInfoResponse>> ReadAsync(
            Stream archive, IReadOnlySet<string> keys, CancellationToken token)
        {
            var texts = new Dictionary<string, MeteoalarmCapInfoResponse>();
            using var zip = new ZipArchive(archive, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                var key = GetKey(Path.GetFileNameWithoutExtension(entry.Name));
                if (!keys.Contains(key)) continue;

                await using var stream = entry.Open();
                var info = MeteoalarmXml.ParseCap(await XDocument.LoadAsync(stream, LoadOptions.None, token));
                if (info.Count > 0) texts[key] = info[0];
            }
            return texts;
        }
    }
}
