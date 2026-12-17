using FluentAssertions;
using Xcalibur.Weather.Models.Implementation.Observations;

namespace Xcalibur.Weather.Services.Tests.Observations
{
    /// <summary>
    /// Unit tests for <see cref="ObservationWeatherCodes"/> and <see cref="ApparentTemperatureCalculator"/>.
    /// </summary>
    public sealed class ObservationWeatherCodesTests
    {
        #region METAR present weather

        [Theory]
        [InlineData("-RA", 61)]
        [InlineData("RA", 63)]
        [InlineData("+RA", 65)]
        [InlineData("-DZ", 51)]
        [InlineData("+DZ", 55)]
        [InlineData("-SN", 71)]
        [InlineData("SN", 73)]
        [InlineData("+SN", 75)]
        [InlineData("SG", 77)]
        [InlineData("GS", 77)]
        [InlineData("-SHRA", 80)]
        [InlineData("SHRA", 81)]
        [InlineData("+SHRA", 82)]
        [InlineData("-SHSN", 85)]
        [InlineData("SHSN", 86)]
        [InlineData("SHGS", 86)]
        [InlineData("SHGR", 81)]
        [InlineData("-FZRA", 66)]
        [InlineData("FZRA", 67)]
        [InlineData("-FZDZ", 56)]
        [InlineData("FZDZ", 57)]
        [InlineData("PL", 67)]
        [InlineData("-PL", 66)]
        [InlineData("FG", 45)]
        [InlineData("FZFG", 48)]
        [InlineData("TS", 95)]
        [InlineData("-TSRA", 95)]
        [InlineData("+TSRA", 95)]
        [InlineData("VCTS", 95)]
        [InlineData("TSGS", 96)]
        [InlineData("TSRAGR", 96)]
        [InlineData("+TSRAGR", 99)]
        [InlineData("UP", 61)]
        [InlineData("DS", 31)]
        [InlineData("+SS", 34)]
        [InlineData("-rasn", 71)]
        public void FromMetarWeather_DecodesSingleGroups(string presentWeather, int expected)
        {
            ObservationWeatherCodes.FromMetarWeather(presentWeather).Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("BR")]
        [InlineData("HZ")]
        [InlineData("FU")]
        [InlineData("BLSN")]
        [InlineData("DRSN")]
        [InlineData("MIFG")]
        [InlineData("BCFG")]
        [InlineData("PRFG")]
        [InlineData("VCSH")]
        [InlineData("VCFG")]
        [InlineData("RERA")]
        [InlineData("NSW")]
        [InlineData("IC")]
        [InlineData("XYZ")]
        public void FromMetarWeather_ReturnsNullWhenNoSignificantWeather(string? presentWeather)
        {
            ObservationWeatherCodes.FromMetarWeather(presentWeather).Should().BeNull();
        }

        [Theory]
        [InlineData("-RA BR", 61)]
        [InlineData("BR -RA", 61)]
        [InlineData("-RA SN", 73)]
        [InlineData("FG -DZ", 51)]
        [InlineData("-SN FZFG", 71)]
        [InlineData("RA FZRA", 67)]
        [InlineData("-RA VCTS", 95)]
        [InlineData("-SHRA +SHRA", 82)]
        [InlineData("RERA -SN", 71)]
        public void FromMetarWeather_ReturnsMostSignificantGroup(string presentWeather, int expected)
        {
            ObservationWeatherCodes.FromMetarWeather(presentWeather).Should().Be(expected);
        }

        #endregion

        #region Cloud cover

