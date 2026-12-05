using FishRestaurant.Application.Abstractions;

namespace FishRestaurant.Infrastructure.Time;

internal sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
