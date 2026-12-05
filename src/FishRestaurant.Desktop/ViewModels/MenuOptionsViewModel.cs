using System.Collections.ObjectModel;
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

public sealed partial class OptionRow : ObservableObject
{
    public OptionRow(OptionDto? dto = null)
    {
        Id = dto?.Id;
        NameAr = dto?.NameAr ?? string.Empty;
        PriceText = Formats.Money(dto?.PriceDelta ?? 0m);
        IsActive = dto?.IsActive ?? true;
    }

    public int? Id { get; }

    [ObservableProperty]
    public partial string NameAr { get; set; }

    [ObservableProperty]
    public partial string PriceText { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

public sealed record OptionGroupItem(OptionGroupDto Group)
{
    public string Summary => string.Join("، ", Group.Options.Where(o => o.IsActive).Select(o => o.NameAr));

    public string RuleText => (Group.IsRequired ? Strings.Options_Required : Strings.Options_Optional) + " · "
        + (Group.MaxSelect == 1 ? Strings.Options_Single : string.Format(Strings.Culture, Strings.Options_UpTo, Group.MaxSelect));

    public string StatusText => Group.IsActive ? Strings.Common_Active : Strings.Common_Inactive;
}

public sealed record PreparationItem(PreparationMethodDto Method)
{
    public string KindText => Formats.PreparationKinds.First(k => k.Value == Method.Kind).Text;

    public string FeeText => Formats.Money(Method.Fee);

    public string KitchenText => Method.RequiresKitchen ? Strings.Common_Yes : Strings.Common_No;

    public string StatusText => Method.IsActive ? Strings.Common_Active : Strings.Common_Inactive;
}

/// <summary>Option groups (FR-CAT-05) and raw-fish preparation methods with fixed fees (FR-CAT-08, D-02).</summary>
public sealed partial class MenuOptionsViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;
    private int? _groupId;
    private byte[]? _groupVersion;
    private int? _methodId;
    private byte[]? _methodVersion;

    public MenuOptionsViewModel(IUseCaseRunner runner, IAuthorizationService authorization, ILogger<MenuOptionsViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        CanManage = authorization.Has(Permissions.Catalog.Manage);
        CanEditFees = authorization.Has(Permissions.Catalog.PriceManage);
        _ = LoadAsync();
    }

    public bool CanManage { get; }

    public bool CanEditFees { get; }

    public IReadOnlyList<Choice<PreparationKind>> Kinds => Formats.PreparationKinds;

    public ObservableCollection<OptionGroupItem> Groups { get; } = [];

    public ObservableCollection<OptionRow> Options { get; } = [];

    public ObservableCollection<PreparationItem> Methods { get; } = [];

    [ObservableProperty]
    public partial OptionGroupItem? SelectedGroup { get; set; }

    [ObservableProperty]
    public partial bool IsGroupEditing { get; set; }

    [ObservableProperty]
    public partial string GroupName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool GroupRequired { get; set; }

    [ObservableProperty]
    public partial int GroupMaxSelect { get; set; } = 1;

    [ObservableProperty]
    public partial int GroupSortOrder { get; set; }

    [ObservableProperty]
    public partial bool GroupActive { get; set; } = true;

    [ObservableProperty]
    public partial PreparationItem? SelectedMethod { get; set; }

    [ObservableProperty]
    public partial bool IsMethodEditing { get; set; }

    [ObservableProperty]
    public partial string MethodName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Choice<PreparationKind>? MethodKind { get; set; }

    [ObservableProperty]
    public partial string MethodFeeText { get; set; } = "0.00";

    [ObservableProperty]
    public partial bool MethodRequiresKitchen { get; set; }

    [ObservableProperty]
    public partial int MethodSortOrder { get; set; }

    [ObservableProperty]
    public partial bool MethodActive { get; set; } = true;

    partial void OnSelectedGroupChanged(OptionGroupItem? value)
    {
        if (value is null)
        {
            return;
        }

        var g = value.Group;
        (_groupId, _groupVersion) = (g.Id, g.RowVersion);
        (GroupName, GroupRequired, GroupMaxSelect, GroupSortOrder, GroupActive) = (g.NameAr, g.IsRequired, g.MaxSelect, g.SortOrder, g.IsActive);
        Options.Clear();
        foreach (var o in g.Options)
        {
            Options.Add(new OptionRow(o));
        }

        IsGroupEditing = true;
    }

    partial void OnSelectedMethodChanged(PreparationItem? value)
    {
        if (value is null)
        {
            return;
        }

        var m = value.Method;
        (_methodId, _methodVersion) = (m.Id, m.RowVersion);
        (MethodName, MethodFeeText, MethodRequiresKitchen, MethodSortOrder, MethodActive) = (m.NameAr, Formats.Money(m.Fee), m.RequiresKitchen, m.SortOrder, m.IsActive);
        MethodKind = Kinds.First(k => k.Value == m.Kind);
        IsMethodEditing = true;
    }

    [RelayCommand]
    private Task LoadAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand]
    private void NewGroup()
    {
        SelectedGroup = null;
        (_groupId, _groupVersion) = (null, null);
        (GroupName, GroupRequired, GroupMaxSelect, GroupSortOrder, GroupActive) = (string.Empty, true, 1, (Groups.Count + 1) * 10, true);
        Options.Clear();
        Options.Add(new OptionRow());
        IsGroupEditing = true;
    }

