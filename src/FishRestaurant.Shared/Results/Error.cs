namespace FishRestaurant.Shared.Results;

/// <summary>
/// A business error. <see cref="Code"/> is stable (e.g. <c>IAM-001</c>) and maps to a localized
/// Arabic message in the UI resources (<c>Error_IAM_001</c>). <see cref="Detail"/> is for logs only.
/// </summary>
public sealed record Error(string Code, string? Detail = null, IReadOnlyDictionary<string, object?>? Args = null)
{
    public static readonly Error None = new(string.Empty);

    public Error With(string key, object? value)
    {
        var args = Args is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(Args);
        args[key] = value;
        return this with { Args = args };
    }

    public override string ToString() => Detail is null ? Code : $"{Code}: {Detail}";
}
