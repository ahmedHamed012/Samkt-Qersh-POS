using FishRestaurant.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Application.Settings;

/// <summary>Reads typed settings, falling back to the default when a row is missing or invalid. Not a use case: no authorization.</summary>
public interface ISettingsReader
{
    Task<T> GetAsync<T>(SettingDefinition<T> definition, CancellationToken cancellationToken = default);
}

internal sealed class SettingsReader(ISettingsRepository repository, ILogger<SettingsReader> logger) : ISettingsReader
{
    public async Task<T> GetAsync<T>(SettingDefinition<T> definition, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetAsync(definition.Key, cancellationToken);
        if (row is null)
        {
            return definition.Default;
        }

        if (!definition.IsValid(row.Value))
        {
            logger.LogWarning("Setting {Key} has an invalid stored value; using the default", definition.Key);
            return definition.Default;
        }

        return definition.Parse(row.Value);
    }
}
