using CommunityToolkit.Mvvm.ComponentModel;
using FishRestaurant.Desktop.Services;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public abstract partial class ViewModelBase(ILogger logger) : ObservableObject
{
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? InfoMessage { get; set; }

    protected ILogger Logger { get; } = logger;

    /// <summary>Runs a command body: busy flag (prevents double submits), error mapping, logging. Never swallows silently.</summary>
    protected async Task ExecuteAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        InfoMessage = null;
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErrorMessage = ErrorText.ForException(ex, out var unexpected);
            if (unexpected)
            {
                Logger.LogError(ex, "Unexpected error in {ViewModel} ({Message})", GetType().Name, ErrorMessage);
            }
            else
            {
                Logger.LogWarning(ex, "Operation failed in {ViewModel}", GetType().Name);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected bool ShowIfFailed(Result result)
    {
        if (result.IsFailure)
        {
            ErrorMessage = ErrorText.For(result.Error);
            return true;
        }

        return false;
    }
}
