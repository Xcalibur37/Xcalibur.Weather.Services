namespace Xcalibur.Weather.Services.Weather.Observation;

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

    private const double HalfCircleDegrees = 180.0;
    private const double HaversineHalvingDivisor = 2.0;
    private const double HaversineAngularDistanceMultiplier = 2.0;

    private const double MetersPerKilometer = 1000.0;
    private const double MillimetersPerMeter = 1000.0;
    private const double KilometersPerHourPerMeterPerSecond = 3.6;
    private const double KilometersPerHourPerKnot = 1.852;
    private const double PascalsPerHectopascal = 100.0;
    private const double HectopascalsPerInchOfMercury = 33.8639;
    private const double KelvinCelsiusOffset = 273.15;

    // August-Roche-Magnus approximation coefficients
    private const double MagnusCoefficientA = 17.625;
    private const double MagnusCoefficientB = 243.04;

    private const double MinimumPercentage = 0.0;
    private const double MaximumPercentage = 100.0;
    private const double MinimumRelativeHumidityForDewPoint = 0.01;

    #region Distance and Coordinate Calculations

    /// <summary>
    /// Calculates the great-circle distance between two points on Earth using the Haversine formula.
    /// </summary>
    /// <param name="firstLatitude">Latitude of first point in decimal degrees.</param>
    /// <param name="firstLongitude">Longitude of first point in decimal degrees.</param>
    /// <param name="secondLatitude">Latitude of second point in decimal degrees.</param>
    /// <param name="secondLongitude">Longitude of second point in decimal degrees.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double CalculateDistanceInKm(
        double firstLatitude, double firstLongitude, double secondLatitude, double secondLongitude)
    {
        // Convert degrees to radians
        var latitudeDifferenceRadians = DegreesToRadians(secondLatitude - firstLatitude);
        var longitudeDifferenceRadians = DegreesToRadians(secondLongitude - firstLongitude);

        // Haversine formula
        var halfLatitudeSine = Math.Sin(latitudeDifferenceRadians / HaversineHalvingDivisor);
        var halfLongitudeSine = Math.Sin(longitudeDifferenceRadians / HaversineHalvingDivisor);
        var haversineValue = halfLatitudeSine * halfLatitudeSine +
                             Math.Cos(DegreesToRadians(firstLatitude)) * Math.Cos(DegreesToRadians(secondLatitude)) *
                             halfLongitudeSine * halfLongitudeSine;

        // Calculate the great-circle distance
        var angularDistanceRadians = HaversineAngularDistanceMultiplier *
                                     Math.Atan2(Math.Sqrt(haversineValue), Math.Sqrt(1 - haversineValue));

        // Distance in kilometers
        return EarthRadiusKm * angularDistanceRadians;
    }

    /// <summary>
    /// Converts degrees to radians.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    public static double DegreesToRadians(double degrees) => degrees * Math.PI / HalfCircleDegrees;

    /// <summary>
    /// Converts radians to degrees.
    /// </summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The angle in degrees.</returns>
    public static double RadiansToDegrees(double radians) => radians * HalfCircleDegrees / Math.PI;

    /// <summary>
    /// Calculates a bounding box that contains a circle of the given radius around a point.
    /// The longitude span widens with latitude so the box covers the same distance east-west.
    /// </summary>
    /// <param name="latitude">The centre latitude in decimal degrees.</param>
    /// <param name="longitude">The centre longitude in decimal degrees.</param>
    /// <param name="radiusKm">The radius in kilometers.</param>
    /// <returns>The bounding box, clamped to valid coordinate ranges.</returns>
    public static (double MinLatitude, double MinLongitude, double MaxLatitude, double MaxLongitude) GetBoundingBox(
        double latitude, double longitude, double radiusKm)
    {
        var latitudeDelta = RadiansToDegrees(radiusKm / EarthRadiusKm);

        // Avoid dividing by ~0 near the poles
        var cosLatitude = Math.Max(Math.Cos(DegreesToRadians(latitude)), 0.01);
        var longitudeDelta = Math.Min(latitudeDelta / cosLatitude, HalfCircleDegrees);

        return (Math.Max(latitude - latitudeDelta, -90), Math.Max(longitude - longitudeDelta, -HalfCircleDegrees),
            Math.Min(latitude + latitudeDelta, 90), Math.Min(longitude + longitudeDelta, HalfCircleDegrees));
    }

    /// <summary>
    /// Finds the nearest item from a collection based on coordinates.
    /// </summary>
    /// <typeparam name="T">Type of items in the collection.</typeparam>
    /// <param name="items">Collection of items.</param>
    /// <param name="targetLatitude">Target latitude.</param>
    /// <param name="targetLongitude">Target longitude.</param>
    /// <param name="latitudeSelector">Function to extract latitude from item.</param>
    /// <param name="longitudeSelector">Function to extract longitude from item.</param>
    /// <returns>Tuple of (nearest item, distance in km) or null if collection is empty.</returns>
    public static (T Item, double Distance)? FindNearest<T>(
        IEnumerable<T> items, double targetLatitude, double targetLongitude,
        Func<T, double?> latitudeSelector, Func<T, double?> longitudeSelector)
    {
        T? nearestItem = default;
        var minimumDistance = double.MaxValue;
        var hasNearestItem = false;

        // Iterate through each item to find the nearest one
        foreach (var candidateItem in items)
        {
            // Extract latitude and longitude using the provided selectors
            var candidateLatitude = latitudeSelector(candidateItem);
            var candidateLongitude = longitudeSelector(candidateItem);

            // Skip items with null coordinates
            if (!candidateLatitude.HasValue || !candidateLongitude.HasValue) continue;

            // Calculate the distance from the target coordinates
            var distance = CalculateDistanceInKm(
                targetLatitude, targetLongitude, candidateLatitude.Value, candidateLongitude.Value);

            // Update nearest item if this one is closer
            if (!(distance < minimumDistance)) continue;

            // Update the nearest item and minimum distance
            minimumDistance = distance;
            nearestItem = candidateItem;
            hasNearestItem = true;
        }

        return hasNearestItem ? (nearestItem!, minimumDistance) : null;
    }

    #endregion

    #region Unit Conversions - Distance

    /// <summary>
    /// Converts meters to kilometers.
    /// </summary>
    /// <param name="meters">Distance in meters.</param>
    /// <returns>Distance in kilometers.</returns>
    public static double MetersToKilometers(double meters) => meters / MetersPerKilometer;

    /// <summary>
    /// Converts meters to millimeters.
    /// </summary>
    /// <param name="meters">Length in meters.</param>
    /// <returns>Length in millimeters.</returns>
    public static double MetersToMillimeters(double meters) => meters * MillimetersPerMeter;

    #endregion

    #region Unit Conversions - Speed

    /// <summary>
    /// Converts meters per second to kilometers per hour.
    /// </summary>
    /// <param name="metersPerSecond">Speed in meters per second.</param>
    /// <returns>Speed in kilometers per hour.</returns>
    public static double MpsToKmh(double metersPerSecond) => metersPerSecond * KilometersPerHourPerMeterPerSecond;

    /// <summary>
    /// Converts knots to kilometers per hour (km/h).
    /// </summary>
    /// <param name="knots">Speed in knots.</param>
    /// <returns>Speed in km/h, or null if input is null.</returns>
    public static double? KnotsToKmh(double? knots) => knots * KilometersPerHourPerKnot;

    #endregion

    #region Unit Conversions - Pressure

    /// <summary>
    /// Converts Pascal to hectopascal (hPa).
    /// </summary>
    /// <param name="pascal">Pressure in Pascal.</param>
    /// <returns>Pressure in hectopascal.</returns>
    public static double PascalToHectopascal(double pascal) => pascal / PascalsPerHectopascal;

    /// <summary>
    /// Converts inches of mercury (inHg) to hectopascals (hPa).
    /// </summary>
    /// <param name="inchesOfMercury">Pressure in inches of mercury.</param>
    /// <returns>Pressure in hPa, or null if input is null.</returns>
    public static double? InHgToHpa(double? inchesOfMercury) => inchesOfMercury * HectopascalsPerInchOfMercury;

    #endregion

    #region Unit Conversions - Temperature

    /// <summary>
    /// Converts Kelvin to Celsius.
    /// </summary>
    /// <param name="kelvin">Temperature in Kelvin.</param>
    /// <returns>Temperature in Celsius.</returns>
    public static double KelvinToCelsius(double kelvin) => kelvin - KelvinCelsiusOffset;

    /// <summary>
    /// Converts Celsius to Kelvin.
    /// </summary>
    /// <param name="celsius">Temperature in Celsius.</param>
    /// <returns>Temperature in Kelvin.</returns>
    public static double CelsiusToKelvin(double celsius) => celsius + KelvinCelsiusOffset;

    #endregion

    #region Meteorological Calculations

    /// <summary>
    /// Calculates the relative humidity from temperature and dew point.
    /// </summary>
    /// <param name="temperatureCelsius">The temperature in Celsius.</param>
    /// <param name="dewPointCelsius">The dew point in Celsius.</param>
    /// <returns>The relative humidity as a percentage (0-100).</returns>
    public static double CalculateRelativeHumidity(double temperatureCelsius, double dewPointCelsius)
    {
        // Calculate the relative humidity using the formula
        var humidityExponent = ((MagnusCoefficientA * dewPointCelsius) / (MagnusCoefficientB + dewPointCelsius)) -
                               ((MagnusCoefficientA * temperatureCelsius) / (MagnusCoefficientB + temperatureCelsius));
        var relativeHumidity = MaximumPercentage * Math.Exp(humidityExponent);

        // Clamp the result to the range [0, 100]
        return Math.Max(MinimumPercentage, Math.Min(MaximumPercentage, relativeHumidity));
    }

    /// <summary>
    /// Calculates the dew point temperature from temperature and relative humidity.
    /// Uses the August-Roche-Magnus approximation (inverse of CalculateRelativeHumidity).
    /// </summary>
    /// <param name="temperatureCelsius">The air temperature in Celsius.</param>
    /// <param name="relativeHumidity">The relative humidity as a percentage (0-100).</param>
    /// <returns>The dew point temperature in Celsius.</returns>
    public static double CalculateDewPoint(double temperatureCelsius, double relativeHumidity)
    {
        var boundedRelativeHumidity = Math.Max(
            MinimumRelativeHumidityForDewPoint, Math.Min(MaximumPercentage, relativeHumidity));
        var humidityExponent = Math.Log(boundedRelativeHumidity / MaximumPercentage) +
                               (MagnusCoefficientA * temperatureCelsius) / (MagnusCoefficientB + temperatureCelsius);
        return (MagnusCoefficientB * humidityExponent) / (MagnusCoefficientA - humidityExponent);
    }

    #endregion
}
