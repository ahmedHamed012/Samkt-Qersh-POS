namespace FishRestaurant.Domain.Time;

/// <summary>
/// BR-TIME-02: maps a UTC instant to the restaurant's business date. Local times before the cutoff
/// (default 05:00) belong to the previous business day. Pure: no clock, no IO.
/// </summary>
public sealed class BusinessDateResolver
{
    public static readonly TimeOnly DefaultCutoff = new(5, 0);

    private readonly TimeZoneInfo _timeZone;
    private readonly TimeOnly _cutoff;

    public BusinessDateResolver(TimeZoneInfo timeZone, TimeOnly cutoff)
    {
        _timeZone = timeZone ?? throw new ArgumentNullException(nameof(timeZone));
        _cutoff = cutoff;
    }

    public TimeOnly Cutoff => _cutoff;

    public DateOnly Resolve(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Expected a UTC DateTime.", nameof(utc));
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, _timeZone);
        var date = DateOnly.FromDateTime(local);
        return TimeOnly.FromDateTime(local) < _cutoff ? date.AddDays(-1) : date;
    }

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, _timeZone);
}
