using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Weather.Observation;

/// <summary>
/// Chooses the best station from a set of candidate observations and fills fields it did not report
/// from other nearby stations.
/// </summary>
/// <remarks>
/// The nearest station is not always the best: dense networks include sparse automatic stations that
/// report little more than temperature. Candidates are therefore ranked by an effective distance that adds
/// a penalty per missing core field and per minute of age. Thermodynamic values (temperature, dew point,
/// humidity) always come from the chosen station so they stay mutually consistent; other fields are
/// filled from the nearest fresh donors within limits that reflect how far each quantity can be trusted.
/// Precipitation is never filled because it varies too much over short distances.
/// </remarks>
internal static class ObservationSelector
{
    /// <summary>
    /// Effective-distance penalty (km) for each missing core field.
    /// </summary>
    private const double MissingFieldPenaltyKm = 1.5;

    /// <summary>
    /// Effective-distance penalty (km) for each minute of observation age.
    /// </summary>
    private const double AgePenaltyKmPerMinute = 0.1;

    /// <summary>
    /// Maximum donor distance (km) for wind; also used for visibility, cloud cover and conditions.
    /// </summary>
    private const double LocalFieldMaxDistanceKm = 25;

    /// <summary>
    /// Maximum donor distance (km) for sea-level pressure, which varies smoothly over large areas.
    /// </summary>
    private const double PressureMaxDistanceKm = 50;

    /// <summary>
    /// Selects the best candidate and fills its missing fields from the remaining candidates.
    /// </summary>
    /// <param name="candidates">One observation per station, with <see cref="WeatherObservation.DistanceKm"/> set.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The selected (and supplemented) observation, or <c>null</c> if no candidate has a temperature.</returns>
    public static WeatherObservation? SelectAndFill(IReadOnlyList<WeatherObservation> candidates, DateTimeOffset now)
    {
        var primary = SelectBest(candidates, now);
        if (primary is null) return null;

        var donors = candidates
            .Where(c => !ReferenceEquals(c, primary))
            .OrderBy(c => c.DistanceKm ?? double.MaxValue);
        FillGaps(primary, donors, now);
        return primary;
    }

    /// <summary>
    /// Selects the candidate with the lowest effective distance. Acceptable (fresh, nearby) candidates are
    /// preferred; when none exist the best remaining candidate with a temperature is returned so callers can
    /// still compare it with a fallback source.
    /// </summary>
    /// <param name="candidates">The candidates.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The best candidate, or <c>null</c> if no candidate has a temperature.</returns>
    public static WeatherObservation? SelectBest(IReadOnlyList<WeatherObservation> candidates, DateTimeOffset now)
    {
        WeatherObservation? best = null;
        var bestAcceptable = false;
        var bestScore = double.MaxValue;

        foreach (var candidate in candidates)
        {
            if (candidate.TemperatureCelsius is null) continue;

            var acceptable = ObservationQuality.IsAcceptable(candidate, now);
            var score = GetEffectiveDistanceKm(candidate, now);

            // An acceptable candidate always beats an unacceptable one; otherwise the lower score wins
            if (best != null && ((bestAcceptable && !acceptable) || (bestAcceptable == acceptable && score >= bestScore))) continue;

            best = candidate;
            bestAcceptable = acceptable;
            bestScore = score;
        }

        return best;
    }

