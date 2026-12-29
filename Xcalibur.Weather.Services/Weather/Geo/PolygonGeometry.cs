namespace Xcalibur.Weather.Services.Weather.Geo
{
    /// <summary>
    /// Point-in-polygon tests on latitude/longitude rings.
    /// </summary>
    internal static class PolygonGeometry
    {
        private const double KilometersPerDegree = 111.32;

        /// <summary>
        /// Determines whether the point is inside the rings. The even-odd rule makes inner rings act as holes.
        /// </summary>
        /// <param name="rings">The rings.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns>True if the point is inside; otherwise, false.</returns>
        public static bool Contains(IEnumerable<(double Latitude, double Longitude)[]> rings, double latitude, double longitude)
        {
            var inside = false;
            foreach (var ring in rings)
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    var (lat, lon) = ring[i];
                    var (previousLat, previousLon) = ring[j];
                    if (lat > latitude != previousLat > latitude &&
                        longitude < (previousLon - lon) * (latitude - lat) / (previousLat - lat) + lon)
                    {
                        inside = !inside;
                    }
                }
            }
            return inside;
        }

        /// <summary>
        /// Gets the approximate distance from the point to the nearest ring edge.
        /// </summary>
        /// <param name="rings">The rings.</param>
        /// <param name="latitude">The latitude.</param>
        /// <param name="longitude">The longitude.</param>
        /// <returns>The distance in kilometers.</returns>
        public static double DistanceToEdgeKm(IEnumerable<(double Latitude, double Longitude)[]> rings, double latitude, double longitude)
        {
            var longitudeScale = Math.Cos(latitude * Math.PI / 180);
            var nearest = double.MaxValue;
            foreach (var ring in rings)
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    // Work in a flat plane centered on the point
                    var x = (ring[i].Longitude - longitude) * longitudeScale;
                    var y = ring[i].Latitude - latitude;
                    var dx = (ring[j].Longitude - longitude) * longitudeScale - x;
                    var dy = ring[j].Latitude - latitude - y;
                    var length = dx * dx + dy * dy;
                    var t = length > 0 ? Math.Clamp(-(x * dx + y * dy) / length, 0, 1) : 0;
                    nearest = Math.Min(nearest, Math.Sqrt(Math.Pow(x + t * dx, 2) + Math.Pow(y + t * dy, 2)));
                }
            }
            return nearest * KilometersPerDegree;
        }
    }
}
