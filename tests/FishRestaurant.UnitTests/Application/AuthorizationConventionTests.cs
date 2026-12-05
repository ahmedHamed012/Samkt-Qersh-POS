using System.Reflection;
using FishRestaurant.Application;
using FishRestaurant.Application.Security;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FishRestaurant.UnitTests.Application;

/// <summary>
/// ADR-008: every public method of every Application <c>*Service</c> demands authorization as its first act.
/// Each method is invoked with no logged-in user; it must throw <see cref="AuthorizationException"/>
/// without touching any dependency. Methods marked <see cref="AllowAnonymousAttribute"/> are exempt.
/// </summary>
public sealed class AuthorizationConventionTests
{
    private static readonly Assembly ApplicationAssembly = typeof(DependencyInjection).Assembly;

    public static TheoryData<string> ServiceMethods()
    {
        var data = new TheoryData<string>();
        foreach (var method in GuardedMethods())
        {
            data.Add($"{method.DeclaringType!.Name}.{method.Name}");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ServiceMethods))]
    public async Task Method_demands_authorization_before_doing_anything(string serviceMethod)
    {
        var method = GuardedMethods().Single(m => $"{m.DeclaringType!.Name}.{m.Name}" == serviceMethod);
        var state = new SessionState();
        var substitutes = new List<object>();
        var service = Construct(method.DeclaringType!, state, substitutes);
        var args = method.GetParameters().Select(DefaultFor).ToArray();

        var thrown = await Record.ExceptionAsync(async () =>
        {
            try
            {
                if (method.Invoke(service, args) is Task task)
                {
                    await task;
                }
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                throw ex.InnerException;
            }
        });

        thrown.ShouldBeOfType<AuthorizationException>($"{serviceMethod} must call Demand/DemandAuthenticated first");
        foreach (var substitute in substitutes)
        {
            substitute.ReceivedCalls().ShouldBeEmpty($"{serviceMethod} touched a dependency before authorizing");
        }
    }

    [Fact]
    public void Convention_covers_the_phase_1_services()
    {
        var services = GuardedMethods().Select(m => m.DeclaringType!.Name).Distinct().ToList();
        services.ShouldContain("UserAdministrationService");
        services.ShouldContain("RoleAdministrationService");
        services.ShouldContain("SettingsService");
        services.ShouldContain("AuthenticationService");
        services.ShouldContain("ManagerOverrideService");
    }

    [Fact]
    public void Anonymous_methods_are_only_the_known_entry_points()
    {
        var anonymous = ServiceTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();
        anonymous.ShouldBe(
        [
            "AuthenticationService.LoginAsync",
            "BootstrapService.CreateFirstManagerAsync",
            "BootstrapService.NeedsFirstManagerAsync",
            "PlatformStatusService.CheckSchemaAsync",
            "StationStartupService.IdentifyAsync",
        ]);
    }

    private static IEnumerable<Type> ServiceTypes() =>
        ApplicationAssembly.GetTypes().Where(t => t is { IsPublic: true, IsClass: true, IsAbstract: false } && t.Name.EndsWith("Service", StringComparison.Ordinal));

    private static IEnumerable<MethodInfo> GuardedMethods() =>
        ServiceTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => !m.IsSpecialName && m.GetCustomAttribute<AllowAnonymousAttribute>() is null);

    private static object Construct(Type type, SessionState state, List<object> substitutes)
    {
        var constructor = type.GetConstructors().Single();
        var args = constructor.GetParameters().Select(p =>
        {
            if (p.ParameterType == typeof(SessionState))
            {
                return state;
            }

            if (p.ParameterType == typeof(IAuthorizationService))
            {
                return new AuthorizationService(state, state, NullLogger<AuthorizationService>.Instance);
            }

            if (p.ParameterType == typeof(ICurrentUser) || p.ParameterType == typeof(ICurrentStation))
            {
                return state;
            }

            if (p.ParameterType.IsInterface)
            {
                var substitute = Substitute.For([p.ParameterType], []);
                substitutes.Add(substitute);
                return substitute;
            }

            throw new InvalidOperationException($"Add a test double for {p.ParameterType} ({type.Name}).");
        });
        return constructor.Invoke(args.ToArray());
    }

    private static object? DefaultFor(ParameterInfo parameter)
    {
        if (parameter.HasDefaultValue)
        {
            return parameter.DefaultValue;
        }

        return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
    }
}
