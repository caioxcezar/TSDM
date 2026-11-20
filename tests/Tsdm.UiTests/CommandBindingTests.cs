using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class CommandBindingTests
{
    [AvaloniaFact]
    public void F07_MenuToolbarAndKeyBindingShareScopedEnabledState()
    {
        var window = new MainWindow();
        var execute = window.Commands["Query.Execute"];
        var button = new Button { Content = "Execute", Command = execute };
        var item = new MenuItem { Header = "Execute", Command = execute };
        var menu = new Menu { Items = { item } };
        window.Content = new StackPanel { Children = { menu, button } };
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F5), Command = execute });
        window.Show();
        try
        {
            Assert.False(button.IsEffectivelyEnabled);
            Assert.False(item.IsEffectivelyEnabled);
            var editor = new CommandScope();
            int calls = 0;
            bool ready = true;
            editor.Register("Query.Execute", () => calls++, () => ready);
            var focusTarget = new TextBox();
            focusTarget.SetValue(MainWindow.CommandScopeProperty, editor);
            Assert.IsType<StackPanel>(window.Content).Children.Add(focusTarget);
            window.UpdateLayout();
            Assert.True(focusTarget.Focus());
            Assert.True(button.IsEffectivelyEnabled);
            Assert.True(item.IsEffectivelyEnabled);
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(1, calls);

            ready = false;
            window.Commands.Refresh();
            Assert.False(button.IsEffectivelyEnabled);
            Assert.False(item.IsEffectivelyEnabled);
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(1, calls);
        }
        finally
        {
            window.Close();
        }
    }
}
