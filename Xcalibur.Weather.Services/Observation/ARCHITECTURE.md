# Weather Observation Services - Architecture Diagram

## System Architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│                      Client Application                              │
│                  (ViewModels, Controllers, etc.)                     │
└────────────────────────────┬────────────────────────────────────────┘
							 │
							 │ GetObservationAsync(lat, lon)
							 ↓
┌─────────────────────────────────────────────────────────────────────┐
│             WeatherObservationService (Orchestrator)                 │
│  • Routes to appropriate regional service                            │
│  • Handles fallback logic                                            │
│  • Returns unified WeatherObservation                                │
└────────────┬────────────────────────────────────────────────────────┘
			 │
			 ├──→ ObservationRegionResolver
			 │    • Determines region from lat/lon
			 │    • Returns: USA, Canada, UK, etc.
			 │
			 ↓
┌────────────────────────────────────────────────────────────────────┐
│                    Regional Services Layer                          │
├────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─────────────────┐  ┌─────────────────┐  ┌──────────────────┐  │
│  │ NwsObservation  │  │ EcccObservation │  │ MetarObservation │  │
│  │    Service      │  │     Service     │  │     Service      │  │
│  │   (🇺🇸 USA)      │  │   (🇨🇦 Canada)   │  │  (✈️ Global)     │  │
│  │                 │  │                 │  │                  │  │
│  │ ✅ Full Impl.   │  │ ✅ Full Impl.   │  │ ✅ Full Impl.    │  │
│  └────────┬────────┘  └────────┬────────┘  └────────┬─────────┘  │
│           │                    │                    │             │
│  ┌────────┴────────┐  ┌────────┴────────┐  ┌───────┴──────────┐  │
│  │ MetOffice      │  │ Dwd             │  │ MeteoFrance      │  │
│  │ Service (UK)   │  │ Service (DE)    │  │ Service (FR)     │  │
│  │ 🔄 → METAR     │  │ ⚡ CSV Parsing  │  │ 🔄 → METAR       │  │
│  │                │  │ 🔄 → METAR      │  │                  │  │
│  └────────────────┘  └─────────────────┘  └──────────────────┘  │
│                                                                   │
│  ┌────────────────┐  ┌─────────────────┐                        │
│  │ Jma            │  │ Bom             │                        │
│  │ Service (JP)   │  │ Service (AU)    │                        │
│  │ 🔄 → METAR     │  │ 🔄 → METAR      │                        │
│  └────────────────┘  └─────────────────┘                        │
│                                                                   │
└───────────┬───────────────────────────────────────────────────────┘
			│
			│ HTTP Requests
			↓
┌──────────────────────────────────────────────────────────────────┐
│                    External APIs (Free, No Keys)                  │
├──────────────────────────────────────────────────────────────────┤
│                                                                   │
│  🇺🇸 api.weather.gov                                              │
│     ├─ /points/{lat},{lon}                                       │
│     ├─ /stations                                                 │
│     └─ /stations/{id}/observations/latest                        │
│                                                                   │
│  🇨🇦 geo.weather.gc.ca                                            │
│     └─ /geomet?service=WFS&typeName=SWOB-REALTIME               │
│                                                                   │
│  ✈️ aviationweather.gov                                          │
│     └─ /cgi-bin/data/metar.php?format=json&latlon={lat},{lon}   │
│                                                                   │
└──────────────────────────────────────────────────────────────────┘
```

## Data Flow

```
1. Client Request
   ↓
2. WeatherObservationService.GetObservationAsync(40.7128, -74.0060)
   ↓
3. ObservationRegionResolver.DetermineRegion(40.7128, -74.0060)
   → Returns: WeatherRegion.UnitedStates
   ↓
4. Route to NwsObservationService
   ↓
5. NWS API Calls:
   a) GET https://api.weather.gov/points/40.7128,-74.0060
	  → Returns observation stations URL
   b) GET https://api.weather.gov/stations (from step a)
	  → Returns list of nearby stations
   c) GET https://api.weather.gov/stations/KNYC/observations/latest
	  → Returns current observation
   ↓
6. Map NwsObservationResponse → WeatherObservation
   • Convert units (Pa→hPa, m→km, etc.)
   • Parse cloud cover
   • Extract relevant fields
   ↓
7. Return WeatherObservation to client
```

## Fallback Logic

```
┌─────────────────────┐
│ Regional Service    │
│ Called First        │
└──────┬──────────────┘
	   │
	   ├─ Success? → Return observation
	   │
	   └─ Fails/null? ↓
		  ┌────────────────────┐
		  │ METAR Fallback     │
		  │ (Global Service)   │
		  └──────┬─────────────┘
				 │
				 ├─ Success? → Return observation (preserve region)
				 │
				 └─ Fails? → Return null
```

## Geographic Boundaries

```
					🌍 World Map - Service Coverage

