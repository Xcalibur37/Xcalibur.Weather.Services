using System.Globalization;
using System.Xml.Linq;
using Xcalibur.Weather.Models.Services.WeatherAlert.Bom;

namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Parses BOM warnings published in the Common Alerting Protocol (CAP 1.2) format.
    /// </summary>
    internal static class BomCapParser
    {
        private static readonly XNamespace Cap = "urn:oasis:names:tc:emergency:cap:1.2";

        /// <summary>
        /// Parses the current warnings from a CAP document; cancelled, expired, and all-clear entries are skipped.
        /// </summary>
        /// <param name="content">The CAP document.</param>
        /// <param name="productId">The BOM product identifier.</param>
        /// <param name="stateCode">The state the product belongs to.</param>
        /// <param name="token">The token.</param>
        /// <returns>The warnings.</returns>
        public static async Task<List<BomWarningResponse>> ParseAsync(
            Stream content, string productId, string stateCode, CancellationToken token)
        {
            var document = await XDocument.LoadAsync(content, LoadOptions.None, token);
            var alert = document.Root;
            if (alert is null || Value(alert, "status") != "Actual" || Value(alert, "msgType") == "Cancel") return [];

            var identifier = Value(alert, "identifier") ?? productId;
            var warnings = new List<BomWarningResponse>();

            foreach (var (info, index) in alert.Elements(Cap + "info").Select((info, index) => (info, index)))
            {
                var expires = Value(info, "expires");
                if (Value(info, "responseType") == "AllClear" || IsPast(expires)) continue;

                var headline = Value(info, "headline");
                warnings.Add(new BomWarningResponse
                {
                    Id = $"{identifier}-{index}",
                    ProductId = productId,
                    Type = GetWarningName(headline) ?? Value(info, "event"),
                    Category = Value(info, "category"),
                    Phase = Value(alert, "msgType"),
                    Title = headline,
                    ShortTitle = Value(info, "event"),
                    IssueTime = Value(alert, "sent"),
                    ExpiryTime = expires,
                    State = stateCode,
                    WarningLevel = Value(info, "severity"),
                    Areas = info.Elements(Cap + "area")
                        .Select(area => Value(area, "areaDesc"))
                        .OfType<string>()
                        .ToList(),
                    AreaCodes = info.Elements(Cap + "area").Elements(Cap + "geocode")
                        .Where(geocode => Value(geocode, "valueName") == "AMOC-AreaCode")
                        .Select(geocode => Value(geocode, "value"))
                        .OfType<string>()
                        .ToList(),
                    Description = TrimLines(Value(info, "description")),
                    Instruction = TrimLines(Value(info, "instruction")),
                    Url = Value(info, "web")
                });
            }
            return warnings;
        }

        private static string? Value(XElement parent, string name)
        {
            var value = parent.Element(Cap + name)?.Value.Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private static bool IsPast(string? timestamp) =>
            DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) &&
            time < DateTimeOffset.UtcNow;

        // The CAP event is generic (e.g., "Weather"); headlines read "<warning name> for <area>"
        private static string? GetWarningName(string? headline)
        {
            var end = headline?.IndexOf(" for ", StringComparison.OrdinalIgnoreCase) ?? -1;
            return end > 0 ? headline![..end] : null;
        }

        private static string? TrimLines(string? text) =>
            text is null ? null : string.Join('\n', text.Split('\n').Select(line => line.Trim()));
    }
}
