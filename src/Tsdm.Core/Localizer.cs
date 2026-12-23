using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace Tsdm.Core;

/// <summary>Resolves UI text and notifies bindings after a language change on the UI thread.</summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private readonly CultureInfo _systemCulture;
    private readonly ResourceManager[] _resources;
    private readonly Action<string>? _log;

    /// <summary>The languages TSDM ships strings for, in the order the Options picker lists them (ADR-0002).</summary>
    public static IReadOnlyList<string> ShippedLanguages { get; } = [English.Name, "pt-BR"];

    public static ResourceManager CoreStrings { get; } = new("Tsdm.Core.Strings", typeof(Localizer).Assembly);

    public Localizer(CultureInfo systemCulture, Action<string>? log = null, params ResourceManager[] viewResources)
    {
        _systemCulture = systemCulture;
        _log = log;
        _resources = [.. viewResources, CoreStrings];
    }

    public CultureInfo Culture { get; private set; } = English;
    public bool IsRightToLeft => Culture.TextInfo.IsRightToLeft;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => GetString(key) ?? throw new MissingManifestResourceException(key);

    public string? GetString(string key)
    {
        foreach (var resource in _resources)
        {
            if (resource.GetString(key, Culture) is { } text)
                return text;
        }
        return null;
    }

    public static string CoreText(string key, params object?[] arguments) =>
        string.Format(CultureInfo.InvariantCulture, CoreStrings.GetString(key, CultureInfo.CurrentUICulture)!, arguments);

    public string Format(string key, params object?[] arguments) =>
        string.Format(CultureInfo.InvariantCulture, this[key], arguments);

    public void SelectLanguage(string? language)
    {
        var isSystem = string.Equals(language, SettingsStore.Language.DefaultValue, StringComparison.Ordinal);
        CultureInfo? requested = isSystem ? _systemCulture : ParseCulture(language);
        var culture = requested is not null && Supports(requested) ? requested : English;
        if (!isSystem && !Equals(requested, culture))
            _log?.Invoke(string.Format(CultureInfo.InvariantCulture,
                CoreStrings.GetString("UnknownLanguage", English)!, language));

        CultureInfo.CurrentUICulture = culture;
        if (Equals(Culture, culture))
            return;

        Culture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRightToLeft)));
    }

    /// <summary>The picker choice for a saved <c>environment.language</c>: <c>system</c>, or the shipped
    /// language whose strings a regional or unsupported value ends up using.</summary>
    public static string ShippedLanguageFor(string? language)
    {
        if (string.Equals(language, SettingsStore.Language.DefaultValue, StringComparison.Ordinal))
            return SettingsStore.Language.DefaultValue;
        for (var candidate = ParseCulture(language); candidate is not null && !Equals(candidate, CultureInfo.InvariantCulture);
            candidate = candidate.Parent)
        {
            if (ShippedLanguages.Contains(candidate.Name, StringComparer.OrdinalIgnoreCase))
                return candidate.Name;
        }
        return English.Name;
    }

    private bool Supports(CultureInfo culture)
    {
        for (var candidate = culture; !Equals(candidate, CultureInfo.InvariantCulture); candidate = candidate.Parent)
        {
            if (Equals(candidate, English) ||
                _resources.Any(resource => HasTranslation(resource, candidate)))
                return true;
        }
        return false;
    }

    private static bool HasTranslation(ResourceManager resource, CultureInfo culture)
    {
        // ResourceManager can cache the neutral set under a requested culture after falling back.
        var exact = resource.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return exact != null && !ReferenceEquals(exact,
            resource.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false));
    }

    private static CultureInfo? ParseCulture(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return null;
        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
