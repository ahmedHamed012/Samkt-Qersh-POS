using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;
using FluentValidation;

namespace FishRestaurant.Application.Catalog;

/// <summary>Option groups (FR-CAT-05) and raw-fish preparation methods with their fixed fees (FR-CAT-08, D-02).</summary>
public sealed class MenuOptionsService(
    IAuthorizationService authorization,
    ICatalogRepository catalog,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser,
    IValidator<SaveOptionGroupCommand> optionGroupValidator,
    IValidator<SavePreparationMethodCommand> preparationValidator)
{
    public async Task<IReadOnlyList<OptionGroupDto>> ListOptionGroupsAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var groups = await catalog.ListOptionGroupsAsync(cancellationToken);
        return groups
            .OrderBy(g => g.SortOrder).ThenBy(g => g.NameAr, StringComparer.CurrentCulture)
            .Select(g => new OptionGroupDto(
                g.Id,
                g.NameAr,
                g.IsRequired,
                g.MaxSelect,
                g.SortOrder,
                g.IsActive,
                g.Options.OrderBy(o => o.SortOrder).Select(o => new OptionDto(o.Id, o.NameAr, o.PriceDelta, o.IsActive)).ToList(),
                g.RowVersion))
            .ToList();
    }

    public async Task<Result<int>> SaveOptionGroupAsync(SaveOptionGroupCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.Manage);
        var validation = await optionGroupValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        if (await catalog.OptionGroupNameExistsAsync(command.NameAr.Trim(), command.Id, cancellationToken))
        {
            return DomainErrors.Catalog.DuplicateName;
        }

        if (command.Id is not { } id)
        {
            var created = new OptionGroup(command.NameAr, command.IsRequired, command.MaxSelect, command.SortOrder);
            created.SetActive(command.IsActive);
            for (var i = 0; i < command.Options.Count; i++)
            {
                var input = command.Options[i];
                created.AddOption(input.NameAr, input.PriceDelta, i).SetActive(input.IsActive);
            }

            return await unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    catalog.Add(created);
                    await unitOfWork.SaveChangesAsync(ct);
                    audit.Record(AuditActions.OptionGroupCreated, nameof(OptionGroup), created.Id, newValues: Snapshot(created));
                    await unitOfWork.SaveChangesAsync(ct);
                    return created.Id;
                },
                cancellationToken);
        }

        var group = await catalog.GetOptionGroupAsync(id, cancellationToken);
        if (group is null)
        {
            return DomainErrors.Catalog.OptionGroupNotFound;
        }

        if (command.RowVersion is { Length: > 0 } rowVersion)
        {
            unitOfWork.ExpectVersion(group, rowVersion);
        }

        var before = Snapshot(group);
        group.Update(command.NameAr, command.IsRequired, command.MaxSelect, command.SortOrder);
        group.SetActive(command.IsActive);
        var kept = new HashSet<Option>();
        for (var i = 0; i < command.Options.Count; i++)
        {
            var input = command.Options[i];
            Option option;
            if (input.Id is { } optionId)
            {
                option = group.Options.FirstOrDefault(o => o.Id == optionId)!;
                if (option is null)
                {
                    return DomainErrors.Catalog.OptionGroupNotFound;
                }

                option.Update(input.NameAr, input.PriceDelta, i);
            }
            else
            {
                option = group.AddOption(input.NameAr, input.PriceDelta, i);
            }

            option.SetActive(input.IsActive);
            kept.Add(option);
        }

        // Options removed in the editor are deactivated: past order lines still name them.
        foreach (var option in group.Options.Where(o => !kept.Contains(o)))
        {
            option.SetActive(false);
        }

        audit.Record(AuditActions.OptionGroupUpdated, nameof(OptionGroup), group.Id, before, Snapshot(group));
        var saved = await unitOfWork.TrySaveAsync(cancellationToken);
        return saved.IsSuccess ? group.Id : saved.Error;
    }

    public async Task<IReadOnlyList<PreparationMethodDto>> ListPreparationMethodsAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var methods = await catalog.ListPreparationMethodsAsync(cancellationToken);
        return methods
            .OrderBy(m => m.Kind).ThenBy(m => m.SortOrder).ThenBy(m => m.NameAr, StringComparer.CurrentCulture)
            .Select(m => new PreparationMethodDto(m.Id, m.NameAr, m.Kind, m.FixedFeePerOrder, m.RequiresKitchen, m.SortOrder, m.IsActive, m.RowVersion))
            .ToList();
    }

    public async Task<Result<int>> SavePreparationMethodAsync(SavePreparationMethodCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.Manage);
        var validation = await preparationValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        if (await catalog.PreparationMethodNameExistsAsync(command.NameAr.Trim(), command.Id, cancellationToken))
        {
            return DomainErrors.Catalog.DuplicateName;
        }

        if (command.Id is not { } id)
        {
            var created = new PreparationMethod(command.NameAr, command.Kind, command.Fee, command.RequiresKitchen, command.SortOrder);
            created.SetActive(command.IsActive);
            return await unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    catalog.Add(created);
                    await unitOfWork.SaveChangesAsync(ct);
                    audit.Record(AuditActions.PreparationMethodCreated, nameof(PreparationMethod), created.Id, newValues: Snapshot(created));
                    await unitOfWork.SaveChangesAsync(ct);
                    return created.Id;
                },
                cancellationToken);
        }

        var method = await catalog.GetPreparationMethodAsync(id, cancellationToken);
        if (method is null)
        {
            return DomainErrors.Catalog.PreparationMethodNotFound;
        }

        if (method.FixedFeePerOrder != command.Fee)
        {
            authorization.Demand(Permissions.Catalog.PriceManage);
        }

        if (command.RowVersion is { Length: > 0 } rowVersion)
        {
            unitOfWork.ExpectVersion(method, rowVersion);
        }

        var before = Snapshot(method);
        var oldFee = method.FixedFeePerOrder;
        method.Update(command.NameAr, command.Kind, command.RequiresKitchen, command.SortOrder);
        method.SetActive(command.IsActive);
        if (method.ChangeFee(command.Fee, clock.UtcNow, currentUser.UserId))
        {
            audit.Record(AuditActions.PreparationFeeChanged, nameof(PreparationMethod), method.Id, new { Fee = oldFee }, new { Fee = command.Fee });
        }

        audit.Record(AuditActions.PreparationMethodUpdated, nameof(PreparationMethod), method.Id, before, Snapshot(method));
        var saved = await unitOfWork.TrySaveAsync(cancellationToken);
        return saved.IsSuccess ? method.Id : saved.Error;
    }

    private static object Snapshot(OptionGroup g) => new
    {
        g.NameAr,
        g.IsRequired,
        g.MaxSelect,
        g.SortOrder,
        g.IsActive,
        Options = g.Options.Select(o => new { o.NameAr, o.PriceDelta, o.IsActive }).ToList(),
    };

    private static object Snapshot(PreparationMethod m) => new { m.NameAr, Kind = m.Kind.ToString(), m.FixedFeePerOrder, m.RequiresKitchen, m.SortOrder, m.IsActive };
}
