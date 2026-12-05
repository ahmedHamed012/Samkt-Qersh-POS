using System.Globalization;

namespace FishRestaurant.Application.Settings;

/// <summary>Describes one typed setting: key, default and validation. Values are stored as invariant text.</summary>
public abstract class SettingDefinition
{
    protected SettingDefinition(string key, string valueType)
    {
        Key = key;
        ValueType = valueType;
    }

    public string Key { get; }

    public string ValueType { get; }

    public abstract string DefaultText { get; }

    public abstract bool IsValid(string text);
}

public sealed class SettingDefinition<T> : SettingDefinition
{
    private readonly Func<string, T> _parse;
    private readonly Func<T, string> _format;
    private readonly Func<T, bool> _validate;

    public SettingDefinition(string key, string valueType, T defaultValue, Func<string, T> parse, Func<T, string> format, Func<T, bool>? validate = null)
        : base(key, valueType)
    {
        _parse = parse;
        _format = format;
        _validate = validate ?? (_ => true);
        Default = defaultValue;
    }

    public T Default { get; }

    public override string DefaultText => _format(Default);

    public T Parse(string text) => _parse(text);

    public string Format(T value) => _format(value);

    public bool IsValidValue(T value) => _validate(value);

    public override bool IsValid(string text)
    {
        try
        {
            return _validate(_parse(text));
        }
        catch (FormatException)
        {
            return false;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}

internal static class SettingTypes
{
    public static SettingDefinition<string> Text(string key, string defaultValue, int maxLength, bool required = false) =>
        new(key, "string", defaultValue, s => s, s => s, v => v.Length <= maxLength && (!required || !string.IsNullOrWhiteSpace(v)));

    public static SettingDefinition<int> Int(string key, int defaultValue, int min, int max) =>
        new(key, "int", defaultValue, s => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture), v => v.ToString(CultureInfo.InvariantCulture), v => v >= min && v <= max);

    public static SettingDefinition<decimal> Decimal(string key, decimal defaultValue, decimal min, decimal max) =>
        new(key, "decimal", defaultValue, s => decimal.Parse(s, NumberStyles.Number, CultureInfo.InvariantCulture), v => v.ToString(CultureInfo.InvariantCulture), v => v >= min && v <= max);

    public static SettingDefinition<bool> Bool(string key, bool defaultValue) =>
        new(key, "bool", defaultValue, s => bool.Parse(s), v => v ? "true" : "false");

    public static SettingDefinition<TimeOnly> TimeOfDay(string key, TimeOnly defaultValue) =>
        new(key, "time", defaultValue, s => TimeOnly.ParseExact(s, "HH:mm", CultureInfo.InvariantCulture), v => v.ToString("HH:mm", CultureInfo.InvariantCulture));
}
