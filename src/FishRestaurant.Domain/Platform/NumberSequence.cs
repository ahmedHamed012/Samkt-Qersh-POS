namespace FishRestaurant.Domain.Platform;

/// <summary>
/// Gap-free counters (order display numbers, receipts). Incremented only by an atomic
/// <c>UPDATE … OUTPUT</c> in Infrastructure, never through change tracking.
/// </summary>
public sealed class NumberSequence
{
    public static readonly DateOnly GlobalDate = new(1900, 1, 1);

    private NumberSequence()
    {
        Name = string.Empty;
    }

    public NumberSequence(string name, DateOnly businessDate, int lastValue = 0)
    {
        Name = name;
        BusinessDate = businessDate;
        LastValue = lastValue;
    }

    public string Name { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public int LastValue { get; private set; }
}
