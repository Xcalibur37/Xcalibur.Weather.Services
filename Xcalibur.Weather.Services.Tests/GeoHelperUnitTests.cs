using FluentAssertions;
using Xcalibur.Weather.Services.Weather.Observation;

namespace Xcalibur.Weather.Services.Tests
{
    /// <summary>
    /// Unit tests for <see cref="GeoHelper"/> meteorological calculations.
    /// Covers <see cref="GeoHelper.CalculateRelativeHumidity"/> and
    /// <see cref="GeoHelper.CalculateDewPoint"/>, verifying round-trip consistency
    /// and edge-case clamping.
    /// </summary>
    public sealed class GeoHelperMeteorologyUnitTests
    {
        #region CalculateDewPoint

        [Theory]
        [InlineData(20.0, 50.0)]   // 20 °C / 50% RH — dewpoint ≈ 9.3 °C
        [InlineData(30.0, 80.0)]   // 30 °C / 80% RH — dewpoint ≈ 26.2 °C
        [InlineData(0.0, 100.0)]   // 0 °C / 100% RH — dewpoint = 0 °C (saturated)
        [InlineData(-10.0, 60.0)]  // Sub-zero
        public void CalculateDewPoint_ProducesPhysicallyReasonableResult(double tempC, double rh)
        {
            // Act
            var dewPoint = GeoHelper.CalculateDewPoint(tempC, rh);

            // Assert — dew point must always be ≤ air temperature
            dewPoint.Should().BeLessThanOrEqualTo(tempC + 0.01); // tiny tolerance for float rounding
        }

        [Fact]
        public void CalculateDewPoint_At100PercentHumidity_EqualsAirTemperature()
        {
            // Arrange
            const double tempC = 25.0;

            // Act
            var dewPoint = GeoHelper.CalculateDewPoint(tempC, 100.0);

            // Assert
            dewPoint.Should().BeApproximately(tempC, 0.05);
        }

        [Fact]
        public void CalculateDewPoint_AtLowHumidity_IsMuchBelowAirTemp()
        {
            // Arrange — hot dry conditions
            const double tempC = 35.0;

            // Act
            var dewPoint = GeoHelper.CalculateDewPoint(tempC, 10.0);

            // Assert — dew point should be well below air temp in dry conditions
            dewPoint.Should().BeLessThan(tempC - 20.0);
        }

        #endregion

        #region CalculateRelativeHumidity

        [Theory]
        [InlineData(20.0, 10.0)]   // common summer morning conditions
        [InlineData(30.0, 25.0)]   // humid tropical
        [InlineData(0.0, -5.0)]    // cold winter
        public void CalculateRelativeHumidity_ResultInValidRange(double tempC, double dewpC)
        {
            // Act
            var rh = GeoHelper.CalculateRelativeHumidity(tempC, dewpC);

            // Assert
            rh.Should().BeInRange(0.0, 100.0);
        }

        [Fact]
        public void CalculateRelativeHumidity_WhenDewpointEqualsTemp_Returns100Percent()
        {
            // Arrange
            const double tempC = 20.0;

            // Act
            var rh = GeoHelper.CalculateRelativeHumidity(tempC, tempC);

            // Assert
            rh.Should().BeApproximately(100.0, 0.1);
        }

        #endregion

        #region Round-trip consistency

        [Theory]
        [InlineData(15.0, 60.0)]
        [InlineData(25.0, 75.0)]
        [InlineData(-5.0, 85.0)]
        public void DewPointAndRelativeHumidity_AreConsistentRoundTrip(double tempC, double rh)
        {
            // Act — derive dew point from (temp, rh) then re-derive rh from (temp, dewPoint)
            var dewPoint = GeoHelper.CalculateDewPoint(tempC, rh);
            var recoveredRh = GeoHelper.CalculateRelativeHumidity(tempC, dewPoint);

            // Assert — should recover the original rh within 1%
            recoveredRh.Should().BeApproximately(rh, 1.0);
        }

        #endregion
    }
}
