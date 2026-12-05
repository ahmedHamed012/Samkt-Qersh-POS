using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Domain.Catalog;
using Microsoft.Win32;

namespace FishRestaurant.Desktop.Services;

/// <summary>A value with its Arabic label, for combo boxes.</summary>
public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

public static class Formats
{
    /// <summary>Money is shown with two decimals and Western digits (NumberSubstitution European, D-01).</summary>
    public static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string LocalDateTime(DateTime? utc) =>
        utc is { } at ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "—";

    public static IReadOnlyList<Choice<UnitOfMeasure>> Units { get; } =
    [
        new(UnitOfMeasure.Kg, Strings.Unit_Kg),
        new(UnitOfMeasure.Piece, Strings.Unit_Piece),
        new(UnitOfMeasure.Plate, Strings.Unit_Plate),
        new(UnitOfMeasure.Portion, Strings.Unit_Portion),
        new(UnitOfMeasure.Liter, Strings.Unit_Liter),
    ];

    public static IReadOnlyList<Choice<PreparationKind>> PreparationKinds { get; } =
    [
        new(PreparationKind.Cleaning, Strings.Prep_Cleaning),
        new(PreparationKind.Marination, Strings.Prep_Marination),
        new(PreparationKind.Cooking, Strings.Prep_Cooking),
    ];

    /// <summary>D-05 tax flag on a product: inherit the category, or override.</summary>
    public static IReadOnlyList<Choice<bool?>> TaxModes { get; } =
    [
        new(null, Strings.Catalog_TaxInherit),
        new(true, Strings.Catalog_TaxExempt),
        new(false, Strings.Catalog_TaxTaxable),
    ];

    public static string Channels(SalesChannels channels)
    {
        var parts = new List<string>();
        if (channels.HasFlag(SalesChannels.RawFish))
        {
            parts.Add(Strings.Channel_RawFish);
        }

        if (channels.HasFlag(SalesChannels.Takeaway))
        {
            parts.Add(Strings.Channel_Takeaway);
        }

        if (channels.HasFlag(SalesChannels.DineIn))
        {
            parts.Add(Strings.Channel_DineIn);
        }

        if (channels.HasFlag(SalesChannels.Delivery))
        {
            parts.Add(Strings.Channel_Delivery);
        }

        return string.Join("، ", parts);
    }

    public static BitmapSource? ToImage(byte[]? data)
    {
        if (data is not { Length: > 0 })
        {
            return null;
        }

        var image = new BitmapImage();
        using var stream = new MemoryStream(data);
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 320;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}

/// <summary>Opens files for the view models without tying them to dialogs (tests can replace it).</summary>
public interface IFilePicker
{
    /// <summary>Returns the bytes of the chosen picture, or null when the user cancels.</summary>
    byte[]? PickImage();
}

internal sealed class FilePicker : IFilePicker
{
    public byte[]? PickImage()
    {
        var dialog = new OpenFileDialog { Filter = Strings.Catalog_ImageFilter + "|*.png;*.jpg;*.jpeg", CheckFileExists = true };
        return dialog.ShowDialog() == true ? File.ReadAllBytes(dialog.FileName) : null;
    }
}
