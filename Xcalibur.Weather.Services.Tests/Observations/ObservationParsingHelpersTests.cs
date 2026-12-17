using FluentAssertions;
using Xcalibur.Weather.Models.Implementation.Observations;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests.Observations
{
    /// <summary>
    /// Unit tests for the shared observation parsing helpers:
    /// <see cref="ThunderstormConditionParser"/>, <see cref="ObservationHelper.GetCloudCoverDescriptionFromPercent"/>
    /// and <see cref="GeoHelper.GetBoundingBox"/>.
    /// </summary>
    public sealed class ObservationParsingHelpersTests
    {
        #region ThunderstormConditionParser

        [Theory]
        [InlineData(null, ThunderStormCondition.None)]
        [InlineData("", ThunderStormCondition.None)]
        [InlineData("Mostly Cloudy", ThunderStormCondition.None)]
        [InlineData("Strong Wind Gusts", ThunderStormCondition.None)]
        [InlineData("GUSTS", ThunderStormCondition.None)]
        [InlineData("-RA BR", ThunderStormCondition.None)]
        [InlineData("TS", ThunderStormCondition.Thunderstorm)]
        [InlineData("+TS", ThunderStormCondition.HeavyThunderstorm)]
        [InlineData("-TS", ThunderStormCondition.LightThunderstorm)]
        [InlineData("VCTS", ThunderStormCondition.ThunderstormInVicinity)]
        [InlineData("+TSRA", ThunderStormCondition.ThunderstormWithRain)]
        [InlineData("-TSRA BR", ThunderStormCondition.ThunderstormWithRain)]
        [InlineData("TSGR", ThunderStormCondition.ThunderstormWithHail)]
        [InlineData("TSGS", ThunderStormCondition.ThunderstormWithHail)]
        [InlineData("TSSN", ThunderStormCondition.ThunderstormWithSnow)]
        [InlineData("RETS", ThunderStormCondition.None)]
        public void Parse_MetarGroups(string? conditions, ThunderStormCondition expected)
        {
            ThunderstormConditionParser.Parse(conditions).Should().Be(expected);
        }

        [Theory]
        [InlineData("Thunderstorm", ThunderStormCondition.Thunderstorm)]
        [InlineData("Thunderstorms", ThunderStormCondition.Thunderstorm)]
        [InlineData("Thunderstorm with lightning", ThunderStormCondition.Thunderstorm)]
        [InlineData("Light Rain and Thunderstorms", ThunderStormCondition.ThunderstormWithRain)]
        [InlineData("Thundershowers", ThunderStormCondition.ThunderstormWithRain)]
        [InlineData("Thunderstorm with Hail", ThunderStormCondition.ThunderstormWithHail)]
        [InlineData("Thunderstorm in Vicinity", ThunderStormCondition.ThunderstormInVicinity)]
        [InlineData("Heavy Thunderstorm", ThunderStormCondition.HeavyThunderstorm)]
        [InlineData("Light Thunderstorm", ThunderStormCondition.LightThunderstorm)]
        public void Parse_EnglishText(string conditions, ThunderStormCondition expected)
        {
            ThunderstormConditionParser.Parse(conditions).Should().Be(expected);
        }

        [Theory]
        [InlineData("FRQ LTGICCG", ThunderStormCondition.LightningFrequent)]
        [InlineData("OCNL LTG DSNT W", ThunderStormCondition.LightningOccasional)]
        [InlineData("LTG DSNT NE", ThunderStormCondition.LightningDistant)]
        [InlineData("Lightning", ThunderStormCondition.Lightning)]
        public void Parse_Lightning(string conditions, ThunderStormCondition expected)
        {
            ThunderstormConditionParser.Parse(conditions).Should().Be(expected);
        }

        [Theory]
        [InlineData("Thunderstorm", true)]
        [InlineData("Wind Gusts", false)]
        public void WeatherObservation_SettingConditions_SetsThunderstormFlag(string conditions, bool expected)
        {
            // Act — the Conditions setter parses thunderstorm activity
            var observation = new WeatherObservation { Conditions = conditions };

            // Assert
            observation.HasThunderstorms.Should().Be(expected);
            (observation.ThunderStormCondition != ThunderStormCondition.None).Should().Be(expected);
        }

        #endregion

        #region Cloud cover from percent

        [Theory]
        [InlineData(0.0, "Clear")]
        [InlineData(5.0, "Few")]      // any cloud is at least 1 okta
        [InlineData(25.0, "Few")]
        [InlineData(50.0, "Scattered")]
        [InlineData(75.0, "Broken")]
        [InlineData(95.0, "Broken")]  // only 100 % is overcast
        [InlineData(100.0, "Overcast")]
        public void GetCloudCoverDescriptionFromPercent_MapsToOktaDescriptions(double percent, string expected)
        {
            ObservationHelper.GetCloudCoverDescriptionFromPercent(percent).Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(-1.0)]
        [InlineData(101.0)]
        public void GetCloudCoverDescriptionFromPercent_InvalidValues_ReturnNull(double? percent)
        {
            ObservationHelper.GetCloudCoverDescriptionFromPercent(percent).Should().BeNull();
        }

        #endregion

        #region Bounding box

        [Fact]
        public void GetBoundingBox_ContainsCentreAndCoversRadius()
        {
            // Arrange — Toronto, 50 km
            const double lat = 43.65;
            const double lon = -79.38;

            // Act
            var (minLat, minLon, maxLat, maxLon) = GeoHelper.GetBoundingBox(lat, lon, 50);

            // Assert — ~0.45° of latitude; longitude span is wider by 1/cos(lat)
            minLat.Should().BeLessThan(lat);
            maxLat.Should().BeGreaterThan(lat);
            minLon.Should().BeLessThan(lon);
            maxLon.Should().BeGreaterThan(lon);
            (maxLat - minLat).Should().BeApproximately(0.9, 0.02);
            (maxLon - minLon).Should().BeGreaterThan(maxLat - minLat);

            // Edges are at least the radius away from the centre
            GeoHelper.CalculateDistanceInKm(lat, lon, maxLat, lon).Should().BeApproximately(50, 0.5);
            GeoHelper.CalculateDistanceInKm(lat, lon, lat, maxLon).Should().BeGreaterThanOrEqualTo(49.5);
        }

        [Fact]
        public void GetBoundingBox_NearPole_IsClampedToValidRange()
        {
            // Act
            var (minLat, minLon, maxLat, maxLon) = GeoHelper.GetBoundingBox(89.9, 0, 100);

            // Assert
            maxLat.Should().BeLessThanOrEqualTo(90);
            minLat.Should().BeGreaterThanOrEqualTo(-90);
            minLon.Should().BeGreaterThanOrEqualTo(-180);
            maxLon.Should().BeLessThanOrEqualTo(180);
        }

        #endregion
    }
}
