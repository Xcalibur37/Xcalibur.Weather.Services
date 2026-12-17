using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Shared rules for deciding whether an observation is good enough to present as current conditions.
/// </summary>
internal static class ObservationQuality
{
    /// <summary>
    /// Maximum age of an observation to be considered current.
    /// </summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    /// <summary>
    /// Maximum distance (km) between the requested point and the station.
    /// </summary>
    private const double MaxStationDistanceKm = 100;

    /// <summary>
    /// Determines whether the observation is recent, complete (has a temperature) and from a nearby station.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <param name="now">The current time.</param>
    /// <returns><c>true</c> if acceptable; otherwise, <c>false</c>.</returns>
    public static bool IsAcceptable(WeatherObservation? observation, DateTimeOffset now) =>
        observation is { TemperatureCelsius: not null } &&
        IsFresh(observation, now) &&
        observation.DistanceKm is null or <= MaxStationDistanceKm;

    /// <summary>
    /// Determines whether the observation has a timestamp no older than the maximum age.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <param name="now">The current time.</param>
    /// <returns><c>true</c> if recent; otherwise, <c>false</c>.</returns>
    public static bool IsFresh(WeatherObservation observation, DateTimeOffset now) =>
        observation.Timestamp is { } ts && now - ts <= MaxAge;

    /// <summary>
    /// Determines whether the candidate has a newer timestamp than the current observation.
    /// </summary>
    /// <param name="candidate">The candidate observation.</param>
    /// <param name="current">The current observation.</param>
    /// <returns><c>true</c> if the candidate is newer; otherwise, <c>false</c>.</returns>
    public static bool IsNewer(WeatherObservation candidate, WeatherObservation current) =>
        candidate.Timestamp is { } c && (current.Timestamp is not { } t || c > t);

    /// <summary>
    /// Chooses between a regional observation and a fallback observation. The fallback wins when the
    /// regional observation is missing, or when the fallback is acceptable or newer.
    /// </summary>
    /// <param name="regional">The regional observation.</param>
    /// <param name="fallback">The fallback observation.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The preferred observation.</returns>
    public static WeatherObservation? SelectPreferred(WeatherObservation? regional, WeatherObservation? fallback, DateTimeOffset now)
    {
        if (fallback == null) return regional;
        if (regional == null) return fallback;
        return IsAcceptable(fallback, now) || IsNewer(fallback, regional) ? fallback : regional;
    }
}
