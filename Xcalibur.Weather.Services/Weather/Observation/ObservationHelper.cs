namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Helper utilities for observation services. This class provides backward compatibility
/// by delegating to GeoHelper for all geographic and meteorological calculations.
/// </summary>
/// <remarks>
/// This class is maintained for backward compatibility. New code should use GeoHelper directly.
/// </remarks>
public static class ObservationHelper
{
    #region Distance and Coordinate Calculations

    /// <summary>
    /// Calculates the great-circle distance between two points on Earth using the Haversine formula.
    /// </summary>
    /// <param name="lat1">Latitude of first point in decimal degrees.</param>
    /// <param name="lon1">Longitude of first point in decimal degrees.</param>
    /// <param name="lat2">Latitude of second point in decimal degrees.</param>
    /// <param name="lon2">Longitude of second point in decimal degrees.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double CalculateDistance(double lat1, double lon1, double lat2, double lon2) =>
        GeoHelper.CalculateDistanceInKm(lat1, lon1, lat2, lon2);

    /// <summary>
    /// Converts degrees to radians.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    public static double DegreesToRadians(double degrees) => GeoHelper.DegreesToRadians(degrees);

    /// <summary>
    /// Converts radians to degrees.
    /// </summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The angle in degrees.</returns>
    public static double RadiansToDegrees(double radians) => GeoHelper.RadiansToDegrees(radians);

    /// <summary>
    /// Finds the nearest item from a collection based on coordinates.
    /// </summary>
    /// <typeparam name="T">Type of items in the collection.</typeparam>
    /// <param name="items">Collection of items.</param>
    /// <param name="targetLat">Target latitude.</param>
    /// <param name="targetLon">Target longitude.</param>
    /// <param name="latSelector">Function to extract latitude from item.</param>
    /// <param name="lonSelector">Function to extract longitude from item.</param>
    /// <returns>Tuple of (nearest item, distance in km) or null if collection is empty.</returns>
    public static (T Item, double Distance)? FindNearest<T>(
        IEnumerable<T> items, double targetLat, double targetLon, Func<T, double?> latSelector, Func<T, double?> lonSelector) =>
        GeoHelper.FindNearest(items, targetLat, targetLon, latSelector, lonSelector);

    #endregion

    #region Unit Conversions - Distance

    /// <summary>
    /// Converts meters to kilometers.
    /// </summary>
    /// <param name="meters">Distance in meters.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double MetersToKilometers(double meters) => GeoHelper.MetersToKilometers(meters);

    /// <summary>
    /// Converts meters to millimeters.
    /// </summary>
    /// <param name="meters">Length in meters.</param>
    /// <returns>Length in millimeters.</returns>
    public static double MetersToMillimeters(double meters) => GeoHelper.MetersToMillimeters(meters);

    #endregion

    #region Unit Conversions - Speed

    /// <summary>
    /// Converts meters per second to kilometers per hour.
    /// </summary>
    /// <param name="metersPerSecond">Speed in meters per second.</param>
    /// <returns>Speed in kilometers per hour.</returns>
    public static double MpsToKmh(double metersPerSecond) => GeoHelper.MpsToKmh(metersPerSecond);

    /// <summary>
    /// Converts knots to kilometers per hour (km/h).
    /// </summary>
    /// <param name="knots">The knots.</param>
    /// <returns></returns>
    public static double? KnotsToKmh(double? knots) => GeoHelper.KnotsToKmh(knots);

    #endregion

    #region Unit Conversions - Pressure

    /// <summary>
    /// Converts Pascal to hectopascal (hPa).
    /// </summary>
    /// <param name="pascal">Pressure in Pascal.</param>
    /// <returns>Pressure in hectopascal.</returns>
    public static double PascalToHectopascal(double pascal) => GeoHelper.PascalToHectopascal(pascal);

    /// <summary>
    /// Converts inches of mercury (inHg) to hectopascals (hPa).
    /// </summary>
    /// <param name="inHg">The in hg.</param>
    /// <returns></returns>
    public static double? InHgToHpa(double? inHg) => GeoHelper.InHgToHpa(inHg);

    #endregion

    #region Unit Conversions - Temperature

    /// <summary>
    /// Converts Kelvin to Celsius.
    /// </summary>
    /// <param name="kelvin">Temperature in Kelvin.</param>
    /// <returns>Temperature in Celsius.</returns>
    public static double KelvinToCelsius(double kelvin) => GeoHelper.KelvinToCelsius(kelvin);

    /// <summary>
    /// Converts Celsius to Kelvin.
    /// </summary>
    /// <param name="celsius">Temperature in Celsius.</param>
    /// <returns>Temperature in Kelvin.</returns>
    public static double CelsiusToKelvin(double celsius) => GeoHelper.CelsiusToKelvin(celsius);

    #endregion

    #region Cloud Cover

    /// <summary>
    /// Converts a cloud cover okta value (0-9) to a descriptive string.
    /// 0=clear, 1-2=few, 3-4=scattered, 5-7=broken, 8=overcast, 9=sky obscured.
    /// </summary>
    /// <param name="oktas">The oktas.</param>
    /// <returns>The descriptive string or <c>null</c> if the value is out of range.</returns>
    public static string? GetCloudCoverDescriptionFromOktas(int oktas) => oktas switch
    {
        0 => "Clear",
        1 or 2 => "Few",
        3 or 4 => "Scattered",
        5 or 6 or 7 => "Broken",
        8 => "Overcast",
        9 => "Sky Obscured",
        _ => null
    };

    /// <summary>
    /// Converts a cloud cover percentage (0-100) to a descriptive string using the okta scale.
    /// Only 0 % is clear and only 100 % is overcast, matching WMO okta coding.
    /// </summary>
    /// <param name="percent">The cloud cover percentage.</param>
    /// <returns>The descriptive string or <c>null</c> if the value is missing or out of range.</returns>
    public static string? GetCloudCoverDescriptionFromPercent(double? percent)
    {
        if (percent is not { } pct || pct < 0 || pct > 100) return null;

        var oktas = pct switch
        {
            0 => 0,
            100 => 8,
            _ => Math.Clamp((int)Math.Round(pct / 12.5, MidpointRounding.AwayFromZero), 1, 7)
        };

        return GetCloudCoverDescriptionFromOktas(oktas);
    }

    #endregion

    #region Meteorological Calculations

    /// <summary>
    /// Calculates the relative humidity.
    /// </summary>
    /// <param name="tempC">The temperature in Celsius.</param>
    /// <param name="dewpC">The dew point in Celsius.</param>
    /// <returns>The relative humidity as a percentage.</returns>
    public static double CalculateRelativeHumidity(double tempC, double dewpC) =>
        GeoHelper.CalculateRelativeHumidity(tempC, dewpC);

    /// <summary>
    /// Calculates the dew point temperature from temperature and relative humidity.
    /// </summary>
    /// <param name="tempC">The air temperature in Celsius.</param>
    /// <param name="relativeHumidity">The relative humidity as a percentage (0-100).</param>
    /// <returns>The dew point temperature in Celsius.</returns>
    public static double CalculateDewPoint(double tempC, double relativeHumidity) =>
        GeoHelper.CalculateDewPoint(tempC, relativeHumidity);

    #endregion
}
