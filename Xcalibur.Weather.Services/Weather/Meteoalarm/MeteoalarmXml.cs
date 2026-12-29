using System.Xml.Linq;
using Xcalibur.Weather.Models.Services.WeatherAlert.Meteoalarm;

namespace Xcalibur.Weather.Services.Weather.Meteoalarm
{
    /// <summary>
    /// Reads the Meteoalarm Atom feed and its CAP documents into the same models as the JSON feed.
    /// </summary>
    internal static class MeteoalarmXml
    {
        private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
        private static readonly XNamespace Cap = "urn:oasis:names:tc:emergency:cap:1.2";

        /// <summary>
        /// Reads the current warnings from an Atom feed, one per warning and area.
        /// </summary>
        /// <param name="feed">The feed.</param>
        /// <returns>The warnings, each with the link to its CAP document if there is one.</returns>
        public static List<(MeteoalarmAlertResponse Warning, string? CapUrl)> ParseFeed(XDocument feed) =>
            (feed.Root?.Elements(Atom + "entry") ?? [])
            .Where(e => IsCurrent((string?)e.Element(Cap + "status"), (string?)e.Element(Cap + "message_type")))
            // The feed repeats an entry for each geometry type of an area
            .DistinctBy(e => ((string?)e.Element(Cap + "identifier"), (string?)e.Element(Cap + "areaDesc")))
            .Select(ParseEntry)
            .ToList();

        /// <summary>
        /// Reads the info blocks (one per language) of a CAP document.
        /// </summary>
        /// <param name="document">The CAP document.</param>
        /// <returns>The info blocks, without areas.</returns>
        public static List<MeteoalarmCapInfoResponse> ParseCap(XDocument document) =>
            (document.Root?.Elements(Cap + "info") ?? [])
            .Select(info => new MeteoalarmCapInfoResponse
            {
                Language = (string?)info.Element(Cap + "language"),
                Category = info.Elements(Cap + "category").Select(c => c.Value).ToList(),
                Event = (string?)info.Element(Cap + "event"),
                Urgency = (string?)info.Element(Cap + "urgency"),
                Severity = (string?)info.Element(Cap + "severity"),
                Certainty = (string?)info.Element(Cap + "certainty"),
                Effective = (string?)info.Element(Cap + "effective"),
                Onset = (string?)info.Element(Cap + "onset"),
                Expires = (string?)info.Element(Cap + "expires"),
                SenderName = (string?)info.Element(Cap + "senderName"),
                Headline = (string?)info.Element(Cap + "headline"),
                Description = (string?)info.Element(Cap + "description"),
                Instruction = (string?)info.Element(Cap + "instruction"),
                Parameter = info.Elements(Cap + "parameter")
                    .Select(p => new MeteoalarmCapParameterResponse
                    {
                        ValueName = (string?)p.Element(Cap + "valueName"),
                        Value = (string?)p.Element(Cap + "value")
                    })
                    .ToList()
            })
            .ToList();

        private static bool IsCurrent(string? status, string? messageType) =>
            status is null or "Actual" && messageType != "Cancel";

        private static (MeteoalarmAlertResponse Warning, string? CapUrl) ParseEntry(XElement entry)
        {
            var warning = new MeteoalarmAlertResponse
            {
                Alert = new MeteoalarmCapAlertResponse
                {
                    Identifier = (string?)entry.Element(Cap + "identifier"),
                    Info =
                    [
                        new MeteoalarmCapInfoResponse
                        {
                            Language = "en-GB",
                            Category = ["Met"],
                            Event = (string?)entry.Element(Cap + "event"),
                            Urgency = (string?)entry.Element(Cap + "urgency"),
                            Severity = (string?)entry.Element(Cap + "severity"),
                            Certainty = (string?)entry.Element(Cap + "certainty"),
                            Effective = (string?)entry.Element(Cap + "sent"),
                            Onset = (string?)entry.Element(Cap + "onset"),
                            Expires = (string?)entry.Element(Cap + "expires"),
                            Headline = (string?)entry.Element(Atom + "title"),
                            Area = [new MeteoalarmCapAreaResponse { AreaDesc = (string?)entry.Element(Cap + "areaDesc") }]
                        }
                    ]
                }
            };

            var capUrl = entry.Elements(Atom + "link")
                .FirstOrDefault(l => (string?)l.Attribute("type") == "application/cap+xml")?
                .Attribute("href")?.Value;
            return (warning, capUrl);
        }
    }
}