    /// <summary>
    /// Fills fields missing from the primary observation using the donors in the order given. Only null fields are
    /// filled; wind speed, direction and gust are taken together from one station so they stay consistent.
    /// Each donor that supplies a value is recorded in <see cref="WeatherObservation.SupplementalSources"/>.
    /// </summary>
    /// <param name="primary">The primary observation (modified in place).</param>
    /// <param name="donors">The donors, nearest first.</param>
    /// <param name="now">The current time.</param>
    public static void FillGaps(WeatherObservation primary, IEnumerable<WeatherObservation?> donors, DateTimeOffset now)
    {
        foreach (var donor in donors)
        {
            if (!NeedsSupplement(primary)) return;
            if (donor is not { DistanceKm: { } distance } || ReferenceEquals(donor, primary) ||
                !ObservationQuality.IsFresh(donor, now)) continue;

            var fields = new List<string>();

            if ((primary.WindSpeedKmh is null || primary.WindDirectionDegrees is null) &&
                donor is { WindSpeedKmh: not null, WindDirectionDegrees: not null } && distance <= LocalFieldMaxDistanceKm)
            {
                primary.WindSpeedKmh = donor.WindSpeedKmh;
                primary.WindDirectionDegrees = donor.WindDirectionDegrees;
                primary.WindGustKmh = donor.WindGustKmh;
                fields.Add(nameof(WeatherObservation.WindSpeedKmh));
                fields.Add(nameof(WeatherObservation.WindDirectionDegrees));
                if (donor.WindGustKmh.HasValue) fields.Add(nameof(WeatherObservation.WindGustKmh));
            }

            if (primary.PressureHpa is null && donor.PressureHpa.HasValue && distance <= PressureMaxDistanceKm)
            {
                primary.PressureHpa = donor.PressureHpa;
                fields.Add(nameof(WeatherObservation.PressureHpa));
            }

            if (distance <= LocalFieldMaxDistanceKm)
            {
                if (primary.VisibilityKm is null && donor.VisibilityKm.HasValue)
                {
                    primary.VisibilityKm = donor.VisibilityKm;
                    fields.Add(nameof(WeatherObservation.VisibilityKm));
                }

                if (!HasCloudCover(primary) && HasCloudCover(donor))
                {
                    primary.CloudCover = donor.CloudCover;
                    primary.CloudCoverPercent = donor.CloudCoverPercent;
                    if (!string.IsNullOrWhiteSpace(donor.CloudCover)) fields.Add(nameof(WeatherObservation.CloudCover));
                    if (donor.CloudCoverPercent.HasValue) fields.Add(nameof(WeatherObservation.CloudCoverPercent));
                }

                if (!HasPresentWeather(primary) && HasPresentWeather(donor))
                {
                    FillPresentWeather(primary, donor, fields);
                }
            }

            if (fields.Count == 0) continue;

            primary.SupplementalSources.Add(new ObservationContribution
            {
                Source = donor.Source,
                StationId = donor.StationId,
                StationName = donor.StationName,
                DistanceKm = distance,
                Timestamp = donor.Timestamp,
                Fields = fields
            });
        }
    }

    /// <summary>
    /// Determines whether the observation is missing any field that can be filled from another station.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <returns><c>true</c> if any fillable field is missing; otherwise, <c>false</c>.</returns>
    public static bool NeedsSupplement(WeatherObservation observation) =>
        observation.WindSpeedKmh is null || observation.WindDirectionDegrees is null ||
        observation.PressureHpa is null || observation.VisibilityKm is null ||
        !HasCloudCover(observation) || !HasPresentWeather(observation);

    /// <summary>
    /// Copies the donor's present weather (description and code) to the primary observation. When the donor reports
    /// no significant weather (a sky-state code) and the primary measured its own cloud cover, the sky state is
    /// derived from the primary's cloud cover instead, because the donor only contributes the absence of weather.
    /// </summary>
    /// <param name="primary">The primary observation.</param>
    /// <param name="donor">The donor observation.</param>
    /// <param name="fields">The list of filled field names.</param>
    private static void FillPresentWeather(WeatherObservation primary, WeatherObservation donor, List<string> fields)
    {
        if (!string.IsNullOrWhiteSpace(donor.Conditions))
        {
            primary.Conditions = donor.Conditions;
            fields.Add(nameof(WeatherObservation.Conditions));
        }

        if (donor.WeatherCode is not { } code) return;

        primary.WeatherCode = ObservationWeatherCodes.IsSkyCode(code) && primary.CloudCoverPercent.HasValue
            ? ObservationWeatherCodes.FromCloudCoverPercent(primary.CloudCoverPercent)
            : code;
        fields.Add(nameof(WeatherObservation.WeatherCode));
    }

    /// <summary>
    /// Determines whether the observation reports cloud cover (as a description or a percentage).
    /// </summary>
    private static bool HasCloudCover(WeatherObservation observation) =>
        observation.CloudCoverPercent.HasValue || !string.IsNullOrWhiteSpace(observation.CloudCover);

    /// <summary>
    /// Determines whether the observation reports present weather (as a description or a code).
    /// </summary>
    private static bool HasPresentWeather(WeatherObservation observation) =>
        observation.WeatherCode.HasValue || !string.IsNullOrWhiteSpace(observation.Conditions);

    /// <summary>
    /// Gets the effective distance used to rank candidates: the real distance plus penalties for missing
    /// core fields and for age.
    /// </summary>
    /// <param name="observation">The observation.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The effective distance in km.</returns>
    private static double GetEffectiveDistanceKm(WeatherObservation observation, DateTimeOffset now)
    {
        var missing = 0;
        if (observation.DewPointCelsius is null && observation.RelativeHumidity is null) missing++;
        if (observation.WindSpeedKmh is null || observation.WindDirectionDegrees is null) missing++;
        if (observation.PressureHpa is null) missing++;
        if (observation.VisibilityKm is null) missing++;
        if (!HasCloudCover(observation)) missing++;
        if (!HasPresentWeather(observation)) missing++;

        var ageMinutes = observation.Timestamp is { } ts ? Math.Max(0, (now - ts).TotalMinutes) : 0;
        return (observation.DistanceKm ?? 0) + missing * MissingFieldPenaltyKm + ageMinutes * AgePenaltyKmPerMinute;
    }
}