    [RelayCommand]
    private void AddOption() => Options.Add(new OptionRow());

    [RelayCommand]
    private void RemoveOption(OptionRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (row.Id is null)
        {
            Options.Remove(row);
        }
        else
        {
            row.IsActive = false;
        }
    }

    [RelayCommand]
    private Task SaveGroupAsync() => ExecuteAsync(async () =>
    {
        var inputs = new List<OptionInput>();
        foreach (var row in Options.Where(o => o.Id is not null || !string.IsNullOrWhiteSpace(o.NameAr)))
        {
            if (!ArabicText.TryParseDecimal(row.PriceText, out var delta) || !CatalogRules.IsValidPrice(delta))
            {
                ErrorMessage = Strings.Error_VAL_PRICE;
                return;
            }

            inputs.Add(new OptionInput(row.Id, row.NameAr, delta, row.IsActive));
        }

        var command = new SaveOptionGroupCommand(_groupId, GroupName, GroupRequired, GroupMaxSelect, GroupSortOrder, GroupActive, inputs, _groupVersion);
        var result = await _runner.RunAsync<MenuOptionsService, Result<int>>((s, ct) => s.SaveOptionGroupAsync(command, ct));
        if (ShowIfFailed(result))
        {
            return;
        }

        await ReloadAsync();
        SelectedGroup = Groups.FirstOrDefault(g => g.Group.Id == result.Value);
        InfoMessage = Strings.Common_Saved;
    });

    [RelayCommand]
    private void NewMethod()
    {
        SelectedMethod = null;
        (_methodId, _methodVersion) = (null, null);
        (MethodName, MethodFeeText, MethodRequiresKitchen, MethodSortOrder, MethodActive) = (string.Empty, "0.00", true, (Methods.Count + 1) * 10, true);
        MethodKind = Kinds.First(k => k.Value == PreparationKind.Cooking);
        IsMethodEditing = true;
    }

    [RelayCommand]
    private Task SaveMethodAsync() => ExecuteAsync(async () =>
    {
        if (!ArabicText.TryParseDecimal(MethodFeeText, out var fee) || !CatalogRules.IsValidPrice(fee) || MethodKind is null)
        {
            ErrorMessage = Strings.Error_VAL_PRICE;
            return;
        }

        var command = new SavePreparationMethodCommand(_methodId, MethodName, MethodKind.Value, fee, MethodRequiresKitchen, MethodSortOrder, MethodActive, _methodVersion);
        var result = await _runner.RunAsync<MenuOptionsService, Result<int>>((s, ct) => s.SavePreparationMethodAsync(command, ct));
        if (ShowIfFailed(result))
        {
            return;
        }

        await ReloadAsync();
        SelectedMethod = Methods.FirstOrDefault(m => m.Method.Id == result.Value);
        InfoMessage = Strings.Common_Saved;
    });

    private async Task ReloadAsync()
    {
        var groups = await _runner.RunAsync<MenuOptionsService, IReadOnlyList<OptionGroupDto>>((s, ct) => s.ListOptionGroupsAsync(ct));
        var methods = await _runner.RunAsync<MenuOptionsService, IReadOnlyList<PreparationMethodDto>>((s, ct) => s.ListPreparationMethodsAsync(ct));
        Groups.Clear();
        foreach (var g in groups)
        {
            Groups.Add(new OptionGroupItem(g));
        }

        Methods.Clear();
        foreach (var m in methods)
        {
            Methods.Add(new PreparationItem(m));
        }
    }
}
