using System.Collections.ObjectModel;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Stations;
using FishRestaurant.Domain.Stations;
using FishRestaurant.Infrastructure.Provisioning;
using FishRestaurant.Infrastructure.Stations;
using FishRestaurant.Shared.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace FishRestaurant.Setup;

public sealed record StationTypeOption(StationType Value, string Text);

public sealed partial class SetupViewModel(
    DatabaseProvisioner provisioner,
    IStationConfigStore configStore,
    ISecretProtector protector,
    ConnectionStringProvider connection,
    IServiceScopeFactory scopes,
    ILogger<SetupViewModel> logger) : ObservableObject
{
    public IReadOnlyList<StationTypeOption> StationTypes { get; } =
    [
        new(StationType.Floor1RawTakeaway, "الدور الأول — سمك نيء، تيك أواي، دليفري"),
        new(StationType.Floor2Indoor, "الدور الثاني — الصالة"),
    ];

    public ObservableCollection<string> Log { get; } = [];

    public string ConfigPath => configStore.FilePath;

    [ObservableProperty]
    public partial string Server { get; set; } = DetectDefaultServer();

    [ObservableProperty]
    public partial string Database { get; set; } = "FishRestaurant";

    /// <summary>Production uses the least-privilege SQL login; Windows authentication is for a single dev PC.</summary>
    [ObservableProperty]
    public partial bool UseSqlLogin { get; set; } = true;

    [ObservableProperty]
    public partial string StationName { get; set; } = "الدور الأول";

    [ObservableProperty]
    public partial StationTypeOption? SelectedStationType { get; set; }

    [ObservableProperty]
    public partial string? ServerSummary { get; set; }

    [ObservableProperty]
    public partial bool IsDatabaseReady { get; set; }

    [ObservableProperty]
    public partial bool NeedsFirstManager { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? SuccessMessage { get; set; }

    [ObservableProperty]
    public partial string ManagerUsername { get; set; } = "admin";

    [ObservableProperty]
    public partial string ManagerDisplayName { get; set; } = "المدير";

    public string ManagerPassword { get; set; } = string.Empty;

    public string ManagerConfirm { get; set; } = string.Empty;

    [RelayCommand]
    private Task CheckServerAsync() => RunAsync("فحص SQL Server", async () =>
    {
        var info = await provisioner.GetServerInfoAsync(Server);
        ServerSummary = $"SQL Server {info.Version} ({info.Edition}) — "
                        + (info.IntegratedSecurityOnly ? "مصادقة Windows فقط" : "المصادقة المختلطة مفعلة")
                        + (info.IsSysAdmin ? " — صلاحية المسؤول متاحة" : " — ⚠ الحساب الحالي ليس مسؤولًا في SQL Server");
        if (info.IntegratedSecurityOnly && UseSqlLogin)
        {
            AddLog("⚠ الخادم لا يقبل حسابات SQL. فعّل المصادقة المختلطة، أو اختر مصادقة Windows (جهاز تطوير واحد فقط).");
        }
    });

    [RelayCommand]
    private Task ProvisionAsync() => RunAsync("إنشاء/ترقية قاعدة البيانات", async () =>
    {
        SelectedStationType ??= StationTypes[0];
        var mode = UseSqlLogin ? DatabaseAuthMode.SqlLogin : DatabaseAuthMode.Windows;
        var existingPassword = TryReadExistingPassword(mode);
        var progress = new Progress<string>(step => AddLog("• " + DescribeStep(step)));
        var result = await provisioner.ProvisionAsync(new ProvisioningRequest(Server, Database, mode, existingPassword), progress);
        AddLog(result.CreatedDatabase ? "تم إنشاء قاعدة البيانات." : "قاعدة البيانات موجودة؛ تم تطبيق الترقيات إن وجدت.");
        foreach (var migration in result.AppliedMigrations)
        {
            AddLog("  ترحيل: " + migration);
        }

        if (result.MenuProductsImported > 0)
        {
            AddLog($"تم استيراد قائمة الطعام الأولية ({result.MenuProductsImported} صنفًا). راجع الأسماء والأسعار من شاشة الأصناف.");
        }

        var workstationId = await provisioner.RegisterWorkstationAsync(Server, Database, StationName, SelectedStationType.Value, Environment.MachineName, isPrimary: true);
        AddLog($"تم تسجيل هذا الجهاز كمحطة رقم {workstationId}.");

        var config = new StationConfig
        {
            WorkstationId = workstationId,
            Server = Server,
            Database = Database,
            AuthMode = mode,
            SqlUser = result.AppLogin,
            ProtectedSqlPassword = result.AppPassword is null ? null : protector.Protect(result.AppPassword),
        };
        configStore.Save(config);
        RestrictConfigFileAccess(configStore.FilePath);
        AddLog("تم حفظ إعداد المحطة (كلمة المرور مشفرة بـ DPAPI): " + configStore.FilePath);

        // From here on, talk to the database exactly as the POS will: proves the app login and permissions work.
        connection.Set(ConnectionStrings.Build(config, protector, "FishRestaurant.Setup"));
        await using var scope = scopes.CreateAsyncScope();
        var station = await scope.ServiceProvider.GetRequiredService<StationStartupService>()
            .IdentifyAsync(workstationId, Environment.MachineName, "setup");
        if (station.IsFailure)
        {
            throw new InvalidOperationException("Station check failed: " + station.Error);
        }

        AddLog("تم الاتصال بقاعدة البيانات بحساب البرنامج بنجاح.");
        IsDatabaseReady = true;
        NeedsFirstManager = await scope.ServiceProvider.GetRequiredService<BootstrapService>().NeedsFirstManagerAsync();
        SuccessMessage = NeedsFirstManager ? "قاعدة البيانات جاهزة. أنشئ حساب المدير الأول." : "قاعدة البيانات جاهزة. يمكن تشغيل البرنامج.";
    });

    [RelayCommand]
    private Task CreateManagerAsync() => RunAsync("إنشاء المدير الأول", async () =>
    {
        if (ManagerPassword != ManagerConfirm)
        {
            ErrorMessage = "كلمتا المرور غير متطابقتين.";
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<BootstrapService>()
            .CreateFirstManagerAsync(new CreateFirstManagerCommand(ManagerUsername, ManagerDisplayName, ManagerPassword));
        if (result.IsFailure)
        {
            ErrorMessage = DescribeError(result.Error);
            return;
        }

        NeedsFirstManager = false;
        AddLog($"تم إنشاء حساب المدير «{ManagerUsername}».");
        SuccessMessage = "اكتمل الإعداد. يمكن الآن تشغيل برنامج سمكة قرش وتسجيل الدخول.";
    });

    private async Task RunAsync(string operation, Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = SuccessMessage = null;
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is SqlException or ProvisioningException or InvalidOperationException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            logger.LogError(ex, "Setup operation {Operation} failed", operation);
            ErrorMessage = ex is SqlException sql ? $"خطأ SQL Server ({sql.Number}): {sql.Message}" : ex.Message;
            AddLog("✖ " + operation + ": " + ErrorMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string? TryReadExistingPassword(DatabaseAuthMode mode)
    {
        if (mode != DatabaseAuthMode.SqlLogin)
        {
            return null;
        }

        try
        {
            var existing = configStore.Load();
            if (existing is { AuthMode: DatabaseAuthMode.SqlLogin, ProtectedSqlPassword: { } secret }
                && string.Equals(existing.Server, Server, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.Database, Database, StringComparison.OrdinalIgnoreCase))
            {
                AddLog("سيتم الاحتفاظ بكلمة مرور حساب البرنامج الحالية.");
                return protector.Unprotect(secret);
            }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or System.Text.Json.JsonException or FormatException)
        {
            logger.LogWarning(ex, "Existing station.json could not be reused; a new app password will be generated");
        }

        return null;
    }

    /// <summary>station.json: Administrators and SYSTEM full control, Users read-only, no inherited entries (architecture §8).</summary>
    private void RestrictConfigFileAccess(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Read, AccessControlType.Allow));
        try
        {
            new FileInfo(path).SetAccessControl(security);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Could not restrict access to {Path}", path);
            AddLog("⚠ تعذّر تقييد صلاحيات ملف الإعداد (شغّل الإعداد كمسؤول).");
        }
    }

    private void AddLog(string line) =>
        System.Windows.Application.Current?.Dispatcher.Invoke(() => Log.Add($"{DateTime.Now:HH:mm:ss}  {line}"));

    private static string DescribeStep(string step) => step switch
    {
        "checking-server" => "فحص الخادم",
        "creating-database" => "إنشاء قاعدة البيانات (Arabic_100_CI_AI)",
        "migrating" => "تطبيق الترحيلات",
        "configuring-database" => "تفعيل READ_COMMITTED_SNAPSHOT",
        "seeding" => "مزامنة الصلاحيات والأدوار",
        "seeding-menu" => "استيراد قائمة الطعام الأولية (أول مرة فقط)",
        "securing" => "إنشاء دور البرنامج وحساب الدخول وقواعد المنع",
        "done" => "تم",
        _ => step,
    };

    private static string DescribeError(Error error) => error.Code switch
    {
        "IAM-008" => "تم إنشاء حساب المدير الأول بالفعل.",
        "VAL-USERNAME" => "اسم المستخدم من 3 إلى 32 حرفًا إنجليزيًا صغيرًا أو أرقامًا أو (. _ -).",
        "VAL-DISPLAYNAME" => "الاسم من 2 إلى 100 حرف.",
        "VAL-PASSWORD" => "كلمة المرور 6 أحرف على الأقل.",
        _ => error.ToString(),
    };

    /// <summary>Prefers the product's own named instance, then SQL Express, then a default instance, then LocalDB.</summary>
    private static string DetectDefaultServer()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL");
            var names = key?.GetValueNames() ?? [];
            if (names.Contains("FISHPOS", StringComparer.OrdinalIgnoreCase))
            {
                return @".\FISHPOS";
            }

            if (names.Contains("SQLEXPRESS", StringComparer.OrdinalIgnoreCase))
            {
                return @".\SQLEXPRESS";
            }

            if (names.Contains("MSSQLSERVER", StringComparer.OrdinalIgnoreCase))
            {
                return ".";
            }
        }
        catch (System.Security.SecurityException)
        {
            // fall through
        }

        return @"(localdb)\MSSQLLocalDB";
    }
}
