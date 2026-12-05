using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Identity;

/// <summary>A permission row. Codes are defined in code (Application <c>Permissions</c>) and synchronised into the DB.</summary>
public sealed class Permission : Entity<int>
{
    private Permission()
    {
        Code = string.Empty;
        DescriptionAr = string.Empty;
    }

    public Permission(string code, string descriptionAr)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Code = code;
        DescriptionAr = descriptionAr;
    }

    public string Code { get; private set; }

    public string DescriptionAr { get; private set; }

    public void Describe(string descriptionAr) => DescriptionAr = descriptionAr;
}
