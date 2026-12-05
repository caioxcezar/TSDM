using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal static class MenuShortcut
{
    internal static void Set(MenuItem item, Localizer language, string resourceKey, KeyChord? shortcut)
    {
        item.InputGesture = KeyStrokeAdapter.ToKeyGesture(shortcut);
        if (shortcut is not { } chord || item.InputGesture != null)
        {
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, resourceKey));
            item.ClearValue(AutomationProperties.NameProperty);
            return;
        }

        var label = new TextBlock();
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        var shortcutText = chord.Second is { } second
            ? language.Format("MenuShortcutChord", chord.First.Format(), second.Format())
            : chord.First.Format();
        item.Header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { label, new TextBlock { Text = shortcutText } }
        };
        item.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, resourceKey));
    }
}
