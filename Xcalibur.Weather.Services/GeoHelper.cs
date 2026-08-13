namespace Xcalibur.Weather.Services;

/// <summary>
/// Geographic and meteorological calculation utilities.
/// Provides distance calculations, coordinate conversions, and unit conversions
/// used across observation and radar services.
/// </summary>
public static class GeoHelper
{
    /// <summary>
    /// Earth's radius in kilometers (mean radius)
    /// </summary>
    private const double EarthRadiusKm = 6371.0;

    #region Distance and Coordinate Calculations

    /// <summary>
    /// Calculates the great-circle distance between two points on Earth using the Haversine formula.
    /// </summary>
    /// <param name="lat1">Latitude of first point in decimal degrees.</param>
    /// <param name="lon1">Longitude of first point in decimal degrees.</param>
    /// <param name="lat2">Latitude of second point in decimal degrees.</param>
    /// <param name="lon2">Longitude of second point in decimal degrees.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double CalculateDistanceInKm(double lat1, double lon1, double lat2, double lon2)
    {
        // Convert degrees to radians
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLon = DegreesToRadians(lon2 - lon1);

        // Haversine formula
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        // Calculate the great-circle distance
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

        // Distance in kilometers
        return EarthRadiusKm * c;
    }

    /// <summary>
    /// Converts degrees to radians.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    public static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>
    /// Converts radians to degrees.
    /// </summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The angle in degrees.</returns>
    public static double RadiansToDegrees(double radians) => radians * 180.0 / Math.PI;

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
        IEnumerable<T> items, double targetLat, double targetLon, Func<T, double?> latSelector, Func<T, double?> lonSelector)
    {
        T? nearest = default;
        var minDistance = double.MaxValue;
        var found = false;

        // Iterate through each item to find the nearest one
        foreach (var item in items)
        {
            // Extract latitude and longitude using the provided selectors
            var lat = latSelector(item);
            var lon = lonSelector(item);

            // Skip items with null coordinates
            if (!lat.HasValue || !lon.HasValue) continue;

            // Calculate the distance from the target coordinates
            var distance = CalculateDistanceInKm(targetLat, targetLon, lat.Value, lon.Value);

            // Update nearest item if this one is closer
            if (!(distance < minDistance)) continue;

            // Update the nearest item and minimum distance
            minDistance = distance;
            nearest = item;
            found = true;
        }

        return found ? (nearest!, minDistance) : null;
    }

    #endregion

    #region Unit Conversions - Distance

    /// <summary>
    /// Converts meters to kilometers.
    /// </summary>
    /// <param name="meters">Distance in meters.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double MetersToKilometers(double meters) => meters / 1000.0;

    /// <summary>
    /// Converts meters to millimeters.
    /// </summary>
    /// <param name="meters">Length in meters.</param>
    /// <returns>Length in millimeters.</returns>
    public static double MetersToMillimeters(double meters) => meters * 1000.0;

    #endregion

    #region Unit Conversions - Speed

    /// <summary>
    /// Converts meters per second to kilometers per hour.
    /// </summary>
    /// <param name="metersPerSecond">Speed in meters per second.</param>
    /// <returns>Speed in kilometers per hour.</returns>
    public static double MpsToKmh(double metersPerSecond) => metersPerSecond * 3.6;

    /// <summary>
    /// Converts knots to kilometers per hour (km/h).
    /// </summary>
    /// <param name="knots">Speed in knots.</param>
    /// <returns>Speed in km/h, or null if input is null.</returns>
    public static double? KnotsToKmh(double? knots)
    {
        if (!knots.HasValue) return null;
        return knots.Value * 1.852;
    }

    #endregion

    #region Unit Conversions - Pressure

    /// <summary>
    /// Converts Pascal to hectopascal (hPa).
    /// </summary>
    /// <param name="pascal">Pressure in Pascal.</param>
    /// <returns>Pressure in hectopascal.</returns>
    public static double PascalToHectopascal(double pascal) => pascal / 100.0;

    /// <summary>
    /// Converts inches of mercury (inHg) to hectopascals (hPa).
    /// </summary>
    /// <param name="inHg">Pressure in inches of mercury.</param>
    /// <returns>Pressure in hPa, or null if input is null.</returns>
    public static double? InHgToHpa(double? inHg)
    {
        if (!inHg.HasValue) return null;
        return inHg.Value * 33.8639;
    }

    #endregion

    #region Unit Conversions - Temperature

    /// <summary>
    /// Converts Kelvin to Celsius.
    /// </summary>
    /// <param name="kelvin">Temperature in Kelvin.</param>
    /// <returns>Temperature in Celsius.</returns>
    public static double KelvinToCelsius(double kelvin) => kelvin - 273.15;

    /// <summary>
    /// Converts Celsius to Kelvin.
    /// </summary>
    /// <param name="celsius">Temperature in Celsius.</param>
    /// <returns>Temperature in Kelvin.</returns>
    public static double CelsiusToKelvin(double celsius) => celsius + 273.15;

    #endregion

    #region Meteorological Calculations

    /// <summary>
    /// Calculates the relative humidity from temperature and dew point.
    /// </summary>
    /// <param name="tempC">The temperature in Celsius.</param>
    /// <param name="dewpC">The dew point in Celsius.</param>
    /// <returns>The relative humidity as a percentage (0-100).</returns>
    public static double CalculateRelativeHumidity(double tempC, double dewpC)
    {
        // August-Roche-Magnus approximation
        const double a = 17.625;
        const double b = 243.04;

        // Calculate the relative humidity using the formula
        var alpha = ((a * dewpC) / (b + dewpC)) - ((a * tempC) / (b + tempC));
        var rh = 100.0 * Math.Exp(alpha);

        // Clamp the result to the range [0, 100]
        return Math.Max(0, Math.Min(100, rh));
    }

    /// <summary>
    /// Calculates the dew point temperature from temperature and relative humidity.
    /// Uses the August-Roche-Magnus approximation (inverse of CalculateRelativeHumidity).
    /// </summary>
    /// <param name="tempC">The air temperature in Celsius.</param>
    /// <param name="relativeHumidity">The relative humidity as a percentage (0-100).</param>
    /// <returns>The dew point temperature in Celsius.</returns>
    public static double CalculateDewPoint(double tempC, double relativeHumidity)
    {
        const double a = 17.625;
        const double b = 243.04;

        var rh = Math.Max(0.01, Math.Min(100.0, relativeHumidity));
        var alpha = Math.Log(rh / 100.0) + (a * tempC) / (b + tempC);
        return (b * alpha) / (a - alpha);
    }

    #endregion
}
