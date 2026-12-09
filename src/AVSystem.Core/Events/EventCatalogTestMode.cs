namespace AVSystem.Core.Events;
public static class EventCatalogTestMode
{
    public static bool IsEnabled(bool compiledForTesting, string? setting) =>
        compiledForTesting && string.Equals(setting, "Static", StringComparison.Ordinal);
}
