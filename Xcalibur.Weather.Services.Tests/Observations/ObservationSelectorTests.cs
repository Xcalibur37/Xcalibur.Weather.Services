using FluentAssertions;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests.Observations
{
    /// <summary>
    /// Unit tests for <see cref="ObservationSelector"/>: best-station scoring and gap-filling from nearby stations.
    /// </summary>
    public sealed class ObservationSelectorTests
    {
        private static readonly DateTimeOffset Now = new(2025, 8, 1, 18, 30, 0, TimeSpan.Zero);

        private static WeatherObservation Complete(string id, double distanceKm, int ageMinutes = 10, double temp = 20) => new()
        {
            StationId = id,
            StationName = id,
            Source = "TEST",
            DistanceKm = distanceKm,
            Timestamp = Now.AddMinutes(-ageMinutes),
            TemperatureCelsius = temp,
            DewPointCelsius = 10,
            RelativeHumidity = 53,
            WindSpeedKmh = 15,
            WindDirectionDegrees = 240,
            WindGustKmh = 30,
            PressureHpa = 1015,
            VisibilityKm = 16,
            CloudCover = "Scattered",
            Conditions = "-RA",
            PrecipitationLastHourMm = 0.4
        };

        private static WeatherObservation TemperatureOnly(string id, double distanceKm, int ageMinutes = 10, double temp = 22) => new()
        {
            StationId = id,
            StationName = id,
            Source = "TEST",
            DistanceKm = distanceKm,
            Timestamp = Now.AddMinutes(-ageMinutes),
            TemperatureCelsius = temp
        };

        #region SelectBest

        [Fact]
        public void SelectBest_PrefersCompleteNearbyStationOverSparseNearest()
        {
            // Sparse: 1.6 + 6 missing × 1.5 = 10.6; complete: 3.0 + 0 = 3.0 (equal ages)
            var sparse = TemperatureOnly("SPARSE", 1.6);
            var complete = Complete("COMPLETE", 3.0);

            var result = ObservationSelector.SelectBest([sparse, complete], Now);

            result.Should().BeSameAs(complete);
        }

        [Fact]
        public void SelectBest_PrefersNearestWhenCompletenessIsEqual()
        {
            var near = Complete("NEAR", 5);
            var far = Complete("FAR", 15);

            var result = ObservationSelector.SelectBest([far, near], Now);

            result.Should().BeSameAs(near);
        }

        [Fact]
        public void SelectBest_PenalisesOlderObservations()
        {
            // Older: 2 + 90 min × 0.1 = 11; newer: 6 + 5 min × 0.1 = 6.5
            var older = Complete("OLDER", 2, ageMinutes: 90);
            var newer = Complete("NEWER", 6, ageMinutes: 5);

            var result = ObservationSelector.SelectBest([older, newer], Now);

            result.Should().BeSameAs(newer);
        }

        [Fact]
        public void SelectBest_PrefersAcceptableOverStaleEvenIfStaleScoresBetter()
        {
            // The stale station is far closer but older than the two-hour acceptance limit
            var stale = Complete("STALE", 0.5, ageMinutes: 150);
            var fresh = Complete("FRESH", 40, ageMinutes: 5);

            var result = ObservationSelector.SelectBest([stale, fresh], Now);

            result.Should().BeSameAs(fresh);
        }

        [Fact]
        public void SelectBest_WhenNoneAcceptable_ReturnsBestRemaining()
        {
            var staleNear = Complete("STALE_NEAR", 2, ageMinutes: 180);
            var staleFar = Complete("STALE_FAR", 30, ageMinutes: 180);

            var result = ObservationSelector.SelectBest([staleFar, staleNear], Now);

            result.Should().BeSameAs(staleNear);
        }

        [Fact]
        public void SelectBest_IgnoresCandidatesWithoutTemperature()
        {
            var noTemp = Complete("NO_TEMP", 1);
            noTemp.TemperatureCelsius = null;

            ObservationSelector.SelectBest([noTemp], Now).Should().BeNull();
            ObservationSelector.SelectBest([], Now).Should().BeNull();
        }

        #endregion

        #region FillGaps

        [Fact]
        public void SelectAndFill_FillsMissingFieldsFromNearbyStationAndRecordsContribution()
        {
            // Only a sparse station is close; a complete one is ~10 km beyond it (sparse still scores better)
            var sparse = TemperatureOnly("SPARSE", 1.0);
            var donor = Complete("DONOR", 12.0, temp: 18);

            var result = ObservationSelector.SelectAndFill([sparse, donor], Now);

            result.Should().BeSameAs(sparse);
            result!.WindSpeedKmh.Should().Be(15);
            result.WindDirectionDegrees.Should().Be(240);
            result.WindGustKmh.Should().Be(30);
            result.PressureHpa.Should().Be(1015);
            result.VisibilityKm.Should().Be(16);
            result.CloudCover.Should().Be("Scattered");
            result.Conditions.Should().Be("-RA");

            result.SupplementalSources.Should().ContainSingle();
            var contribution = result.SupplementalSources[0];
            contribution.StationId.Should().Be("DONOR");
            contribution.Source.Should().Be("TEST");
            contribution.DistanceKm.Should().Be(12.0);
            contribution.Timestamp.Should().Be(donor.Timestamp);
            contribution.Fields.Should().BeEquivalentTo(
                nameof(WeatherObservation.WindSpeedKmh), nameof(WeatherObservation.WindDirectionDegrees),
                nameof(WeatherObservation.WindGustKmh), nameof(WeatherObservation.PressureHpa),
                nameof(WeatherObservation.VisibilityKm), nameof(WeatherObservation.CloudCover),
                nameof(WeatherObservation.Conditions));
        }

        [Fact]
        public void FillGaps_NeverFillsThermodynamicOrPrecipitationFields()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0, temp: 22);

            ObservationSelector.FillGaps(primary, [Complete("DONOR", 5, temp: 18)], Now);

            primary.TemperatureCelsius.Should().Be(22);
            primary.DewPointCelsius.Should().BeNull();
            primary.RelativeHumidity.Should().BeNull();
            primary.PrecipitationLastHourMm.Should().BeNull();
            primary.PressureHpa.Should().Be(1015);
        }

        [Fact]
        public void FillGaps_DoesNotOverwriteValuesThePrimaryReported()
        {
            var primary = Complete("PRIMARY", 1.0);
            primary.VisibilityKm = null;
            primary.PressureHpa = 1002;

            var donor = Complete("DONOR", 5);
            donor.VisibilityKm = 3;
            donor.PressureHpa = 1020;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.PressureHpa.Should().Be(1002);
            primary.VisibilityKm.Should().Be(3);
            primary.SupplementalSources.Should().ContainSingle()
                .Which.Fields.Should().Equal(nameof(WeatherObservation.VisibilityKm));
        }

        [Fact]
        public void FillGaps_ReplacesWindAsAGroupWhenDirectionIsMissing()
        {
            var primary = Complete("PRIMARY", 1.0);
            primary.WindSpeedKmh = 4;
            primary.WindDirectionDegrees = null;
            primary.WindGustKmh = null;

            var donor = Complete("DONOR", 10);

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.WindSpeedKmh.Should().Be(15);
            primary.WindDirectionDegrees.Should().Be(240);
            primary.WindGustKmh.Should().Be(30);
        }

        [Fact]
        public void FillGaps_DoesNotUseDonorWithIncompleteWindPair()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var donor = Complete("DONOR", 10);
            donor.WindDirectionDegrees = null;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.WindSpeedKmh.Should().BeNull();
            primary.WindDirectionDegrees.Should().BeNull();
            primary.PressureHpa.Should().Be(1015);
        }

        [Fact]
        public void FillGaps_RespectsPerFieldDistanceLimits()
        {
            // 40 km: beyond the 25 km local-field limit but within the 50 km pressure limit
            var primary = TemperatureOnly("PRIMARY", 1.0);

            ObservationSelector.FillGaps(primary, [Complete("DONOR", 40)], Now);

            primary.PressureHpa.Should().Be(1015);
            primary.WindSpeedKmh.Should().BeNull();
            primary.VisibilityKm.Should().BeNull();
            primary.CloudCover.Should().BeNull();
            primary.Conditions.Should().BeNull();
        }

        [Fact]
        public void FillGaps_IgnoresDonorsBeyondPressureLimit()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);

            ObservationSelector.FillGaps(primary, [Complete("DONOR", 60)], Now);

            primary.PressureHpa.Should().BeNull();
            primary.SupplementalSources.Should().BeEmpty();
        }

        [Fact]
        public void FillGaps_IgnoresStaleNullAndDistancelessDonors()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var stale = Complete("STALE", 5, ageMinutes: 150);
            var noDistance = Complete("NO_DISTANCE", 5);
            noDistance.DistanceKm = null;

            ObservationSelector.FillGaps(primary, [stale, null, noDistance], Now);

            primary.PressureHpa.Should().BeNull();
            primary.SupplementalSources.Should().BeEmpty();
        }

        [Fact]
        public void FillGaps_UsesNearestDonorFirstAndFallsThroughForRemainingFields()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var nearNoSky = Complete("NEAR", 5);
            nearNoSky.CloudCover = null;
            nearNoSky.Conditions = null;
            var farther = Complete("FARTHER", 15);
            farther.PressureHpa = 1030;

            ObservationSelector.FillGaps(primary, [nearNoSky, farther], Now);

            primary.PressureHpa.Should().Be(1015);
            primary.CloudCover.Should().Be("Scattered");
            primary.SupplementalSources.Select(s => s.StationId).Should().Equal("NEAR", "FARTHER");
            primary.SupplementalSources[1].Fields.Should().BeEquivalentTo(
                nameof(WeatherObservation.CloudCover), nameof(WeatherObservation.Conditions));
        }

        [Fact]
        public void FillGaps_SettingConditionsUpdatesThunderstormFlag()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var donor = Complete("DONOR", 5);
            donor.Conditions = "TSRA";

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.Conditions.Should().Be("TSRA");
            primary.HasThunderstorms.Should().BeTrue();
            primary.ThunderStormCondition.Should().Be(ThunderStormCondition.ThunderstormWithRain);
        }

        [Fact]
        public void NeedsSupplement_IsFalseOnlyWhenAllFillableFieldsArePresent()
        {
            ObservationSelector.NeedsSupplement(Complete("C", 1)).Should().BeFalse();
            ObservationSelector.NeedsSupplement(TemperatureOnly("T", 1)).Should().BeTrue();
        }

        [Fact]
        public void NeedsSupplement_TreatsWeatherCodeAndCloudPercentAsPresent()
        {
            var observation = Complete("C", 1);
            observation.Conditions = null;
            observation.CloudCover = null;
            observation.WeatherCode = 3;
            observation.CloudCoverPercent = 95;

            ObservationSelector.NeedsSupplement(observation).Should().BeFalse();
        }

        [Fact]
        public void FillGaps_FillsCloudDescriptionAndPercentTogether()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var donor = Complete("DONOR", 5);
            donor.CloudCoverPercent = 43.75;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.CloudCover.Should().Be("Scattered");
            primary.CloudCoverPercent.Should().Be(43.75);
            primary.SupplementalSources.Should().ContainSingle().Which.Fields.Should()
                .Contain([nameof(WeatherObservation.CloudCover), nameof(WeatherObservation.CloudCoverPercent)]);
        }

        [Fact]
        public void FillGaps_CopiesSignificantWeatherCodeFromDonor()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            primary.CloudCoverPercent = 100;
            var donor = Complete("DONOR", 5);
            donor.WeatherCode = 61;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.WeatherCode.Should().Be(61);
            primary.Conditions.Should().Be("-RA");
            primary.SupplementalSources.Should().ContainSingle().Which.Fields.Should()
                .Contain([nameof(WeatherObservation.Conditions), nameof(WeatherObservation.WeatherCode)]);
        }

        [Fact]
        public void FillGaps_WhenDonorReportsNoWeather_DerivesSkyStateFromPrimaryCloudCover()
        {
            // The donor's clear sky only tells us no weather is occurring; the primary measured its own overcast sky
            var primary = TemperatureOnly("PRIMARY", 1.0);
            primary.CloudCoverPercent = 95;
            var donor = Complete("DONOR", 5);
            donor.Conditions = null;
            donor.WeatherCode = 0;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.WeatherCode.Should().Be(3);
            primary.Conditions.Should().BeNull();
        }

        [Fact]
        public void FillGaps_WhenPrimaryHasNoCloudPercent_UsesDonorSkyState()
        {
            var primary = TemperatureOnly("PRIMARY", 1.0);
            var donor = Complete("DONOR", 5);
            donor.Conditions = null;
            donor.CloudCoverPercent = 18.75;
            donor.WeatherCode = 0;

            ObservationSelector.FillGaps(primary, [donor], Now);

            primary.CloudCoverPercent.Should().Be(18.75);
            primary.WeatherCode.Should().Be(0);
        }

        #endregion
    }
}
