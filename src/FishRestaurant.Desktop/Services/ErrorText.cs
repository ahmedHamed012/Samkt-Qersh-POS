using System.Data.Common;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Shared.Results;
using Microsoft.EntityFrameworkCore.Storage;

namespace FishRestaurant.Desktop.Services;

/// <summary>Maps errors to plain Arabic (NFR-UX-02). Technical detail goes to the log, never to the cashier.</summary>
public static class ErrorText
{
    public static string For(Error error) =>
        Strings.ResourceManager.GetString("Error_" + error.Code.Replace('-', '_'), Strings.Culture)
        ?? Strings.Error_IAM_010;

    public static string ForException(Exception exception, out bool isUnexpected)
    {
        isUnexpected = false;
        switch (exception)
        {
            case AuthorizationException:
                return Strings.Error_SEC_001;
            case ConcurrencyConflictException:
                return Strings.Error_GEN_001;
            case DbException or RetryLimitExceededException or TimeoutException:
                return Strings.Shell_OfflineBanner;
            default:
                isUnexpected = true;
                return string.Format(Strings.Culture, Strings.Error_Unexpected, SupportCode());
        }
    }

    /// <summary>Short code shown to the user and written to the log next to the exception.</summary>
    public static string SupportCode() => DateTime.UtcNow.ToString("HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Random.Shared.Next(100, 999);
}