        [Theory]
        [InlineData("CLR", 0.0)]
        [InlineData("SKC", 0.0)]
        [InlineData("NCD", 0.0)]
        [InlineData("CAVOK", 0.0)]
        [InlineData("FEW", 18.75)]
        [InlineData("SCT", 43.75)]
        [InlineData("BKN", 75.0)]
        [InlineData("OVC", 100.0)]
        [InlineData("VV", 100.0)]
        [InlineData(" ovc ", 100.0)]
        public void CloudCoverPercentFromAmount_MapsOktaMidpoints(string amount, double expected)
        {
            ObservationWeatherCodes.CloudCoverPercentFromAmount(amount).Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Overcast")]
        public void CloudCoverPercentFromAmount_ReturnsNullForUnknownAmounts(string? amount)
        {
            ObservationWeatherCodes.CloudCoverPercentFromAmount(amount).Should().BeNull();
        }

        [Theory]
        [InlineData(0.0, 0)]
        [InlineData(19.9, 0)]
        [InlineData(20.0, 1)]
        [InlineData(49.9, 1)]
        [InlineData(50.0, 2)]
        [InlineData(79.9, 2)]
        [InlineData(80.0, 3)]
        [InlineData(100.0, 3)]
        public void FromCloudCoverPercent_UsesForecastModelThresholds(double percent, int expected)
        {
            ObservationWeatherCodes.FromCloudCoverPercent(percent).Should().Be(expected);
        }

        [Fact]
        public void FromCloudCoverPercent_ReturnsNullForUnknownCover()
        {
            ObservationWeatherCodes.FromCloudCoverPercent(null).Should().BeNull();
            ObservationWeatherCodes.FromCloudCoverPercent(double.NaN).Should().BeNull();
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(3, true)]
        [InlineData(45, false)]
        [InlineData(61, false)]
        [InlineData(null, false)]
        public void IsSkyCode_IdentifiesSkyStateCodes(int? code, bool expected)
        {
            ObservationWeatherCodes.IsSkyCode(code).Should().Be(expected);
        }

        [Theory]
        [InlineData(0, 0.0)]       // sky clear
        [InlineData(52, 0.0)]      // CAVOK
        [InlineData(1, 18.75)]     // FEW
        [InlineData(2, 43.75)]     // SCT
        [InlineData(56, 75.0)]     // thin broken
        [InlineData(4, 100.0)]     // OVC
        [InlineData(32, 12.5)]     // 1 okta
        [InlineData(38, 87.5)]     // 7 oktas
        [InlineData(39, 100.0)]    // 8 oktas
        [InlineData(40, 100.0)]    // sky obscured
        public void CloudCoverPercentFromEcccAmountCodes_DecodesCode(int code, double expected)
        {
            ObservationWeatherCodes.CloudCoverPercentFromEcccAmountCodes(code).Should().Be(expected);
        }

        [Fact]
        public void CloudCoverPercentFromEcccAmountCodes_UsesLargestLayerAmount()
        {
            ObservationWeatherCodes.CloudCoverPercentFromEcccAmountCodes(32, 38, null).Should().Be(87.5);
        }

        [Fact]
        public void CloudCoverPercentFromEcccAmountCodes_ReturnsNullWithoutCloudAmount()
        {
            ObservationWeatherCodes.CloudCoverPercentFromEcccAmountCodes().Should().BeNull();
            ObservationWeatherCodes.CloudCoverPercentFromEcccAmountCodes(null, 31, 41, 6, 18).Should().BeNull();
        }

        #endregion

        #region Apparent temperature

        [Fact]
        public void ApparentTemperature_MatchesBureauOfMeteorologyFormula()
        {
            // T = 30 °C, RH = 50 %, wind 18 km/h (5 m/s):
            // e = 0.5 × 6.105 × exp(17.27 × 30 / 267.7) = 21.14 hPa; AT = 30 + 6.98 - 3.50 - 4.00 = 29.48
            var result = ApparentTemperatureCalculator.Calculate(30, 50, null, 18);

            result.Should().BeApproximately(29.48, 0.01);
        }

        [Fact]
        public void ApparentTemperature_UsesDewPointWhenHumidityIsMissing()
        {
            var fromHumidity = ApparentTemperatureCalculator.Calculate(20, 100, null, 0);
            var fromDewPoint = ApparentTemperatureCalculator.Calculate(20, null, 20, 0);

            fromDewPoint.Should().BeApproximately(fromHumidity!.Value, 0.001);
        }

        [Fact]
        public void ApparentTemperature_IsColderThanAirTemperatureInWind()
        {
            var result = ApparentTemperatureCalculator.Calculate(0, 80, null, 40);

            result.Should().BeLessThan(-5);
        }

        [Theory]
        [InlineData(null, 50.0, 10.0)]
        [InlineData(20.0, 50.0, null)]
        public void ApparentTemperature_ReturnsNullWithoutTemperatureOrWind(double? temperature, double? humidity, double? wind)
        {
            ApparentTemperatureCalculator.Calculate(temperature, humidity, null, wind).Should().BeNull();
        }

        [Fact]
        public void ApparentTemperature_ReturnsNullWithoutHumidityOrDewPoint()
        {
            ApparentTemperatureCalculator.Calculate(20, null, null, 10).Should().BeNull();
        }

        [Fact]
        public void WeatherObservation_ExposesApparentTemperatureFromItsMeasurements()
        {
            var observation = new WeatherObservation
            {
                TemperatureCelsius = 30,
                RelativeHumidity = 50,
                WindSpeedKmh = 18
            };

            observation.ApparentTemperatureCelsius.Should().BeApproximately(29.48, 0.01);
        }

        #endregion

        #region National present-weather tables

        [Theory]
        [InlineData(3, null, 2)]       // cloudy without a cloud measurement keeps DWD's own sky state
        [InlineData(3, 90.0, 3)]       // the measured cloud cover grades the sky state
        [InlineData(31, null, null)]   // gusts without a cloud measurement
        [InlineData(0, 50.0, null)]    // not in the DWD table
        [InlineData(null, 50.0, null)]
        public void FromDwdPresentWeather_HandlesSkyStateAndUnknownCodes(int? code, double? cloud, int? expected)
        {
            ObservationWeatherCodes.FromDwdPresentWeather(code, cloud).Should().Be(expected);
        }

        [Fact]
        public void FromEcccPresentWeather_WithNoCodes_ReturnsNull()
        {
            ObservationWeatherCodes.FromEcccPresentWeather(50.0, null, null, null).Should().BeNull();
        }

        [Fact]
        public void FromEcccPresentWeather_IgnoresMissingCodesBesideSignificantWeather()
        {
            ObservationWeatherCodes.FromEcccPresentWeather(100.0, 811, 366, 200).Should().Be(65);
        }

        [Theory]
        [InlineData(new[] { 17, 65 }, 95)]       // thunderstorm without precipitation outranks light rain
        [InlineData(new[] { 92, 79 }, 67)]       // ice pellets (freezing) outrank light snow
        [InlineData(new[] { 167, 10 }, 0)]       // showers in the vicinity and mist are not significant
        [InlineData(new[] { 828 }, 95)]          // thunderstorm in the vicinity
        public void FromEcccPresentWeather_SelectsMostSignificant(int[] codes, int expected)
        {
            var values = Array.ConvertAll(codes, code => (int?)code);
            ObservationWeatherCodes.FromEcccPresentWeather(0.0, values).Should().Be(expected);
        }

        [Fact]
        public void FromJmaWeather_ReturnsNullForUnknownCode()
        {
            ObservationWeatherCodes.FromJmaWeather(17).Should().BeNull();
        }

        #endregion
    }
}