┌────────────────────────────────────────────────────────────────┐
│                                                                 │
│          🇨🇦 Canada (ECCC)                                       │
│     ┌────────────────────────────┐                             │
│     │                            │                             │
│     │                            │                             │
│     └────────────────────────────┘                             │
│          🇺🇸 USA (NWS)                                          │
│     ┌────────────────────────────┐         🇯🇵 Japan          │
│     │         CONUS              │          (JMA→METAR)       │
│     │                            │         ┌────┐             │
│     │  AK    HI  PR  Guam        │         └────┘             │
│     └────────────────────────────┘                             │
│                                                                 │
│    🇬🇧 UK          🇩🇪 DE   🇫🇷 FR                              │
│   (→METAR)     (→METAR) (→METAR)                              │
│   ┌────┐       ┌────┐  ┌────┐                                 │
│   └────┘       └────┘  └────┘                                 │
│                                                                 │
│                                     🇦🇺 Australia              │
│                                     (BOM→METAR)               │
│                                     ┌──────────┐              │
│                                     │          │              │
│                                     └──────────┘              │
│                                                                 │
│   ✈️ Everywhere else → METAR (9000+ airports globally)        │
│                                                                 │
└────────────────────────────────────────────────────────────────┘
```

## Class Hierarchy

```
┌─────────────────────────────┐
│   WeatherObservation        │ ← Unified Model
│  (Common Data Structure)    │
├─────────────────────────────┤
│ • StationId                 │
│ • StationName               │
│ • Latitude, Longitude       │
│ • TemperatureCelsius        │
│ • RelativeHumidity          │
│ • WindSpeedKmh              │
│ • PressureHpa               │
│ • VisibilityKm              │
│ • Conditions                │
│ • Region                    │
│ • DistanceKm                │
│ • RawData                   │
└─────────────────────────────┘
		 ↑
		 │ Maps to
		 │
┌────────┴─────────────────────┐
│ Regional Response Models     │
├──────────────────────────────┤
│ • NwsObservationResponse     │
│ • EcccObservationResponse    │
│ • MetarResponse              │
└──────────────────────────────┘
		 ↑
		 │ Parsed from
		 │
┌────────┴─────────────────────┐
│ External API JSON            │
└──────────────────────────────┘
```

## Service Dependencies

```
WeatherObservationService
├─ requires: ObservationRegionResolver
├─ requires: NwsObservationService
│  └─ requires: HttpClient, ILogger
├─ requires: EcccObservationService
│  └─ requires: HttpClient, ILogger
├─ requires: MetarObservationService (fallback)
│  └─ requires: HttpClient, ILogger
├─ requires: MetOfficeObservationService
│  └─ requires: HttpClient, ILogger, MetarObservationService
├─ requires: DwdObservationService
│  └─ requires: HttpClient, ILogger, MetarObservationService
├─ requires: MeteoFranceObservationService
│  └─ requires: HttpClient, ILogger, MetarObservationService
├─ requires: JmaObservationService
│  └─ requires: HttpClient, ILogger, MetarObservationService
└─ requires: BomObservationService
   └─ requires: HttpClient, ILogger, MetarObservationService
```

## Unit Conversions

```
Source API Units → Standardized Units
──────────────────────────────────────
Temperature:
  • NWS: °C → °C (no conversion)
  • METAR: °C → °C (no conversion)
  • ECCC: °C → °C (no conversion)

Wind Speed:
  • NWS: km/h → km/h (no conversion)
  • METAR: knots → km/h (× 1.852)
  • ECCC: km/h → km/h (no conversion)

Pressure:
  • NWS: Pa → hPa (÷ 100)
  • METAR: inHg → hPa (× 33.8639)
  • ECCC: hPa → hPa (no conversion)

Visibility:
  • NWS: m → km (÷ 1000)
  • METAR: statute miles → km (× 1.60934)
  • ECCC: km → km (no conversion)

Precipitation:
  • NWS: m → mm (× 1000)
  • ECCC: mm → mm (no conversion)
```

## Error Handling Flow

```
Try Regional Service
	│
	├─ HttpRequestException
	│  └─ Log error → Return null
	│
	├─ TaskCanceledException (timeout)
	│  └─ Log warning → Return null
	│
	├─ JsonException (parse error)
	│  └─ Log error → Return null
	│
	└─ Success → Return observation
					  ↓
			┌─────────┴─────────┐
			│                   │
		 Not null            null?
			│                   │
			│                   └─→ Try METAR Fallback
			│                           │
			│                           ├─ Success → Return
			│                           └─ Fail → Return null
			│
		 Return to client
```

## Performance Considerations

```
Service Response Times (Typical)
─────────────────────────────────
NWS (USA):      ~500-1500ms (3 API calls)
ECCC (Canada):  ~300-800ms (1 API call, WFS)
METAR (Global): ~200-600ms (1 API call)

Optimization Strategies:
├─ Use HttpCompletionOption.ResponseHeadersRead
├─ Stream deserialization (no buffering)
├─ Async/await throughout
└─ Cancellation token support
```

---

This architecture provides:
- ✅ Loose coupling (services independent)
- ✅ Easy to extend (add new regions)
- ✅ Testable (interfaces for DI)
- ✅ Resilient (fallback mechanisms)
- ✅ Observable (comprehensive logging)
