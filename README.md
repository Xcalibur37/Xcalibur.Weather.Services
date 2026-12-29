# Xcalibur.Weather.Services

[![.NET 11 | 10](https://img.shields.io/badge/.NET-11.0%20%7C%2010.0-blue.svg)](https://dotnet.microsoft.com/)
[![NuGet](https://img.shields.io/nuget/v/Xcalibur.Weather.Services.svg)](https://www.nuget.org/packages/Xcalibur.Weather.Services/)
[![License](https://img.shields.io/badge/License-Apache%202.0-blue.svg)](LICENSE-2.0.txt)

A comprehensive .NET library providing HTTP client services for weather-related APIs. Seamless integration with multiple weather data providers including Open-Meteo, Geocodio, IpGeolocation.io, Atmospore, SunriseSunset.io, and OpenStreetMap for weather forecasting, geocoding, air quality monitoring, pollen insights, multi-source weather alerts, and astronomical data.

**Created by**: Joshua Arzt | **Company**: Xcalibur Systems, LLC.

## Purpose

**Xcalibur.Weather.Services** is designed to:

- Provide production-ready HTTP client services for multiple weather, geocoding, astronomy, pollen, and alert APIs
- Enable seamless integration with Open-Meteo, Geocodio, IpGeolocation.io, Atmospore, SunriseSunset.io, OpenStreetMap, and multi-source weather alert providers
- Deliver async/await patterns with cancellation token support for responsive applications
- Offer strongly-typed responses using Xcalibur.Weather.Models
- Support both API-key and no-key service providers for flexible deployment scenarios
- Centralize API communication logic with built-in error handling and logging

## Latest Updates

- **Package version**: `1.1.11`
- **Models package dependency**: `1.1.11`
- **Target frameworks**: .NET 11.0 and .NET 10.0
- **Latest release**: More precise weather alerts by location for BOM, DWD, Meteoalarm, and NWS, plus reverse geocoding with `OpenStreetMapService.ReverseAsync`; see [Version History](#-version-history) for behavior changes
- Updated `Xcalibur.Weather.Models` for improved weather alert classification, with fewer alerts falling under `Other`
- Reorganized the services into `Astronomy`, `Base`, `Location`, `Pollen`, and `Weather` folders, added a shared `ApiServiceBase` and centralized `ServiceUrls`, added multi-station observation selection with gap filling, and added a .NET 11 target
- Migrated WeatherAlertService to current Meteoalarm and Environment Canada GeoMet alert APIs; refreshed alert models, examples, and regression coverage
- Added `AtmosporeService` for pollen forecast data from Atmospore API
- Added `WeatherAlertService` for multi-provider weather alerts (Meteoalarm, NWS, GDACS, Environment Canada, BOM Australia, EMSC, DWD)
- Added `WeatherObservationService` orchestration with regional providers and METAR fallback
- Added observation providers for NWS, ECCC, DWD, JMA, BOM fallback, Met Office fallback, Météo-France fallback, and global METAR
- Added source-generated NWS observation JSON handling for Native AOT compatibility
- Added source-generated METAR observation JSON handling for Native AOT compatibility
- Added METAR visibility handling for numeric, string, and null `visib` payloads
- Optimized METAR widening-search logic and replaced magic numbers with named constants
- **All 529 unit tests passing** with comprehensive coverage across all services

## 📋 Table of Contents

- [Purpose](#purpose)
- [Latest Updates](#latest-updates)
- [Features](#-features)
- [Technology](#-technology)
- [Use Cases](#-use-cases)
- [Installation](#-installation)
- [Services](#-services)
  - [OpenMeteoService](#openmeteoservice)
  - [GeocodioService](#geocodioservice)
  - [IpGeoService](#ipgeoservice)
  - [AtmosporeService](#atmosporeservice)
  - [WeatherAlertService](#weatheralertservice)
  - [WeatherObservationService](#weatherobservationservice)
  - [SunriseSunsetService](#sunrisesunsetservice)
  - [OpenStreetMapService](#openstreetmapservice)
- [Usage](#-usage)
  - [Basic Setup](#basic-setup)
  - [OpenMeteo Examples](#openmeteo-examples)
  - [Geocodio Examples](#geocodio-examples)
  - [IpGeo Examples](#ipgeo-examples)
  - [Atmospore Examples](#atmospore-examples)
  - [WeatherAlert Examples](#weatheralert-examples)
  - [Weather Observation Examples](#weather-observation-examples)
  - [SunriseSunset Examples](#sunrisesunset-examples)
  - [OpenStreetMap Examples](#openstreetmap-examples)
- [API Endpoints](#-api-endpoints)
- [Dependencies](#-dependencies)
- [Testing](#-testing)
- [API Key Management](#-api-key-management)
- [Best Practices](#-best-practices)
- [Advanced Configuration](#-advanced-configuration)
- [Project Structure](#-project-structure)
- [Version History](#-version-history)
- [License](#-license)
- [Related Projects](#-related-projects)
- [Contributing](#-contributing)

## ✨ Features

- **Multiple Weather Providers**: Integrated support for Open-Meteo, Geocodio, IpGeolocation.io, Atmospore, SunriseSunset.io, and OpenStreetMap APIs
- **Multi-Source Weather Alerts**: Aggregated weather alerts from Meteoalarm, NWS, GDACS, Environment Canada, BOM Australia, EMSC, and DWD
- **Comprehensive Weather Data**: Access current weather, forecasts, air quality, pollen forecasts, weather alerts, geocoding, and astronomical data
- **Modern .NET**: Multi-targets .NET 11 and .NET 10 with the latest .NET features and best practices
- **Async/Await**: Full asynchronous API support with cancellation tokens
- **Logging Support**: Built-in logging using Microsoft.Extensions.Logging
- **AOT-Ready**: Source-generated JSON contexts for Native AOT compilation support
- **Error Handling**: Robust error handling with detailed logging
- **Streaming Deserialization**: Efficient memory usage with streaming JSON deserialization
- **Type-Safe**: Strongly-typed responses using Xcalibur.Weather.Models
- **Flexible Provider Coverage**: Includes both API key and no-key providers for geocoding, pollen, and astronomy data

## 🔧 Technology

- **Target Frameworks**: .NET 11.0 and .NET 10.0
- **Current Package Version**: 1.1.11
- **Dependencies**:
  - Microsoft.Extensions.Hosting (v11.0.1) - For logging and dependency injection abstractions
  - Xcalibur.Weather.Models (v1.1.11) - Shared models and DTOs
- **Features**:
  - Implicit usings enabled
  - Nullable reference types enabled
  - Async/await throughout with CancellationToken support
  - Native AOT compilation support via source-generated JSON contexts
  - Streaming JSON deserialization for efficient memory usage
  - Built-in retry logic and error handling
  - Comprehensive logging via Microsoft.Extensions.Logging
  - NuGet package generation on Release build

## 💡 Use Cases

This library is ideal for:

- **Weather Applications**: Mobile and desktop apps requiring current conditions, forecasts, and air quality data
- **Smart Home Systems**: IoT devices and home automation requiring weather-based triggers
- **Agricultural Solutions**: Farm management systems needing weather, pollen, and environmental data
- **Travel & Navigation Apps**: Applications requiring location-based weather and alerts
- **Health & Wellness Apps**: Allergy tracking with pollen forecast integration
- **Emergency Management**: Systems aggregating multi-source weather alerts and disaster notifications
- **Environmental Monitoring**: Air quality dashboards and pollution tracking systems
- **Astronomy Applications**: Sunrise/sunset tracking, moon phase, and astronomical event planning
- **Geocoding Services**: Address validation, coordinate lookup, and location-based features
- **Web APIs & Microservices**: Backend services needing weather data aggregation from multiple providers

## 📦 Installation

Install via NuGet Package Manager:

```bash
dotnet add package Xcalibur.Weather.Services
```

Or via Package Manager Console:

```powershell
Install-Package Xcalibur.Weather.Services
```

Or add to your project file:

```xml
<PackageReference Include="Xcalibur.Weather.Services" Version="1.1.11" />
```

## 🌦️ Services

### OpenMeteoService

The `OpenMeteoService` provides access to Open-Meteo weather APIs, offering comprehensive weather data without requiring an API key.

**Key Features:**
- Current weather conditions
- Current air quality index (AQI)
- Hourly forecasts with configurable `forecastDays` and `pastDays`
- Multi-day daily forecasts
- Historical weather data and configurable historic retrieval
- Hourly air quality forecasts

**Supported Data Points:**
- Temperature (current, apparent, min/max)
- Humidity and dew point
- Precipitation (rain, showers, snowfall)
- Wind (speed, direction, gusts)
- Atmospheric pressure
- Cloud cover and visibility
- Weather codes
- Air quality metrics (PM2.5, PM10, CO, NO2, SO2, O3, etc.)
- Pollen levels (alder, birch, grass, mugwort, olive, ragweed)
- UV index
- Sunrise/sunset and daylight duration

### GeocodioService

The `GeocodioService` provides geocoding capabilities to convert addresses into geographic coordinates.

**Key Features:**
- Forward geocoding (address to coordinates)
- Country-specific searches
- API key validation
- Detailed location results with accuracy information

### IpGeoService

The `IpGeoService` provides astronomical data for specific geographic locations.

**Key Features:**
- Sunrise and sunset times
- Moonrise and moonset times
- Moon phase information
- API key validation

### AtmosporeService

The `AtmosporeService` provides pollen forecast data from the Atmospore API (pollenapi.com) and requires an API key.

**Key Features:**
- Multi-day pollen forecast lookup by coordinates
- Overall pollen risk assessment
- Detailed species-level pollen data with risk levels
- Display names and values for individual pollen species
- Date-specific or current date forecasts
- API key validation

### WeatherAlertService

The `WeatherAlertService` aggregates weather alerts from multiple international sources without requiring an API key.

**Key Features:**
- **Meteoalarm**: European weather alerts by country name or ISO code, optionally limited to place names and the areas around given coordinates
- **NWS** (National Weather Service): US weather alerts by coordinates, optionally including the rest of the county
- **GDACS** (Global Disaster Alert and Coordination System): Global disaster alerts
- **Environment Canada**: Canadian weather warnings from the GeoMet `Current-Alerts` layer
- **BOM Australia**: Australian weather warnings from BOM's public FTP products, limited to the districts covering a point when coordinates are given
- **EMSC** (European-Mediterranean Seismological Centre): Earthquake alerts by coordinates and radius
- **DWD** (Deutscher Wetterdienst): German weather warnings and advance notices at the exact point, with German, English, Spanish, or French texts
- Automatic User-Agent header management for provider compatibility

### WeatherObservationService

The `WeatherObservationService` provides centralized nearest-observation lookup based on latitude and longitude, automatically selecting the appropriate regional service and falling back to METAR where needed.

**Key Features:**
- Region-aware observation routing from coordinates
- Unified `WeatherObservation` response model
- Regional providers for United States, Canada, Germany, Japan, UK, France, Australia, and global fallback
- Automatic METAR fallback when regional data is unavailable
- Local timestamp normalization based on station longitude
- Support for retrieving a single nearest observation or a list wrapper for future multi-station expansion

### SunriseSunsetService

The `SunriseSunsetService` provides sunrise and sunset data from SunriseSunset.io without requiring an API key.

**Key Features:**
- Sunrise and sunset times
- Solar noon and day length data
- No API key required
- Lightweight astronomy lookups by coordinates

### OpenStreetMapService

The `OpenStreetMapService` provides geocoding through OpenStreetMap Nominatim.

**Key Features:**
- Forward geocoding (address to coordinates)
- Reverse geocoding (coordinates to a city-level address), in the local language by default
- Address details in results
- Country-filtered searches
- No API key required
- Built-in default `User-Agent` support for Nominatim requests

## 🚀 Usage

### Basic Setup

```csharp
using Microsoft.Extensions.Logging;
using Xcalibur.Weather.Services;

var httpClient = new HttpClient();
var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());

var openMeteoService = new OpenMeteoService(httpClient, loggerFactory.CreateLogger<OpenMeteoService>());
var geocodioService = new GeocodioService(httpClient, "YOUR_GEOCODIO_API_KEY", loggerFactory.CreateLogger<GeocodioService>());
var ipGeoService = new IpGeoService(httpClient, "YOUR_IPGEO_API_KEY", loggerFactory.CreateLogger<IpGeoService>());
var atmosporeService = new AtmosporeService(httpClient, "YOUR_ATMOSPORE_API_KEY", loggerFactory.CreateLogger<AtmosporeService>());
var weatherAlertService = new WeatherAlertService(httpClient, loggerFactory.CreateLogger<WeatherAlertService>());
var sunriseSunsetService = new SunriseSunsetService(httpClient, loggerFactory.CreateLogger<SunriseSunsetService>());
var openStreetMapService = new OpenStreetMapService(httpClient, loggerFactory.CreateLogger<OpenStreetMapService>());
```

### OpenMeteo Examples

#### Get Current Weather

```csharp
var currentWeather = await openMeteoService.GetCurrentWeatherAsync("40.7128", "-74.0060", cancellationToken: CancellationToken.None);

if (currentWeather?.Current != null)
{
    Console.WriteLine($"Temperature: {currentWeather.Current.Temperature}°C");
    Console.WriteLine($"Humidity: {currentWeather.Current.RelativeHumidity}%");
    Console.WriteLine($"Wind Speed: {currentWeather.Current.WindSpeed} km/h");
}
```

#### Get Current Air Quality

```csharp
var airQuality = await openMeteoService.GetCurrentAirQualityAsync("40.7128", "-74.0060");

if (airQuality?.Current != null)
{
    Console.WriteLine($"US AQI: {airQuality.Current.UsAqi}");
    Console.WriteLine($"PM2.5: {airQuality.Current.Pm2_5}");
    Console.WriteLine($"PM10: {airQuality.Current.Pm10}");
}
```

#### Get Hourly Forecast

```csharp
var hourlyForecast = await openMeteoService.GetHourlyForecastAsync("40.7128", "-74.0060", 2, 0, cancellationToken: CancellationToken.None);

if (hourlyForecast?.Hourly != null)
{
    for (int i = 0; i < hourlyForecast.Hourly.Time.Length; i++)
    {
        Console.WriteLine($"{hourlyForecast.Hourly.Time[i]}: {hourlyForecast.Hourly.Temperature2m[i]}°C");
    }
}
```

#### Get Daily Forecast

```csharp
// Get 7-day forecast
var dailyForecast = await openMeteoService.GetDailyForecastAsync("40.7128", "-74.0060", 7, 0, cancellationToken: CancellationToken.None);

if (dailyForecast?.Daily != null)
{
    for (int i = 0; i < dailyForecast.Daily.Time.Length; i++)
    {
        Console.WriteLine($"{dailyForecast.Daily.Time[i]}:");
        Console.WriteLine($"  High: {dailyForecast.Daily.Temperature2mMax[i]}°C");
        Console.WriteLine($"  Low: {dailyForecast.Daily.Temperature2mMin[i]}°C");
        Console.WriteLine($"  Precipitation: {dailyForecast.Daily.PrecipitationSum[i]}mm");
    }
}
```

#### Get Yesterday's Hourly Weather

```csharp
var yesterday = DateTime.UtcNow.AddDays(-1);
var historicalWeather = await openMeteoService.GetYesterdayHourlyForecastAsync(
    "40.7128", 
    "-74.0060", 
    yesterday.ToString("yyyy-MM-dd"));

if (historicalWeather?.Hourly != null)
{
    Console.WriteLine($"Yesterday's temperatures:");
    for (int i = 0; i < historicalWeather.Hourly.Time.Length; i++)
    {
        Console.WriteLine($"{historicalWeather.Hourly.Time[i]}: {historicalWeather.Hourly.Temperature2m[i]}°C");
    }
}
```

#### Get Yesterday's Daily Weather

```csharp
var yesterday = DateTime.UtcNow.AddDays(-1);
var historicalDaily = await openMeteoService.GetYesterdayDailyForecastAsync(
    "40.7128", 
    "-74.0060", 
    yesterday.ToString("yyyy-MM-dd"),
    yesterday.ToString("yyyy-MM-dd"));

if (historicalDaily?.Daily != null)
{
    Console.WriteLine($"Yesterday's daily summary:");
    Console.WriteLine($"High: {historicalDaily.Daily.Temperature2mMax?[0]}°C");
    Console.WriteLine($"Low: {historicalDaily.Daily.Temperature2mMin?[0]}°C");
    Console.WriteLine($"Precipitation: {historicalDaily.Daily.PrecipitationSum?[0]}mm");
}
```

### Geocodio Examples

#### Setup with API Key

```csharp
var geocodioService = new GeocodioService(
    httpClient, 
    "YOUR_GEOCODIO_API_KEY", 
    loggerFactory.CreateLogger<GeocodioService>());
```

#### Test API Key

```csharp
var isValid = await geocodioService.TestApiKey();
Console.WriteLine($"API Key is {(isValid ? "valid" : "invalid")}");
```

#### Geocode an Address

```csharp
var locations = await geocodioService.GetLocationsAsync(
    "1600 Pennsylvania Avenue NW, Washington, DC", 
    "US");

if (locations?.Results != null)
{
    foreach (var result in locations.Results)
    {
        Console.WriteLine($"Location: {result.FormattedAddress}");
        Console.WriteLine($"Coordinates: {result.Location.Latitude}, {result.Location.Longitude}");
        Console.WriteLine($"Accuracy: {result.Accuracy}");
    }
}
```

### IpGeo Examples

#### Setup with API Key

```csharp
var ipGeoService = new IpGeoService(
    httpClient, 
    "YOUR_IPGEO_API_KEY", 
    loggerFactory.CreateLogger<IpGeoService>());
```

#### Test API Key

```csharp
var isValid = await ipGeoService.TestApiKey();
Console.WriteLine($"API Key is {(isValid ? "valid" : "invalid")}");
```

#### Get Astronomical Data

```csharp
var sunMoonData = await ipGeoService.GetSunMoonDataAsync("40.7128", "-74.0060");

if (sunMoonData != null)
{
    Console.WriteLine($"Sunrise: {sunMoonData.Astronomy?.Sunrise}");
    Console.WriteLine($"Sunset: {sunMoonData.Astronomy?.Sunset}");
    Console.WriteLine($"Moonrise: {sunMoonData.Astronomy?.Moonrise}");
    Console.WriteLine($"Moonset: {sunMoonData.Astronomy?.Moonset}");
    Console.WriteLine($"Moon Phase: {sunMoonData.Astronomy?.MoonPhase}");
}
```

### Atmospore Examples

#### Setup with API Key

```csharp
var atmosporeService = new AtmosporeService(
    httpClient,
    "YOUR_ATMOSPORE_API_KEY",
    loggerFactory.CreateLogger<AtmosporeService>());
```

#### Test API Key

```csharp
var isValid = await atmosporeService.TestApiKey();
Console.WriteLine($"API Key is {(isValid ? "valid" : "invalid")}");
```

#### Get Pollen Forecast for Today

```csharp
var pollenForecast = await atmosporeService.GetPollenForecastAsync(
    "39.4300996", 
    "-77.804161", 
    null, // null = today's date
    1);   // 1 day forecast

if (pollenForecast?.Data != null && pollenForecast.Data.Count > 0)
{
    var daily = pollenForecast.Data[0];
    Console.WriteLine($"Date: {daily.Date}");
    Console.WriteLine($"Overall Risk: {daily.OverallRisk}");

    if (daily.Species != null)
    {
        foreach (var species in daily.Species)
        {
            Console.WriteLine($"{species.DisplayName}: {species.RiskLevel} (Value: {species.Value})");
        }
    }
}
```

#### Get Multi-Day Pollen Forecast

```csharp
var multiDayForecast = await atmosporeService.GetPollenForecastAsync(
    "39.4300996", 
    "-77.804161", 
    "2026-05-27", // specific date
    3);           // 3 days

if (multiDayForecast?.Data != null)
{
    Console.WriteLine($"Location: {multiDayForecast.Meta?.Location?.Lat}, {multiDayForecast.Meta?.Location?.Lon}");

    foreach (var day in multiDayForecast.Data)
    {
        Console.WriteLine($"\n{day.Date}: Overall Risk = {day.OverallRisk}");
    }
}
```

### WeatherAlert Examples

#### Setup

```csharp
var weatherAlertService = new WeatherAlertService(
    httpClient,
    loggerFactory.CreateLogger<WeatherAlertService>());
```

#### Get Meteoalarm Alerts (European)

```csharp
var meteoalarmAlerts = await weatherAlertService.GetMeteoalarmAlertsAsync(
    "france");

if (meteoalarmAlerts?.Warnings != null)
{
    Console.WriteLine($"Found {meteoalarmAlerts.Warnings.Count} Meteoalarm alerts");
}

// Only the warnings for a place; the location also matches areas by outline, but only together with area names.
// ISO country codes also work.
if (WeatherAlertService.IsMeteoalarmCountrySupported("AT"))
{
    var viennaAlerts = await weatherAlertService.GetMeteoalarmAlertsAsync(
        "AT",
        areaNames: ["Wien"],
        location: (48.2082, 16.3738));
}
```

#### Get NWS Alerts (US)

```csharp
var nwsAlerts = await weatherAlertService.GetNwsAlertsAsync(
    "40.7128",  // NYC latitude
    "-74.0060"); // NYC longitude

if (nwsAlerts?.Features != null)
{
    foreach (var feature in nwsAlerts.Features)
    {
        Console.WriteLine($"Event: {feature.Properties?.Event}");
        Console.WriteLine($"Severity: {feature.Properties?.Severity}");
    }
}

// Also include alerts elsewhere in the county and forecast zone
var countyAlerts = await weatherAlertService.GetNwsAlertsWithCountyAsync("40.7128", "-74.0060");
var elsewhere = countyAlerts?.Features?.Where(f => f.IsElsewhereInCounty);
```

#### Get DWD Alerts (Germany)

```csharp
var dwdAlerts = await weatherAlertService.GetDwdAlertsAsync("52.5200", "13.4050");

foreach (var warning in dwdAlerts?.Warnings?.Values.SelectMany(w => w) ?? [])
{
    Console.WriteLine($"{warning.RegionName}: {warning.Headline}");
}
```

#### Get Environment Canada Alerts

```csharp
var canadaAlerts = await weatherAlertService.GetEnvironmentCanadaAlertsAsync();

if (canadaAlerts?.Features != null)
{
    foreach (var feature in canadaAlerts.Features)
    {
        Console.WriteLine($"Title: {feature.Properties?.AlertNameEn}");
        Console.WriteLine($"Province: {feature.Properties?.ProvinceCode}");
    }
}
```

#### Get BOM Australia Alerts

```csharp
var bomAlerts = await weatherAlertService.GetBomAlertsAsync();

if (bomAlerts?.Data != null)
{
    foreach (var warning in bomAlerts.Data.Where(w => w.State == "NSW"))
    {
        Console.WriteLine($"Warning: {warning.Title}");
    }
}

// Only the warnings covering a location
var localAlerts = await weatherAlertService.GetBomAlertsAsync(latitude: "-33.8688", longitude: "151.2093");
```

District filtering uses BOM's area boundaries, which are downloaded from BOM on first use and cached for 30 days in `Xcalibur.Weather/BomBoundaries` under the local application data folder (`%LOCALAPPDATA%` on Windows, `~/.local/share` on Linux, `~/Library/Application Support` on macOS), or under the temporary folder if that is not writable. They are not shipped with the library because BOM's [copyright terms](http://www.bom.gov.au/other/copyright.shtml) restrict redistribution and commercial use. Warnings that need a boundary file are left out until it is downloaded; `BomBoundaryCache.LateDownloadCompleted` is raised when a slow download finishes, so they can be fetched again. Partial files left by an interrupted download are deleted when the cache is first loaded.

### Weather Observation Examples

#### Setup

```csharp
using Xcalibur.Weather.Services.Observation;

var metarService = new MetarObservationService(httpClient, loggerFactory.CreateLogger<MetarObservationService>());
var weatherObservationService = new WeatherObservationService(
    loggerFactory.CreateLogger<WeatherObservationService>(),
    new NwsObservationService(httpClient, loggerFactory.CreateLogger<NwsObservationService>()),
    new EcccObservationService(httpClient, loggerFactory.CreateLogger<EcccObservationService>()),
    new MetOfficeObservationService(httpClient, loggerFactory.CreateLogger<MetOfficeObservationService>(), metarService),
    new DwdObservationService(httpClient, loggerFactory.CreateLogger<DwdObservationService>(), metarService),
    new MeteoFranceObservationService(httpClient, loggerFactory.CreateLogger<MeteoFranceObservationService>(), metarService),
    new JmaObservationService(httpClient, loggerFactory.CreateLogger<JmaObservationService>(), metarService),
    new BomObservationService(httpClient, loggerFactory.CreateLogger<BomObservationService>(), metarService),
    metarService);
```

#### Get Nearest Observation

```csharp
var observation = await weatherObservationService.GetObservationAsync(39.4300996, -77.804161);

if (observation != null)
{
    Console.WriteLine($"Station: {observation.StationId} - {observation.StationName}");
    Console.WriteLine($"Region: {observation.Region}");
    Console.WriteLine($"Source: {observation.Source}");
    Console.WriteLine($"Temperature: {observation.TemperatureCelsius}°C");
}
```

#### Get Earthquake Alerts (EMSC)

```csharp
var earthquakeAlerts = await weatherAlertService.GetEmscAlertsAsync(
    "35.6762",  // Tokyo latitude
    "139.6503", // Tokyo longitude
    500);       // 500 km radius

if (earthquakeAlerts?.Features != null)
{
    foreach (var earthquake in earthquakeAlerts.Features)
    {
        Console.WriteLine($"Magnitude: {earthquake.Properties?.Mag}");
        Console.WriteLine($"Location: {earthquake.Properties?.Flynn_region}");
        Console.WriteLine($"Time: {earthquake.Properties?.Time}");
    }
}
```

### SunriseSunset Examples

#### Setup

```csharp
var sunriseSunsetService = new SunriseSunsetService(
    httpClient,
    loggerFactory.CreateLogger<SunriseSunsetService>());
```

#### Get Sunrise and Sunset Data

```csharp
var astronomy = await sunriseSunsetService.GetSunriseSunsetAsync("40.7128", "-74.0060");

if (astronomy?.Results != null)
{
    Console.WriteLine($"Sunrise: {astronomy.Results.Sunrise}");
    Console.WriteLine($"Sunset: {astronomy.Results.Sunset}");
    Console.WriteLine($"Day Length: {astronomy.Results.DayLength}");
    Console.WriteLine($"Solar Noon: {astronomy.Results.SolarNoon}");
}
```

### OpenStreetMap Examples

#### Setup

```csharp
var openStreetMapService = new OpenStreetMapService(
    httpClient,
    loggerFactory.CreateLogger<OpenStreetMapService>());
```

#### Search for Locations

```csharp
var locations = await openStreetMapService.GetAsync(
    "1600 Pennsylvania Avenue NW, Washington, DC",
    "en-US",
    "us");

if (locations != null)
{
    foreach (var location in locations)
    {
        Console.WriteLine($"Display Name: {location.DisplayName}");
        Console.WriteLine($"Coordinates: {location.Lat}, {location.Lon}");
    }
}
```

#### Find the Address at Coordinates

```csharp
// Names are in the local language unless a language code is given
var place = await openStreetMapService.ReverseAsync(48.1371, 11.5754, "en");

Console.WriteLine($"{place?.Address?.City}, {place?.Address?.State}");
```

## 🌐 API Endpoints

### Open-Meteo
- **Current Weather**: `https://api.open-meteo.com/v1/forecast`
- **Air Quality**: `https://air-quality-api.open-meteo.com/v1/air-quality`
- **Historical**: `https://archive-api.open-meteo.com/v1/archive`
- **API Key**: Not required (free and open)
- **Documentation**: [Open-Meteo API Docs](https://open-meteo.com/en/docs)

### Geocodio
- **Base URL**: `https://api.geocod.io/v1.9/geocode`
- **API Key**: Required
- **Sign Up**: [Geocodio](https://www.geocod.io/)
- **Documentation**: [Geocodio API Docs](https://www.geocod.io/docs/)

### IpGeolocation.io
- **Base URL**: `https://api.ipgeolocation.io/v2/astronomy`
- **API Key**: Required
- **Sign Up**: [IpGeolocation.io](https://ipgeolocation.io/)
- **Documentation**: [IpGeo API Docs](https://ipgeolocation.io/documentation/astronomy-api.html)

### Atmospore API
- **Base URL**: `https://pollenapi.com/v1/pollen`
- **API Key**: Required (via `x-api-key` header)
- **Sign Up**: [Atmospore](https://pollenapi.com/)
- **Documentation**: [Atmospore API Docs](https://pollenapi.com/docs)

### Weather Alert Sources
- **Meteoalarm**: `https://feeds.meteoalarm.org/api/v1/warnings/feeds-{countryName}` (European country feed alerts; the Netherlands uses the much smaller `https://feeds.meteoalarm.org/feeds/meteoalarm-legacy-atom-netherlands` Atom feed with CAP details)
- **NWS**: `https://api.weather.gov/alerts/active` (US National Weather Service, by point or by county and forecast zone)
- **GDACS**: `https://www.gdacs.org/gdacsapi/api/events/geteventlist/MAP` (Global disasters)
- **Environment Canada**: `https://geo.weather.gc.ca/geomet?service=WFS&version=2.0.0&request=GetFeature&typeNames=Current-Alerts&outputFormat=application/json` (Canadian GeoMet alerts)
- **BOM**: `ftp://ftp.bom.gov.au/anon/gen/fwo/` (Australian Bureau of Meteorology CAP warnings), with area boundaries from `ftp://ftp.bom.gov.au/anon/home/adfd/spatial/`
- **EMSC**: `https://www.seismicportal.eu/fdsnws/event/1/query` (European earthquake alerts from the last 24 hours)
- **DWD**: `https://maps.dwd.de/geoserver/dwd/ows` (German weather service warnings and advance notices at the requested point, from the `dwd:Warnungen_Gemeinden` layer). The layer is German only; English, Spanish, and French texts are taken from the DWD open data CAP files according to `CultureInfo.CurrentUICulture` (German keeps the layer text, other languages get English)
- **API Key**: Not required
- **Note**: NWS requires a User-Agent header (automatically added by the service); Meteoalarm uses country feed names and matches warning areas by place name or, where the feed provides outlines, by coordinates; Environment Canada returns a national dataset that can be filtered client-side

### SunriseSunset.io
- **Base URL**: `https://api.sunrisesunset.io/json`
- **API Key**: Not required
- **Documentation**: [SunriseSunset.io Docs](https://sunrisesunset.io/api/)

### OpenStreetMap Nominatim
- **Search**: `https://nominatim.openstreetmap.org/search`
- **Reverse**: `https://nominatim.openstreetmap.org/reverse`
- **API Key**: Not required
- **Requirement**: A descriptive `User-Agent` header is required
- **Documentation**: [Nominatim Search API](https://nominatim.org/release-docs/latest/api/Search/), [Nominatim Reverse API](https://nominatim.org/release-docs/latest/api/Reverse/)

## 📚 Dependencies

- **.NET 11.0 / .NET 10.0**: Target frameworks
- **Microsoft.Extensions.Hosting** (v11.0.1): For hosting, logging, and dependency injection abstractions
- **Xcalibur.Weather.Models** (v1.1.11)

## 🧪 Testing

The project includes comprehensive unit tests in the `Xcalibur.Weather.Services.Tests` project.

Current test status: **529 passing tests** across the solution, including full deserialization, guard-clause, and constructor null-check coverage for WeatherAlertService, combined alert classification, and regression coverage for endpoint migrations and observation-service behavior.

### Running Tests

```bash
dotnet run --project Xcalibur.Weather.Services.Tests
```

All tests use:
- **xUnit v3** as the testing framework
- **FluentAssertions** for readable assertions
- **DelegatingHandlerStub** from `Xcalibur.Weather.Models.Testing` and **RichardSzalay.MockHttp** for HTTP mocking
- **FakeTimeProvider** for time-dependent observation tests
- **NullLogger** for lightweight test logging

### Test Statistics

- **Total Tests**: 529
- **Status**: ✅ All passing
- **Coverage**: Comprehensive unit tests for all services

### Current Test Coverage

**OpenMeteoServiceTests** (69 tests)
- Current weather deserialization and validation
- Current and hourly air quality data retrieval (US and EU AQI metrics)
- Hourly air quality forecasts with configurable time ranges
- Hourly and daily forecast operations
- Historical weather data (yesterday)
- Model selection for different geographic regions
- Error handling for non-success HTTP responses
- Invalid JSON response handling

**GeocodioServiceTests** (5 tests)
- API key validation (valid, invalid, forbidden)
- Address-to-coordinate geocoding
- Error handling for bad requests
- Invalid JSON response handling

**IpGeoServiceTests** (5 tests)
- API key validation (valid, unauthorized)
- Astronomical data retrieval (sun/moon)
- Error handling for non-success responses
- Invalid JSON response handling

**AtmosporeServiceTests** (10 tests)
- API key validation (OK, unauthorized, forbidden)
- Pollen forecast data deserialization
- URL generation with explicit and null dates
- API key header verification, and that the key is not in the URL
- Request parameter validation
- Error handling for bad requests
- Invalid JSON response handling

**WeatherAlertServiceTests** (68 tests)
- URL construction for Meteoalarm, NWS, GDACS, Environment Canada, and EMSC
- Combined alert classification of NWS and Environment Canada responses
- Meteoalarm area filtering by name and outline
- Response deserialization with realistic JSON payloads
- Guard-clause validation: unknown Meteoalarm country returns `null` without making an HTTP request
- `[Theory]` coverage for null, empty, and whitespace latitude/longitude on NWS
- Constructor `ArgumentNullException` for null `HttpClient` and null `ILogger`
- Non-success HTTP status handling for all HTTP providers
- User-Agent header preservation

**WeatherAlertServiceBomTests** (11 tests)
- State product selection, CAP parsing, and download failures
- Meteoalarm country support by name and ISO code

**WeatherAlertServiceBomDistrictTests** (12 tests)
- District, marine zone, and neighbouring state filtering
- Boundary download, caching, refresh, and cleanup

**WeatherAlertServiceCountyTests** (5 tests)
- NWS county and forecast zone alerts, coverage, and partial failures

**WeatherAlertServiceDwdTests** (13 tests)
- Point queries, advance notices, translated texts, and invalid input

**WeatherAlertServiceMeteoalarmAtomTests** (3 tests)
- Netherlands Atom feed with CAP details

**ObservationServicesTests** (33 tests)
- Region resolution by latitude/longitude
- METAR nearest observation selection, widening search behavior, and numeric `visib` regression coverage
- Direct NWS observation deserialization and NWS-backed nearest observation routing
- METAR non-success, empty-result, and null-visibility handling
- NWS points, stations, and observation endpoint failure handling
- Regional fallback to METAR when provider requests fail
- Station-local timestamp normalization

**Observations/** (241 tests)
- DWD, ECCC, JMA, NWS, and METAR fallback observation services
- `WeatherObservationService` routing and fallback
- Station selection and gap filling, and parsing helpers

**GeoHelperMeteorologyUnitTests** (13 tests)
- Meteorological calculations in `GeoHelper`

**TimeZoneHelperTests** (13 tests)
- Time zone conversions, including null dates and time zones

**SunriseSunsetServiceTests** (4 tests)
- Sunrise, sunset, and other sun and moon data deserialization
- Error handling for non-success responses
- Invalid JSON response handling

**OpenStreetMapServiceTests** (8 tests)
- Location search and geocoding
- Reverse geocoding URL, language, and address deserialization
- Error handling for bad requests
- Invalid JSON response handling

**ErrorHandlingTests** (16 tests)
- Comprehensive HTTP exception handling across all services
- Network error resilience validation
- Timeout and cancellation behavior
- Service-level error recovery verification

## 🏗️ Project Structure

```
Xcalibur.Weather.Services/
├── Astronomy/
│   ├── IpGeoService.cs
│   └── SunriseSunsetService.cs
├── Base/
│   └── ApiServiceBase.cs
├── Location/
│   ├── GeocodioService.cs
│   └── OpenStreetMapService.cs
├── Pollen/
│   └── AtmosporeService.cs
├── Weather/
│   ├── Bom/
│   │   ├── BomAreaFilter.cs
│   │   ├── BomBoundaryCache.cs
│   │   ├── BomCapParser.cs
│   │   ├── BomFtpFileSource.cs
│   │   ├── IBomBoundarySource.cs
│   │   └── IBomFileSource.cs
│   ├── Dwd/
│   │   ├── DwdAlertTexts.cs
│   │   └── DwdWfsResponse.cs
│   ├── Geo/
│   │   └── PolygonGeometry.cs
│   ├── Meteoalarm/
│   │   └── MeteoalarmXml.cs
│   ├── Observation/
│   │   ├── BomObservationService.cs
│   │   ├── DwdObservationService.cs
│   │   ├── DwdObservationService.Stations.cs
│   │   ├── EcccObservationService.cs
│   │   ├── GeoHelper.cs
│   │   ├── IObservationProvider.cs
│   │   ├── JmaObservationService.cs
│   │   ├── MetarObservationService.cs
│   │   ├── MeteoFranceObservationService.cs
│   │   ├── MetOfficeObservationService.cs
│   │   ├── NwsObservationService.cs
│   │   ├── ObservationHelper.cs
│   │   ├── ObservationQuality.cs
│   │   ├── ObservationRegionResolver.cs
│   │   ├── ObservationSelector.cs
│   │   ├── ObservationServiceBase.cs
│   │   └── WeatherObservationService.cs
│   ├── OpenMeteoService.cs
│   └── WeatherAlertService.cs
├── ServiceHelper.cs
├── ServiceUrls.cs
├── TimeService.cs
├── TimeZoneHelper.cs
└── Xcalibur.Weather.Services.csproj

Xcalibur.Weather.Services.Tests/
├── Observations/
│   ├── DwdObservationServiceUnitTests.cs
│   ├── EcccObservationServiceUnitTests.cs
│   ├── JmaObservationServiceUnitTests.cs
│   ├── MetarFallbackObservationServicesUnitTests.cs
│   ├── NwsObservationServiceUnitTests.cs
│   ├── ObservationParsingHelpersTests.cs
│   ├── ObservationSelectorTests.cs
│   └── WeatherObservationServiceTests.cs
├── AtmosporeServiceTests.cs
├── ErrorHandlingTests.cs
├── GeocodioServiceTests.cs
├── GeoHelperUnitTests.cs
├── IpGeoServiceTests.cs
├── OpenMeteoServiceTests.cs
├── ObservationServicesTests.cs
├── OpenStreetMapServiceTests.cs
├── SunriseSunsetServiceTests.cs
├── TimeZoneHelperTests.cs
├── WeatherAlertServiceBomDistrictTests.cs
├── WeatherAlertServiceBomTests.cs
├── WeatherAlertServiceCountyTests.cs
├── WeatherAlertServiceDwdTests.cs
├── WeatherAlertServiceMeteoalarmAtomTests.cs
├── WeatherAlertServiceTests.cs
└── Xcalibur.Weather.Services.Tests.csproj
```

## 🔧 Advanced Configuration

### Custom HttpClient Configuration

```csharp
var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(30)
};

httpClient.DefaultRequestHeaders.Add("User-Agent", "YourApp/1.0");

var service = new OpenMeteoService(httpClient, logger);
```

### Cancellation Token Support

All async methods support cancellation tokens for graceful shutdown:

```csharp
var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

try
{
    var weather = await openMeteoService.GetCurrentWeatherAsync(
        "40.7128", 
        "-74.0060", 
        cancellationToken: cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Request was cancelled");
}
```

## 📝 Best Practices

1. **Reuse HttpClient**: Create a single `HttpClient` instance and reuse it across service instances
2. **Use Dependency Injection**: Register services in your DI container for better testability
3. **Handle Nulls**: All service methods return nullable types; always check for null responses
4. **Monitor Logs**: Enable debug logging to troubleshoot API issues
5. **Respect Provider Policies**: Be mindful of rate limits and usage policies for Geocodio, IpGeo, Atmospore, SunriseSunset.io, and OpenStreetMap Nominatim
6. **Secure API Keys**: Store API keys in secure configuration (Azure Key Vault, user secrets, etc.)
7. **Set a User-Agent When Needed**: OpenStreetMap Nominatim and NWS require a meaningful `User-Agent`; services set defaults if one is not already present
8. **Route Observation Queries by Region**: Use `WeatherObservationService` to select the best regional observation provider from coordinates and fall back to METAR when necessary

## 🔐 API Key Management

### User Secrets (Development)

```bash
dotnet user-secrets init
dotnet user-secrets set "Geocodio:ApiKey" "YOUR_API_KEY"
dotnet user-secrets set "IpGeo:ApiKey" "YOUR_API_KEY"
dotnet user-secrets set "Atmospore:ApiKey" "YOUR_API_KEY"
```

### appsettings.json

```json
{
  "Geocodio": {
    "ApiKey": "YOUR_GEOCODIO_API_KEY"
  },
  "IpGeo": {
    "ApiKey": "YOUR_IPGEO_API_KEY"
  },
  "Atmospore": {
    "ApiKey": "YOUR_ATMOSPORE_API_KEY"
  }
}
```

### Environment Variables

```bash
set GEOCODIO_API_KEY=your_key_here
set IPGEO_API_KEY=your_key_here
set ATMOSPORE_API_KEY=your_key_here
```

## 📜 Version History

### v1.1.11 (Current)
- Updated `Xcalibur.Weather.Models` to **v1.1.11**
- **BOM**: Warnings now come from the CAP files on BOM's public FTP service; `GetBomAlertsAsync` accepts optional `latitude` and `longitude` to return only the warnings covering a point
- **DWD**: Warnings and advance notices are queried at the exact point, with English, Spanish, or French texts according to `CultureInfo.CurrentUICulture`
- **NWS**: Added `GetNwsAlertsWithCountyAsync`, which also returns alerts elsewhere in the county and forecast zone, flagged with `IsElsewhereInCounty`
- **Meteoalarm**: `GetMeteoalarmAlertsAsync` accepts ISO country codes and optional `location` (used together with `areaNames`) and `areaFilter` arguments, matches area names by whole words, and lists the matched area first; added `IsMeteoalarmCountrySupported`; the Netherlands uses the smaller Atom feed
- **OpenStreetMap**: Added `ReverseAsync` for reverse geocoding
- Added `IBomFileSource` and `IBomBoundarySource` as optional `WeatherAlertService` constructor arguments, to replace the BOM download or boundary cache
- **Behavior Change**: BOM alerts require outbound FTP access, and filtering by point downloads boundary files and caches them on disk
- **Behavior Change**: `GetDwdAlertsAsync` ignores `stateShort`, and returns `null` without a request for invalid coordinates
- **Behavior Change**: EMSC returns only earthquakes from the last 24 hours, and green Meteoalarm entries (no hazard) are dropped
- **Breaking Change**: Removed `ServiceUrls.WeatherAlerts.TestBomAlertsUrl`; `BomAlertsUrl` is now an FTP directory and `DwdAlertsUrl` a template
- **Breaking Change** (from Models): `MeteoalarmCapInfoResponse.Category` is now a list of strings

### v1.1.10
- Updated `Xcalibur.Weather.Models` to **v1.1.9**
- Alerts combined with `CombinedWeatherAlertInformation` are classified more precisely, with 15 new `AlertEventType` values so fewer fall under `Other`
- **Behavior Change**: Some alerts now map to a different `AlertEventType`; for example, any rain or rainfall alert maps to `Rain`, hurricane force wind to `HighWind`, extreme wind chill to `ExtremeCold`, freezing fog to `Fog`, and storm surge takes precedence over flooding
- `WmoCode` values now carry `[Description]` attributes
- Added combined alert classification tests for NWS and Environment Canada responses, and tightened the GDACS event type URL test
- Updated `FluentAssertions` (test project) to **v8.12.1**

### v1.1.9
- Added a .NET 11 target alongside .NET 10; updated `Microsoft.Extensions.Hosting` to **v11.0.1** and `Xcalibur.Weather.Models` to **v1.1.7**
- Reorganized the services into `Astronomy`, `Base`, `Location`, `Pollen`, and `Weather` folders
- Added `ApiServiceBase` as a shared base class providing the HTTP client, logger, optional API key, and `TestApi`
- Added `ServiceUrls` to centralize the URLs and URL templates of all external APIs
- Added `ObservationSelector` to pick the best station from nearby candidates and fill missing fields from other stations
- Added a built-in DWD station list to `DwdObservationService`
- Added `TimeService` and `TimeZoneHelper` for testable, timezone-aware time handling
- Moved `GeoHelper` into `Weather/Observation`; internals are now visible to the test projects

### v1.1.8
- Improved service reliability for weather lookups and alerts: failed requests are logged and return `null` instead of throwing, and `WeatherObservationService` falls back to global METAR when a regional provider returns no data
- Observation lookups now accept an `AddressLocationModel` and resolve the region from the location's country, falling back to coordinates when no country is available
- Hardened DWD alert handling: tolerates JSONP-wrapped `warnings.json` responses and can filter warnings (including advance information) by federal state
- Added `IObservationProvider` and observation quality metadata to standardize regional observation providers

### v1.1.6
- Added deserialization tests for all seven alert providers (NWS, GDACS, EMSC, DWD, Meteoalarm, Environment Canada, BOM)
- Added guard-clause test: unknown Meteoalarm country returns `null` immediately without making an HTTP request
- Added `[Theory]` test covering null, empty, and whitespace latitude/longitude for `GetNwsAlertsAsync`
- Added constructor `ArgumentNullException` tests for null `HttpClient` and null `ILogger`

### v1.1.5
- Migrated `WeatherAlertService` Meteoalarm integration from the retired coordinate-based API to the current country-feed warnings API
- Migrated `WeatherAlertService` Environment Canada integration from the retired RSS/XML feed to the GeoMet `Current-Alerts` GeoJSON endpoint
- Migrated `WeatherAlertService` BOM integration from the retired FWO warnings endpoint to the BOM v1 national warnings API
- Updated weather alert models and combined alert mapping for Meteoalarm CAP responses, Environment Canada GeoJSON features, and BOM `data` payloads
- Expanded WeatherAlertService regression coverage for updated URLs, payload deserialization, and non-success handling

### v1.1.4
- Hardened NWS observation deserialization with explicit source-generated JSON metadata coverage for Native AOT compatibility
- Hardened METAR observation deserialization with source-generated JSON metadata and support for numeric, string, and null visibility payloads
- Optimized `MetarObservationService` by replacing magic numbers with named constants and correcting widening-search response handling
- Expanded observation regression coverage for METAR non-success, empty-result, and null-visibility scenarios
- Expanded NWS regression coverage for points, stations, and latest-observation failure paths
- Updated package metadata and documentation to current versions
- Added and updated tests with **121 passing tests** across the solution

### v1.1.3
- Added `WeatherObservationService` for centralized nearest-observation routing by latitude/longitude
- Added regional observation providers for NWS, ECCC, DWD, JMA, and METAR-based global fallback support
- Added observation fallback patterns for UK, France, and Australia through METAR-backed regional services
- Expanded OpenMeteo support for historic forecast retrieval and hourly air quality scenarios
- Updated package dependencies and documentation to current versions
- Added and updated tests with **115 passing tests** across the solution

### v1.0.24
- OpenMeteo functions allow for historic data retrieval by specifying `forecastDays` and `pastDays` parameters
- Enhanced flexibility for weather forecast queries with historic data support
- Improved consistency across OpenMeteo API methods

### v1.0.22
- `GetHourlyAirQualityAsync` now supports historic data retrieval
- Added support for specifying `forecastDays` and `pastDays` parameters
- Improved hourly air quality query flexibility

### v1.0.21
- AQI enhancements to account for US and EU metrics
- Added `GetHourlyAirQualityAsync` method for hourly air quality forecasts
- Enhanced air quality monitoring with comprehensive US and European AQI values
- Added support for hourly pollutant concentrations (PM2.5, PM10, O3, NO2, SO2, CO)
- Improved test coverage with 101 passing tests

### v1.0.19
- Added more OpenMeteo functionality
- Bug fixes and improvements

### v1.0.18
- Several improvements and bug fixes
- Updated dependencies to latest stable versions

### v1.0.17
- Several improvements and bug fixes
- Updated dependencies to latest stable versions

### v1.0.16
- Several improvements and bug fixes
- Updated dependencies to latest stable versions

### v1.0.12
- **Performance improvements** and property descriptions for Weather Alerts
- Enhanced documentation and XML comments
- Updated dependencies to latest stable versions

### v1.0.10
- Additional property descriptions and documentation improvements
- Bug fixes and stability enhancements

### v1.0.9
- Minor bug fixes and refinements
- Improved error handling across services

### v1.0.8
- Internal improvements and updates
- Dependency version updates

### v1.0.7
- Added multi-source weather alert aggregation support
- Enhanced alert service provider coverage

### v1.0.6
- **Major Refactoring**: Services moved to flat namespace structure (`Xcalibur.Weather.Services`)
- **Added AtmosporeService**: Pollen forecast data from Atmospore API (replaced Google Pollen)
- **Added WeatherAlertService**: Multi-provider weather alerts
  - Meteoalarm (European severe weather)
  - NWS (US National Weather Service)
  - GDACS (Global disasters)
  - Environment Canada (Canadian alerts)
  - BOM (Australian Bureau of Meteorology)
  - EMSC (European earthquake data)
  - DWD (German Weather Service)
- Updated to use Xcalibur.Weather.Models v1.0.6 with refactored structure

### v1.0.5
- Added support for Google Weather Alerts API
- Introduced weather alert retrieval capabilities
- Updated model dependencies

### v1.0.4
- Added pollen forecast support (Google Pollen API)
- Enhanced geocoding functionality
- Improved error handling

### v1.0.3
- Added SunriseSunsetService for astronomy data
- Added OpenStreetMapService for geocoding
- Expanded API provider coverage

### v1.0.2
- Improved logging and error handling
- Performance optimizations
- Documentation updates

### v1.0.1
- Initial bug fixes
- Improved API key validation

### v1.0.0
- Initial release
- OpenMeteoService for weather and air quality
- GeocodioService for geocoding
- IpGeoService for astronomy data
- Comprehensive async/await support
- Built-in logging and error handling

## 📄 License

This project is licensed under the Apache License 2.0. See the [LICENSE-2.0.txt](LICENSE-2.0.txt) file for details.

Copyright © 2006 - 2027, Xcalibur Systems, LLC - All Rights Reserved

## 🔗 Related Projects

- **[Xcalibur.Weather.Models](https://www.nuget.org/packages/Xcalibur.Weather.Models/)** - Core weather data models and DTOs ([GitHub](https://github.com/Xcalibur37/Xcalibur.Weather.Models))
- **[Xcalibur.Weather.Helpers](https://www.nuget.org/packages/Xcalibur.Weather.Helpers/)** - Utility functions and conversion helpers ([GitHub](https://github.com/Xcalibur37/Xcalibur.Weather.Helpers))

*Part of the Xcalibur Weather ecosystem for comprehensive weather data integration.*

---

## Author

**Joshua Arzt**  
Xcalibur Systems, LLC

---

**Note**: This library requires API keys for Geocodio, IpGeolocation.io, and Atmospore services. Open-Meteo, SunriseSunset.io, OpenStreetMap Nominatim, and all Weather Alert sources (Meteoalarm, NWS, GDACS, Environment Canada, BOM, EMSC, DWD) do not require API keys.
