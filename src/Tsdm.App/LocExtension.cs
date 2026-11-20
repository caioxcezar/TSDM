using Avalonia;
using Avalonia.Data;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class LocExtension(string key)
{
    public Binding ProvideValue() =>
        Bind(((DesktopApp)Application.Current!).Language, key);

    internal static Binding Bind(Localizer language, string key) =>
        new($"[{key}]") { Source = language, Mode = BindingMode.OneWay };
}
