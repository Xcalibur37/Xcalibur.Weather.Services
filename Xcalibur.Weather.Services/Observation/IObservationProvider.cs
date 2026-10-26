using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// A source of weather observations for a coordinate (regional or global).
/// </summary>
public interface IObservationProvider
{
    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// </summary>
    /// <param name="latitude">The latitude.</param>
    /// <param name="longitude">The longitude.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The observation or <c>null</c> if none is available.</returns>
    Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default);
}
