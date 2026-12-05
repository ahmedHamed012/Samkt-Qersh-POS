using System.Reflection;

namespace FishRestaurant.UnitTests.Architecture;

/// <summary>Architecture §2 dependency rule, checked on the compiled assemblies.</summary>
public sealed class LayerTests
{
    private static readonly Assembly Shared = typeof(FishRestaurant.Shared.Results.Result).Assembly;
    private static readonly Assembly Domain = typeof(FishRestaurant.Domain.Identity.User).Assembly;
    private static readonly Assembly Application = typeof(FishRestaurant.Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(FishRestaurant.Infrastructure.DependencyInjection).Assembly;

    [Fact]
    public void Shared_depends_on_nothing_of_ours() => OurReferences(Shared).ShouldBeEmpty();

    [Fact]
    public void Domain_depends_only_on_shared()
    {
        OurReferences(Domain).ShouldBe(["FishRestaurant.Shared"]);
        ThirdPartyReferences(Domain).ShouldBeEmpty();
    }

    [Fact]
    public void Application_does_not_know_infrastructure_or_ui()
    {
        OurReferences(Application).Order().ShouldBe(["FishRestaurant.Domain", "FishRestaurant.Shared"]);
        var references = Application.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        references.ShouldNotContain(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        references.ShouldNotContain(n => n.StartsWith("Microsoft.Data.SqlClient", StringComparison.Ordinal));
        references.ShouldNotContain(n => n == "PresentationFramework");
    }

    [Fact]
    public void Infrastructure_does_not_know_the_ui() =>
        OurReferences(Infrastructure).ShouldNotContain(n => n.EndsWith(".Desktop", StringComparison.Ordinal) || n.EndsWith(".Setup", StringComparison.Ordinal));

    [Fact]
    public void Domain_has_no_persistence_attributes() =>
        Domain.GetTypes()
            .SelectMany(t => t.GetCustomAttributesData().Concat(t.GetProperties().SelectMany(p => p.GetCustomAttributesData())))
            .Select(a => a.AttributeType.Namespace ?? string.Empty)
            .ShouldNotContain(ns => ns.StartsWith("System.ComponentModel.DataAnnotations", StringComparison.Ordinal) || ns.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));

    [Fact]
    public void Desktop_view_models_depend_only_on_application_contracts()
    {
        var desktop = typeof(FishRestaurant.Desktop.ViewModels.ViewModelBase).Assembly;
        var offenders = desktop.GetTypes()
            .Where(t => t.Namespace == "FishRestaurant.Desktop.ViewModels")
            .SelectMany(t => t.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(f => f.FieldType))
                .Select(type => (Owner: t.Name, Type: type)))
            .Where(x => x.Type.Assembly == Infrastructure || (x.Type.Namespace ?? string.Empty).StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
            .Select(x => $"{x.Owner} -> {x.Type.FullName}")
            .Distinct()
            .ToList();
        offenders.ShouldBeEmpty();
    }

    private static List<string> OurReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("FishRestaurant.", StringComparison.Ordinal)).ToList();

    private static List<string> ThirdPartyReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => !n.StartsWith("FishRestaurant.", StringComparison.Ordinal) && !n.StartsWith("System", StringComparison.Ordinal) && n != "netstandard" && n != "mscorlib")
            .ToList();
}
