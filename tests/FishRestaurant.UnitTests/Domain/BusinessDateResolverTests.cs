using FishRestaurant.Domain.Time;

namespace FishRestaurant.UnitTests.Domain;

public sealed class BusinessDateResolverTests
{
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
    private readonly BusinessDateResolver _resolver = new(Cairo, BusinessDateResolver.DefaultCutoff);

    [Theory]
    // Winter (UTC+2): 01:30 local on 5 Dec belongs to 4 Dec.
    [InlineData("2026-12-04T23:30:00Z", "2026-12-04")]
    [InlineData("2026-12-05T02:59:00Z", "2026-12-04")]
    [InlineData("2026-12-05T03:00:00Z", "2026-12-05")]
    // Summer (Egyptian DST, UTC+3): the cutoff 05:00 local is 02:00 UTC.
    [InlineData("2026-07-15T01:59:00Z", "2026-07-14")]
    [InlineData("2026-07-15T02:00:00Z", "2026-07-15")]
    public void Applies_the_cutoff_in_local_time(string utc, string expected)
    {
        var instant = DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        _resolver.Resolve(instant).ShouldBe(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Rejects_non_utc_input() =>
        Should.Throw<ArgumentException>(() => _resolver.Resolve(new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Local)));
}
