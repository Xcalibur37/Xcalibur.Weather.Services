using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Shared rules for deciding whether an observation is good enough to present as current conditions.
/// </summary>
internal static class ObservationQuality
{
    /// <summary>
    /// Maximum age of an observation to be considered current.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    /// <summary>
    /// Maximum distance (km) between the requested point and the station.
    /// </summary>
    public const double MaxStationDistanceKm = 100;

    /// <summary>
    /// Determines whether the observation is recent, complete (has a temperature) and from a nearby station.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <param name="now">The current time.</param>
    /// <returns><c>true</c> if acceptable; otherwise, <c>false</c>.</returns>
    public static bool IsAcceptable(WeatherObservation? observation, DateTimeOffset now) =>
        observation is { TemperatureCelsius: not null, Timestamp: { } ts } &&
        now - ts <= MaxAge &&
        (observation.DistanceKm is null || observation.DistanceKm <= MaxStationDistanceKm);
}
