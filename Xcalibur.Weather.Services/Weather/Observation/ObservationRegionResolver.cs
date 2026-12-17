using Xcalibur.Weather.Models.Implementation.Geocoding;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Determines which regional observation service to use based on coordinates
/// </summary>
public static class ObservationRegionResolver
{
    /// <summary>
    /// Determines the weather region for the given location.
    /// The country (when known) is authoritative; coordinates are only used when it is missing
    /// or unrecognized-but-empty.
    /// </summary>
    /// <param name="location">The full address location</param>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <returns>Weather region</returns>
    public static WeatherRegion DetermineRegion(AddressLocationModel? location, double latitude, double longitude)
    {
        var country = location?.Country?.Trim();
        if (string.IsNullOrEmpty(country)) return DetermineRegion(latitude, longitude);

        return country.ToUpperInvariant() switch
        {
            "US" or "USA" or "UNITED STATES" or "UNITED STATES OF AMERICA" or "PR" or "PUERTO RICO" or "GU" or "GUAM"
                or "VI" or "US VIRGIN ISLANDS" or "MP" or "NORTHERN MARIANA ISLANDS" => WeatherRegion.UnitedStates,
            "CA" or "CAN" or "CANADA" => WeatherRegion.Canada,
            "GB" or "UK" or "GBR" or "UNITED KINGDOM" or "GREAT BRITAIN" => WeatherRegion.UnitedKingdom,
            "DE" or "DEU" or "GERMANY" or "DEUTSCHLAND" => WeatherRegion.Germany,
            "FR" or "FRA" or "FRANCE" => WeatherRegion.France,
            "JP" or "JPN" or "JAPAN" or "\u65E5\u672C" => WeatherRegion.Japan,
            "AU" or "AUS" or "AUSTRALIA" => WeatherRegion.Australia,
            _ => WeatherRegion.GlobalFallback
        };
    }
    /// <summary>
    /// Determines the weather region for the given coordinates
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <returns>Weather region</returns>
    private static WeatherRegion DetermineRegion(double latitude, double longitude)
    {
        // United States (including Alaska, Hawaii, Puerto Rico, US territories)
        if (IsUnitedStates(latitude, longitude))
            return WeatherRegion.UnitedStates;

        // Canada
        if (IsCanada(latitude, longitude))
            return WeatherRegion.Canada;

        // United Kingdom
        if (IsUnitedKingdom(latitude, longitude))
            return WeatherRegion.UnitedKingdom;

        // Germany
        if (IsGermany(latitude, longitude))
            return WeatherRegion.Germany;

        // France
        if (IsFrance(latitude, longitude))
            return WeatherRegion.France;

        // Japan
        if (IsJapan(latitude, longitude))
            return WeatherRegion.Japan;

        // Australia
        if (IsAustralia(latitude, longitude))
            return WeatherRegion.Australia;

        // Default to global fallback (METAR)
        return WeatherRegion.GlobalFallback;
    }

    /// <summary>
    /// Simplified United States boundary including Alaska, Hawaii, Puerto Rico, and US territories
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if [is United States] [the specified lat]; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsUnitedStates(double lat, double lon) =>
        lat switch
        {
            // Continental US
            >= 24.5 and <= 49.5 when lon is >= -125.0 and <= -66.0 => true,
            // Alaska
            >= 51.0 and <= 72.0 when lon is >= -180.0 and <= -130.0 => true,
            // Hawaii
            >= 18.0 and <= 23.0 when lon is >= -161.0 and <= -154.0 => true,
            // Puerto Rico and US Virgin Islands
            >= 17.5 and <= 19.0 when lon is >= -68.0 and <= -64.5 => true,
            // Guam and Northern Mariana Islands
            >= 13.0 and <= 21.0 when lon is >= 144.0 and <= 146.0 => true,
            _ => false
        };

    /// <summary>
    /// Simplified Canadian boundary
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if the specified lat is Canada; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsCanada(double lat, double lon) =>
        lat is >= 41.5 and <= 84.0 && lon is >= -141.0 and <= -52.0;

    /// <summary>
    /// UK including Northern Ireland
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if [is United Kingdom] [the specified lat]; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsUnitedKingdom(double lat, double lon) => 
        lat is >= 49.5 and <= 61.0 && lon is >= -8.5 and <= 2.0;

    /// <summary>
    /// Germany boundary
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if the specified lat is Germany; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsGermany(double lat, double lon) =>
        lat is >= 47.0 and <= 55.5 && lon is >= 5.5 and <= 15.5;

    /// <summary>
    /// Simplified France boundary
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if the specified lat is France; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsFrance(double lat, double lon) =>
        lat is >= 41.0 and <= 51.5 && lon is >= -5.5 and <= 10.0;

    /// <summary>
    /// Japan including main islands and Okinawa
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if the specified lat is Japan; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsJapan(double lat, double lon) =>
        lat is >= 24.0 and <= 46.0 && lon is >= 122.0 and <= 146.0;

    /// <summary>
    /// Simplified Australian boundary
    /// </summary>
    /// <param name="lat">The lat.</param>
    /// <param name="lon">The lon.</param>
    /// <returns>
    ///   <c>true</c> if the specified lat is Australia; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsAustralia(double lat, double lon) =>
        lat is >= -44.0 and <= -10.0 && lon is >= 112.0 and <= 154.0;
}
