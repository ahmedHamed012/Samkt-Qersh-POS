using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Catalog;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Desktop.Services;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Shared.Results;
using FishRestaurant.Shared.Text;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

/// <summary>One fish on the daily price sheet. The new price is typed as text so Arabic digits work.</summary>
public sealed partial class DailyPriceItem : ObservableObject
{
    private readonly Action _changed;

    public DailyPriceItem(DailyPriceRow row, Action changed)
    {
        Row = row;
        _changed = changed;
        NewPriceText = Formats.Money(row.Price);
        SearchName = ArabicText.NormalizeForSearch(row.ProductNameAr + " " + row.VariantNameAr);
    }

    public DailyPriceRow Row { get; }

    public string SearchName { get; }

    public string Name => string.IsNullOrEmpty(Row.VariantNameAr) ? Row.ProductNameAr : $"{Row.ProductNameAr} — {Row.VariantNameAr}";

    public string CurrentPriceText => Formats.Money(Row.Price);

    public string LastChangedText => Formats.LocalDateTime(Row.LastChangedUtc);

    public string StatusText => Row.IsActive ? string.Empty : Strings.Common_Inactive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInvalid), nameof(IsChanged), nameof(DifferenceText))]
    public partial string NewPriceText { get; set; }

    public bool IsInvalid => !TryGetNewPrice(out _);

    public bool IsChanged => TryGetNewPrice(out var price) && price != Row.Price;

    public string DifferenceText => TryGetNewPrice(out var price) && price != Row.Price
        ? (price > Row.Price ? "▲ " : "▼ ") + Formats.Money(Math.Abs(price - Row.Price))
        : string.Empty;

    public bool TryGetNewPrice(out decimal price) => ArabicText.TryParseDecimal(NewPriceText, out price) && CatalogRules.IsValidPrice(price);

    partial void OnNewPriceTextChanged(string value) => _changed();
}

/// <summary>FR-CAT-06: today's fish prices in one grid, saved together.</summary>
public sealed partial class DailyPricesViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;

    public DailyPricesViewModel(IUseCaseRunner runner, IAuthorizationService authorization, ILogger<DailyPricesViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        CanEditPrices = authorization.Has(Permissions.Catalog.PriceManage);
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = o => o is DailyPriceItem item && ArabicText.Matches(item.SearchName, SearchText);
        _ = LoadAsync();
    }

    public bool CanEditPrices { get; }

    public bool IsReadOnly => !CanEditPrices;

    public ObservableCollection<DailyPriceItem> Items { get; } = [];

    public ICollectionView View { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveAllCommand), nameof(RevertCommand))]
    public partial int ChangedCount { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveAllCommand))]
    public partial bool HasInvalid { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    partial void OnSearchTextChanged(string value) => View.Refresh();

    [RelayCommand]
    private Task LoadAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAllAsync() => ExecuteAsync(async () =>
    {
        var changes = Items
            .Where(i => i.IsChanged)
            .Select(i => new DailyPriceChange(i.Row.VariantId, i.TryGetNewPrice(out var p) ? p : i.Row.Price, i.Row.RowVersion))
            .ToList();
        var result = await _runner.RunAsync<DailyPriceService, Result<int>>((s, ct) => s.SaveDailyPricesAsync(changes, ct));
        if (ShowIfFailed(result))
        {
            return;
        }

        await ReloadAsync();
        InfoMessage = string.Format(Strings.Culture, Strings.DailyPrices_Saved, result.Value);
    });

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Revert()
    {
        foreach (var item in Items)
        {
            item.NewPriceText = Formats.Money(item.Row.Price);
        }
    }

    private bool CanSave() => CanEditPrices && ChangedCount > 0 && !HasInvalid;

    private bool HasChanges() => ChangedCount > 0;

    private async Task ReloadAsync()
    {
        var rows = await _runner.RunAsync<DailyPriceService, IReadOnlyList<DailyPriceRow>>((s, ct) => s.GetDailyPriceSheetAsync(ct));
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(new DailyPriceItem(row, Recount));
        }

        Recount();
        var last = rows.Max(r => r.LastChangedUtc);
        SummaryText = string.Format(Strings.Culture, Strings.DailyPrices_Summary, rows.Count, Formats.LocalDateTime(last));
    }

    private void Recount()
    {
        ChangedCount = Items.Count(i => i.IsChanged);
        HasInvalid = Items.Any(i => i.IsInvalid);
    }
}
