using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Configuration;

/// <summary>One typed setting (FR-SET-01). Value is stored as invariant text; the definition in code owns the type.</summary>
public sealed class ApplicationSetting : Entity<int>, IHasRowVersion
{
    private ApplicationSetting()
    {
        Key = string.Empty;
        Value = string.Empty;
        ValueType = string.Empty;
        RowVersion = [];
    }

    public ApplicationSetting(string key, string value, string valueType, DateTime nowUtc, int? byUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key;
        Value = value;
        ValueType = valueType;
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = byUserId;
        RowVersion = [];
    }

    public string Key { get; private set; }

    public string Value { get; private set; }

    public string ValueType { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public int? UpdatedByUserId { get; private set; }

    public byte[] RowVersion { get; private set; }

    public void Change(string value, DateTime nowUtc, int? byUserId)
    {
        Value = value;
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = byUserId;
    }
}
