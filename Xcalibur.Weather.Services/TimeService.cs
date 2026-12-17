using System.Runtime.CompilerServices;


namespace Xcalibur.Weather.Services;

/// <summary>
/// Provides time operations for the application.
/// This abstraction allows time to be controlled in tests for deterministic behavior.
/// </summary>
public sealed class TimeService
{
    // ReSharper disable once InconsistentNaming
    private static readonly Lazy<TimeService> _instance = new(() => new TimeService());
    private static string? _timezone;

    /// <summary>
    /// Gets the singleton instance of the TimeService.
    /// </summary>
    public static TimeService Instance => _instance.Value;
    
    /// <summary>
    /// Prevents a default instance of the <see cref="TimeService"/> class from being created.
    /// </summary>
    private TimeService()
    {
    }

    /// <summary>
    /// Gets or sets the TimeProvider used by this service.
    /// Defaults to TimeProvider.System in production.
    /// Can be set to a FakeTimeProvider in tests for controlled time.
    /// </summary>
    public TimeProvider Provider { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the current local date and time.
    /// </summary>
    public DateTime Now => Provider.GetLocalNow().DateTime;
    
    /// <summary>
    /// Gets the current UTC date and time.
    /// </summary>
    public DateTime UtcNow => Provider.GetUtcNow().DateTime;

    /// <summary>
    /// Gets the current date and time for the currently selected location time zone.
    /// </summary>
    /// <value>
    /// The location now.
    /// </value>
    public DateTime LocationNow => GetNowFromTimezone();

    /// <summary>
    /// Gets the current UTC date and time for the currently selected location time zone.
    /// </summary>
    /// <value>
    /// The location UTC now.
    /// </value>
    public DateTime LocationUtcNow => GetNowUtcFromTimezone();

    /// <summary>
    /// Resets the TimeProvider to TimeProvider.System.
    /// This should be called in test cleanup to avoid affecting other tests.
    /// </summary>
    public void Reset()
    {
        Provider = TimeProvider.System;
    }

    /// <summary>
    /// Updates the time zone.
    /// </summary>
    /// <param name="timezone">The timezone.</param>
    public static void UpdateTimeZone(string? timezone)
    {
        // Store Time zone
        _timezone = timezone;
    }

    /// <summary>
    /// Gets the current date and time adjusted for the specified timezone.
    /// </summary>
    /// <returns></returns>
    private DateTime GetNowFromTimezone() => _timezone is not null ? Now.ConvertFromTimezone(_timezone) : Now;

    /// <summary>
    /// Gets the current UTC date and time adjusted for the specified timezone.
    /// </summary>
    /// <returns></returns>
    private DateTime GetNowUtcFromTimezone() => _timezone is not null ? UtcNow.ConvertFromTimezoneUtc(_timezone) : UtcNow;
}
