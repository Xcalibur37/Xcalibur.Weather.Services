using System.Text.Json.Serialization;

namespace Xcalibur.Weather.Services.Weather.Dwd
{
    /// <summary>
    /// GeoJSON response of the DWD warnings layer.
    /// </summary>
    internal sealed class DwdWfsResponse
    {
        /// <summary>
        /// Gets or sets the warnings in effect at the requested point.
        /// </summary>
        public List<DwdWfsFeature>? Features { get; set; }
    }

    /// <summary>
    /// A single warning feature.
    /// </summary>
    internal sealed class DwdWfsFeature
    {
        /// <summary>
        /// Gets or sets the warning properties.
        /// </summary>
        public DwdWfsProperties? Properties { get; set; }
    }

    /// <summary>
    /// Warning properties; DWD uses upper-case property names.
    /// </summary>
    internal sealed class DwdWfsProperties
    {
        /// <summary>Gets or sets the CAP identifier.</summary>
        public string? Identifier { get; set; }

        /// <summary>Gets or sets the area description.</summary>
        public string? AreaDesc { get; set; }

        /// <summary>Gets or sets the municipality name.</summary>
        public string? Name { get; set; }

        /// <summary>Gets or sets the warning cell identifier.</summary>
        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        public long? WarnCellId { get; set; }

        /// <summary>Gets or sets the event name.</summary>
        public string? Event { get; set; }

        /// <summary>Gets or sets the headline.</summary>
        public string? Headline { get; set; }

        /// <summary>Gets or sets the description.</summary>
        public string? Description { get; set; }

        /// <summary>Gets or sets the instruction.</summary>
        public string? Instruction { get; set; }

        /// <summary>Gets or sets the CAP severity.</summary>
        public string? Severity { get; set; }

        /// <summary>Gets or sets the CAP status.</summary>
        public string? Status { get; set; }

        /// <summary>Gets or sets the CAP message type.</summary>
        public string? MsgType { get; set; }

        /// <summary>Gets or sets the onset time.</summary>
        public DateTimeOffset? Onset { get; set; }

        /// <summary>Gets or sets the expiry time.</summary>
        public DateTimeOffset? Expires { get; set; }

        /// <summary>Gets or sets the time the warning was sent.</summary>
        public DateTimeOffset? Sent { get; set; }
    }
}
