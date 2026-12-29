namespace Xcalibur.Weather.Services
{
    /// <summary>
    /// Holds the URLs (and URL templates) of every external API used by the services.
    /// Templates use positional placeholders ({0}, {1}, ...) intended for <see cref="string.Format(string, object[])"/>.
    /// </summary>
    public static class ServiceUrls
    {
        /// <summary>
        /// IpGeolocation.io Astronomy API.
        /// </summary>
        public static class IpGeo
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://api.ipgeolocation.io/v2/astronomy";

            /// <summary>Test template: {0} = API key.</summary>
            public const string TestIpGeoUrl = $"{BaseUrl}?apiKey={{0}}";

            /// <summary>Astronomy template: {0} = API key, {1} = latitude, {2} = longitude.</summary>
            public const string AstronomyUrl = $"{BaseUrl}?apiKey={{0}}&lat={{1}}&long={{2}}";
        }

        /// <summary>
        /// SunriseSunset.io API.
        /// </summary>
        public static class SunriseSunset
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://api.sunrisesunset.io/json";

            /// <summary>Astronomy template: {0} = latitude, {1} = longitude.</summary>
            public const string ServiceUrl = $"{BaseUrl}?lat={{0}}&lng={{1}}";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestSunriseSunsetUrl = $"{BaseUrl}?lat=38.907192&lng=-77.036873";
        }

        /// <summary>
        /// Geocodio Geocoding API.
        /// </summary>
        public static class Geocodio
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://api.geocod.io/v1.9/geocode";

            /// <summary>Test template: {0} = API key.</summary>
            public const string TestGeocodioUrl = $"{BaseUrl}?api_key={{0}}";

            /// <summary>Geocode template: {0} = API key, {1} = query, {2} = country.</summary>
            public const string GeocodioUrl = $"{BaseUrl}?api_key={{0}}&q={{1}}&country={{2}}";
        }

        /// <summary>
        /// OpenStreetMap Nominatim geocoding API.
        /// </summary>
        public static class OpenStreetMap
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://nominatim.openstreetmap.org/search?format=json&addressdetails=1";

            /// <summary>Search template: {0} = language code, {1} = query.</summary>
            public const string OpenStreetMapUrl = $"{BaseUrl}&accept-language={{0}}&q={{1}}";

            /// <summary>Search template: {0} = language code, {1} = query, {2} = country code.</summary>
            public const string OpenStreetMapWithCountryUrl = $"{BaseUrl}&accept-language={{0}}&q={{1}}&countrycodes={{2}}";

            /// <summary>Reverse geocoding (city level) template: {0} = latitude, {1} = longitude.</summary>
            public const string OpenStreetMapReverseUrl =
                "https://nominatim.openstreetmap.org/reverse?format=json&addressdetails=1&zoom=10&lat={0}&lon={1}";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestOpenStreetMapUrl = $"{BaseUrl}&limit=1&q=London";
        }

        /// <summary>
        /// Atmospore pollen API.
        /// </summary>
        public static class Atmospore
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://pollenapi.com/v1/pollen";

            /// <summary>Forecast template: {0} = longitude, {1} = latitude, {2} = date, {3} = forecast days.</summary>
            public const string ForecastUrl = $"{BaseUrl}?lon={{0}}&lat={{1}}&dt={{2}}&forecast_days={{3}}";

            /// <summary>Sample request used to test the endpoint and API key.</summary>
            public const string TestAtmosporeUrl = $"{BaseUrl}?lon=-77.804161&lat=39.4300996&dt=2026-05-27&forecast_days=1";
        }

        /// <summary>
        /// Open-Meteo weather and air quality APIs.
        /// </summary>
        public static class OpenMeteo
        {
            private const string BaseForecastUrl = "https://api.open-meteo.com/v1/forecast";

            /// <summary>Forecast base template: {0} = latitude, {1} = longitude.</summary>
            private const string BaseForecastLatLongModelUrl = $"{BaseForecastUrl}?latitude={{0}}&longitude={{1}}&models={{2}}&timezone=auto";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestForecastUrl = $"{BaseForecastUrl}?latitude=38.907192&longitude=-77.036873&current=temperature_2m&timezone=auto";

            /// <summary>Air quality base template: {0} = latitude, {1} = longitude.</summary>
            private const string BaseAqiUrl = "https://air-quality-api.open-meteo.com/v1/air-quality";

            /// <summary>The base AQI lat long URL</summary>
            private const string BaseAqiLatLongUrl = $"{BaseAqiUrl}?latitude={{0}}&longitude={{1}}&timezone=auto";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestAqiUrl = $"{BaseAqiUrl}?latitude=38.907192&longitude=-77.036873&timezone=auto";

            /// <summary>Current forecast template: {0} = latitude, {1} = longitude, {2} = model.</summary>
            public const string CurrentForecastUrl =
                $"{BaseForecastLatLongModelUrl}&forecast_hours=18&current=temperature_2m,relative_humidity_2m,apparent_temperature,precipitation,rain," +
                $"showers,snowfall,weather_code,cloud_cover,pressure_msl,surface_pressure,wind_speed_10m,wind_direction_10m,wind_gusts_10m," +
                $"is_day&cell_selection=land";

            /// <summary>15-minute forecast template: {0} = latitude, {1} = longitude, {2} = model.</summary>
            public const string ShortTermForecastUrl =
                $"{BaseForecastLatLongModelUrl}&forecast_days=1&minutely_15=temperature_2m,relative_humidity_2m,dew_point_2m,precipitation,rain,showers," +
                $"snowfall,snowfall_height,cloud_cover,visibility,wind_speed_10m,wind_direction_10m,wind_gusts_10m,weather_code,is_day&cell_selection=land";

            /// <summary>Hourly forecast template: {0} = latitude, {1} = longitude, {2} = model, {3} = forecast days, {4} = past days.</summary>
            public const string HourlyForecast48HoursUrl =
                $"{BaseForecastLatLongModelUrl}&hourly=temperature_2m,relative_humidity_2m,dew_point_2m,apparent_temperature,precipitation_probability," +
                $"precipitation,rain,showers,snowfall,weather_code,cloud_cover,visibility,wind_speed_10m,wind_direction_10m,wind_gusts_10m" +
                $"&forecast_days={{3}}&past_days={{4}}&cell_selection=land";

            /// <summary>Supplemental hourly forecast template: {0} = latitude, {1} = longitude, {2} = model, {3} = forecast days, {4} = past days.</summary>
            public const string HourlyForecast48HoursSupplementalUrl =
                $"{BaseForecastLatLongModelUrl}&hourly=snow_depth,pressure_msl,surface_pressure,uv_index,soil_moisture_9_to_27cm,soil_moisture_27_to_81cm," +
                $"is_day&forecast_days={{3}}&past_days={{4}}&cell_selection=land";

            /// <summary>Daily forecast template: {0} = latitude, {1} = longitude, {2} = model, {3} = forecast days, {4} = past days.</summary>
            public const string DailyForecastUrl =
                $"{BaseForecastLatLongModelUrl}&daily=temperature_2m_min,temperature_2m_max,weather_code,sunrise,sunset,daylight_duration,sunshine_duration," +
                $"rain_sum,showers_sum,snowfall_sum,precipitation_sum,precipitation_hours,precipitation_probability_max,wind_speed_10m_max,wind_gusts_10m_max" +
                $"&forecast_days={{3}}&past_days={{4}}&cell_selection=land";

            /// <summary>Supplemental daily forecast template: {0} = latitude, {1} = longitude, {2} = model, {3} = forecast days, {4} = past days.</summary>
            public const string DailyForecast48HoursSupplementalUrl =
                $"{BaseForecastLatLongModelUrl}&daily=relative_humidity_2m_min,relative_humidity_2m_max&forecast_days={{3}}&past_days={{4}}&cell_selection=land";

            /// <summary>Current air quality template: {0} = latitude, {1} = longitude.</summary>
            public const string CurrentAqiUrl =
                $"{BaseAqiLatLongUrl}&current=us_aqi,pm10,carbon_monoxide,pm2_5,nitrogen_dioxide,sulphur_dioxide,ozone,aerosol_optical_depth,dust," +
                $"uv_index,uv_index_clear_sky,ammonia&forecast_hours=1&cell_selection=land";

            /// <summary>Hourly air quality template: {0} = latitude, {1} = longitude, {2} = forecast days, {3} = past days.</summary>
            public const string HourlyAqiUrl =
                $"{BaseAqiLatLongUrl}&hourly=us_aqi,us_aqi_pm2_5,us_aqi_pm10,us_aqi_nitrogen_dioxide,us_aqi_carbon_monoxide,us_aqi_ozone,us_aqi_sulphur_dioxide," +
                $"european_aqi_pm2_5,european_aqi_pm10,european_aqi_nitrogen_dioxide,european_aqi_ozone,european_aqi_sulphur_dioxide,european_aqi,pm10," +
                $"pm2_5,carbon_monoxide,nitrogen_dioxide,sulphur_dioxide,ozone&forecast_days={{2}}&past_days={{3}}&cell_selection=land";
        }

        /// <summary>
        /// Weather alert APIs (Meteoalarm, NWS, GDACS, Environment Canada, BOM, EMSC, DWD).
        /// </summary>
        public static class WeatherAlerts
        {
            /// <summary>The base NWS URL</summary>
            private const string BaseNwsUrl = "https://api.weather.gov/alerts/active";

            /// <summary>NWS alerts template: {0} = latitude, {1} = longitude.</summary>
            public const string NwsAlertsUrl = $"{BaseNwsUrl}?point={{0}},{{1}}";

            /// <summary>NWS zone alerts template: {0} = comma-separated county/forecast zone codes (e.g., "WVC037,WVZ053").</summary>
            public const string NwsZoneAlertsUrl = $"{BaseNwsUrl}?zone={{0}}";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestNwsAlertsUrl = $"{BaseNwsUrl}?point=38.907192,-77.036873";

            /// <summary>The base meteoalarm URL</summary>
            private const string BaseMeteoalarmUrl = "https://feeds.meteoalarm.org/api/v1/warnings/feeds";

            /// <summary>Meteoalarm feeds template: {0} = country feed slug (e.g., "austria").</summary>
            public const string MeteoalarmUrl = $"{BaseMeteoalarmUrl}-{{0}}";

            /// <summary>
            /// Meteoalarm Atom feed template: {0} = country feed slug. Used where the JSON feed is too large to download.
            /// </summary>
            public const string MeteoalarmAtomUrl = "https://feeds.meteoalarm.org/feeds/meteoalarm-legacy-atom-{0}";

            /// <summary>Sample request used to test the Meteoalarm endpoint.</summary>
            public const string TestMeteoalarmUrl = $"{BaseMeteoalarmUrl}-austria";

            /// <summary>
            /// GDACS event types; the MAP endpoint returns HTTP 400 when the event type parameter is omitted.
            /// EQ: Earthquake, TC: Tropical Cyclone, FL: Flood, VO: Volcano, DR: Drought, WF: Wildfire.
            /// </summary>
            private const string GdacsEventTypes = "EQ;TC;FL;VO;DR;WF";

            /// <summary>The GDACS base URL</summary>
            private const string GdacsBaseUrl = $"https://www.gdacs.org/gdacsapi/api/events/geteventlist/MAP?eventtype={GdacsEventTypes}";

            /// <summary>GDACS template: {0} = latitude, {1} = longitude.</summary>
            public const string GdacsUrl = $"{GdacsBaseUrl}&lat={{0}}&lon={{1}}";

            /// <summary>The test GDACS URL</summary>
            public const string TestGdacsUrl = $"{GdacsBaseUrl}&lat=38.907192&lon=-77.036873";
            
            /// <summary>Environment Canada GeoMet WFS Current-Alerts layer (GeoJSON FeatureCollection).</summary>
            public const string EnvironmentCanadaUrl = 
                "https://geo.weather.gc.ca/geomet?service=WFS&version=2.0.0&request=GetFeature&typeNames=Current-Alerts&outputFormat=application/json";

            /// <summary>Parameterless request used to test the Environment Canada endpoint.</summary>
            public const string TestEnvironmentCanadaUrl = EnvironmentCanadaUrl;

            /// <summary>BOM anonymous FTP product directory; current warnings are the "*.cap.xml" files.</summary>
            public const string BomAlertsUrl = "ftp://ftp.bom.gov.au/anon/gen/fwo/";

            /// <summary>BOM anonymous FTP directory of the zipped warning area boundaries.</summary>
            public const string BomBoundariesUrl = "ftp://ftp.bom.gov.au/anon/home/adfd/spatial/";

            /// <summary>The base EMSC URL</summary>
            private const string BaseEmscUrl = "https://www.seismicportal.eu/fdsnws/event/1/query?format=json";

            /// <summary>EMSC template: {0} = latitude, {1} = longitude, {2} = event limit, {3} = max radius (degrees).</summary>
            public const string EmscUrl = $"{BaseEmscUrl}&limit={{2}}&latitude={{0}}&longitude={{1}}&maxradius={{3}}";

            /// <summary>Sample request used to test the EMSC endpoint.</summary>
            public const string TestEmscUrl = $"{BaseEmscUrl}&limit=100&latitude=38.907192&longitude=-77.036873&maxradius=0.45";

            /// <summary>DWD GeoServer layer of warnings per municipality.</summary>
            private const string BaseDwdUrl =
                "https://maps.dwd.de/geoserver/dwd/ows?service=WFS&version=2.0.0&request=GetFeature&typeNames=dwd:Warnungen_Gemeinden" +
                "&outputFormat=application/json&propertyName=IDENTIFIER,AREADESC,NAME,WARNCELLID,EVENT,HEADLINE,DESCRIPTION,INSTRUCTION,SEVERITY,STATUS,MSGTYPE,ONSET,EXPIRES,SENT";

            /// <summary>DWD template for the warnings in effect at a point: {0} = latitude, {1} = longitude.</summary>
            public const string DwdAlertsUrl = $"{BaseDwdUrl}&CQL_FILTER=CONTAINS(THE_GEOM,POINT({{0}}%20{{1}}))";

            /// <summary>Sample request used to test the DWD alerts endpoint.</summary>
            public const string TestDwdAlertsUrl = $"{BaseDwdUrl}&CQL_FILTER=CONTAINS(THE_GEOM,POINT(52.52%2013.405))";

            /// <summary>DWD template for the current warning texts in another language: {0} = EN, ES or FR.</summary>
            public const string DwdAlertTextsUrl =
                "https://opendata.dwd.de/weather/alerts/cap/COMMUNEUNION_CELLS_STAT/Z_CAP_C_EDZW_LATEST_PVW_STATUS_PREMIUMCELLS_COMMUNEUNION_{0}.zip";
        }

        /// <summary>
        /// National Weather Service (US) observation API.
        /// </summary>
        public static class NwsObservation
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://api.weather.gov";

            /// <summary>Points template: {0} = latitude, {1} = longitude.</summary>
            public const string PointsUrl = BaseUrl + "/points/{0},{1}";

            /// <summary>Latest station observation template: {0} = station identifier.</summary>
            public const string StationObservationUrl = BaseUrl + "/stations/{0}/observations/latest";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestNwsObservationUrl = "https://api.weather.gov/points/38.907192,-77.036873";
        }

        /// <summary>
        /// Aviation Weather Center METAR API.
        /// </summary>
        public static class MetarObservation
        {
            private const string BaseUrl = "https://aviationweather.gov/api/data/metar";

            /// <summary>
            /// METAR template: {0}-{3} = bounding box coordinates (minLat, minLon, maxLat, maxLon).
            /// Fixed precision is required: the API rejects round-trip doubles such as 138.75029999999998.
            /// </summary>
            public const string ServiceUrl = $"{BaseUrl}?bbox={{0:F4}},{{1:F4}},{{2:F4}},{{3:F4}}&format=json";

            /// <summary>Sample request used to test the endpoint.</summary>
            public const string TestMetarObservationUrl = $"{BaseUrl}?ids=KJFK&format=json";
        }

        /// <summary>
        /// Environment and Climate Change Canada (ECCC) SWOB observation API (MSC GeoMet OGC API).
        /// </summary>
        public static class EcccObservation
        {
            private const string BaseUrl = "https://api.weather.gc.ca/collections/swob-realtime";

            /// <summary>Only the properties that are mapped, to keep responses small.</summary>
            private const string Properties =
                "msc_id-value,icao_stn_id-value,tc_id-value,stn_nam-value,obs_date_tm," +
                "air_temp,air_temp-qa,dwpt_temp,dwpt_temp-qa,rel_hum,rel_hum-qa,mslp,mslp-qa,vis,vis-qa,tot_cld_amt," +
                "cld_amt_code_1,cld_amt_code_2,cld_amt_code_3,cld_amt_code_4,cld_amt_code_5,prsnt_wx_1,prsnt_wx_2," +
                "avg_wnd_spd_10m_pst10mts,avg_wnd_dir_10m_pst10mts,avg_wnd_spd_10m_pst2mts,avg_wnd_dir_10m_pst2mts," +
                "avg_wnd_spd_10m_pst1mt,avg_wnd_spd_10m_pst1mt-qa,avg_wnd_dir_10m_pst1mt,avg_wnd_dir_10m_pst1mt-qa," +
                "max_wnd_gst_spd_10m_pst10mts,max_wnd_spd_10m_pst10mts," +
                "pcpn_amt_pst1hr,rnfl_amt_pst1hr,pcpn_amt_pst3hrs,pcpn_amt_pst6hrs";

            /// <summary>
            /// SWOB items template: {0}-{3} = bounding box (minLon, minLat, maxLon, maxLat),
            /// {4} = earliest observation time (ISO-8601 UTC). Newest records are returned first.
            /// </summary>
            public const string ServiceUrl =
                $"{BaseUrl}/items?f=json&bbox={{0:F4}},{{1:F4}},{{2:F4}},{{3:F4}}&datetime={{4}}/..&sortby=-obs_date_tm&limit=500&properties={Properties}";

            /// <summary>Collection metadata request used to test the endpoint.</summary>
            public const string TestEcccObservationUrl = $"{BaseUrl}?f=json";
        }

        /// <summary>
        /// Deutscher Wetterdienst (DWD) observation open data.
        /// </summary>
        public static class DwdObservation
        {
            /// <summary>The point-of-interest reports directory; station files are named "{stationId}-BEOB.csv".</summary>
            public const string ServiceUrl = "https://opendata.dwd.de/weather/weather_reports/poi/";

            /// <summary>Parameterless request used to test the endpoint.</summary>
            public const string TestDwdObservationUrl = ServiceUrl;
        }

        /// <summary>
        /// Japan Meteorological Agency (JMA) AMeDAS observation API.
        /// </summary>
        public static class JmaObservation
        {
            /// <summary>The base endpoint.</summary>
            private const string BaseUrl = "https://www.jma.go.jp/bosai/amedas";

            /// <summary>Parameterless request used to test the endpoint.</summary>
            public const string TestJmaObservationUrl = BaseUrl;

            /// <summary>Latest snapshot timestamp.</summary>
            public const string LatestTimeUrl = $"{BaseUrl}/data/latest_time.txt";

            /// <summary>Station table.</summary>
            public const string StationTableUrl = $"{BaseUrl}/const/amedastable.json";

            /// <summary>Map snapshot template: {0} = timestamp (yyyyMMddHHmmss).</summary>
            public const string MapDataUrl = $"{BaseUrl}/data/map/{{0}}.json";
        }
    }
}
