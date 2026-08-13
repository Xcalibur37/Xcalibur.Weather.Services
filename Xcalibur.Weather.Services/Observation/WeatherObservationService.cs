using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Observation;

/// <summary>
/// Orchestrates weather observation retrieval by automatically selecting
/// the appropriate regional service based on coordinates
/// </summary>
public class WeatherObservationService
{
    private readonly ILogger _logger;
    private readonly NwsObservationService _nwsService;
    private readonly EcccObservationService _ecccService;
    private readonly MetOfficeObservationService _metOfficeService;
    private readonly DwdObservationService _dwdService;
    private readonly MeteoFranceObservationService _meteoFranceService;
    private readonly JmaObservationService _jmaService;
    private readonly BomObservationService _bomService;
    private readonly MetarObservationService _metarService;

    /// <summary>
    /// Initializes a new instance of the <see cref="WeatherObservationService"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="nwsService">The NWS service.</param>
    /// <param name="ecccService">The eccc service.</param>
    /// <param name="metOfficeService">The met office service.</param>
    /// <param name="dwdService">The DWD service.</param>
    /// <param name="meteoFranceService">The meteo france service.</param>
    /// <param name="jmaService">The jma service.</param>
    /// <param name="bomService">The bom service.</param>
    /// <param name="metarService">The metar service.</param>
    public WeatherObservationService(
        ILogger logger,
        NwsObservationService nwsService,
        EcccObservationService ecccService,
        MetOfficeObservationService metOfficeService,
        DwdObservationService dwdService,
        MeteoFranceObservationService meteoFranceService,
        JmaObservationService jmaService,
        BomObservationService bomService,
        MetarObservationService metarService) : base()
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _nwsService = nwsService ?? throw new ArgumentNullException(nameof(nwsService));
        _ecccService = ecccService ?? throw new ArgumentNullException(nameof(ecccService));
        _metOfficeService = metOfficeService ?? throw new ArgumentNullException(nameof(metOfficeService));
        _dwdService = dwdService ?? throw new ArgumentNullException(nameof(dwdService));
        _meteoFranceService = meteoFranceService ?? throw new ArgumentNullException(nameof(meteoFranceService));
        _jmaService = jmaService ?? throw new ArgumentNullException(nameof(jmaService));
        _bomService = bomService ?? throw new ArgumentNullException(nameof(bomService));
        _metarService = metarService ?? throw new ArgumentNullException(nameof(metarService));
    }

    /// <summary>
    /// Gets the nearest weather observation for the given coordinates.
    /// Automatically selects the appropriate regional service.
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Weather observation or null if not available</returns>
    public async Task<WeatherObservation?> GetObservationAsync(
        double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        var region = ObservationRegionResolver.DetermineRegion(latitude, longitude);
        _logger.LogInformation("Fetching observation for ({Lat}, {Lon}) using region: {Region}", 
            latitude, longitude, region);

        try
        {
            var observation = region switch
            {
                WeatherRegion.UnitedStates => await _nwsService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.Canada => await _ecccService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.UnitedKingdom => await _metOfficeService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.Germany => await _dwdService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.France => await _meteoFranceService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.Japan => await _jmaService.GetObservationAsync(latitude, longitude, cancellationToken),
                WeatherRegion.Australia => await _bomService.GetObservationAsync(latitude, longitude, cancellationToken),
                _ => await _metarService.GetObservationAsync(latitude, longitude, cancellationToken)
            };

            // Normalise the timestamp to the station's approximate local offset so that
            // callers always receive a DateTimeOffset whose Offset reflects the station's
            // native timezone rather than UTC+0.
            if (observation != null) ApplyStationLocalTime(observation);

            // If regional service fails, try global fallback
            if (observation == null && region != WeatherRegion.GlobalFallback)
            {
                _logger.LogWarning("Regional service failed for {Region}, trying global METAR fallback", region);
                observation = await _metarService.GetObservationAsync(latitude, longitude, cancellationToken);

                // Preserve the original intended region in the observation
                observation?.Region = region;

                if (observation != null) ApplyStationLocalTime(observation);
            }

            if (observation != null)
            {
                _logger.LogInformation("Successfully retrieved observation from {Region} for station {StationId}",
                    observation.Region, observation.StationId);
            }
            else
            {
                _logger.LogWarning("No observation data available for ({Lat}, {Lon})", latitude, longitude);
            }

            return observation;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching observation for ({Lat}, {Lon})", latitude, longitude);
            return null;
        }
    }

    /// <summary>
    /// Converts the observation's UTC timestamp to the station's approximate local offset.
    /// The UTC offset is derived from the station's longitude using the solar-time rule
    /// (offset hours = round(longitude / 15)).  This gives the correct civil hour in all
    /// but a handful of politically irregular timezone zones and requires no external
    /// timezone database.
    /// </summary>
    private static void ApplyStationLocalTime(WeatherObservation observation)
    {
        if (observation.Timestamp is not { } ts) return;

        // Derive the whole-hour UTC offset from the station's longitude.
        // longitude / 15 maps each 15° band to one hour; rounding handles half-zones.
        var offsetHours = (int)Math.Round(observation.Longitude / 15.0);
        offsetHours = Math.Clamp(offsetHours, -12, 14);
        var offset = TimeSpan.FromHours(offsetHours);

        // Convert to the target offset only when the stored value is not already expressed
        // with that offset (avoids double-conversion if a service already set it correctly).
        if (ts.Offset != offset)
        {
            observation.Timestamp = ts.ToOffset(offset);
        }
    }

    /// <summary>
    /// Gets observations from multiple nearby stations (if available)
    /// </summary>
    /// <param name="latitude">Latitude</param>
    /// <param name="longitude">Longitude</param>
    /// <param name="maxResults">Maximum number of results</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>List of weather observations</returns>
    public async Task<List<WeatherObservation>> GetMultipleObservationsAsync(
        double latitude, double longitude, int maxResults = 5, CancellationToken cancellationToken = default)
    {
        // For now, just return the single nearest observation
        // Future enhancement: modify individual services to return multiple stations
        var observation = await GetObservationAsync(latitude, longitude, cancellationToken);
        return observation != null ? [observation] : [];
    }
}
