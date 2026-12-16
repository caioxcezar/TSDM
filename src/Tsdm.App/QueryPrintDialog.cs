using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record QueryPrintChoice(QueryPageSetup Setup, string? Printer, bool LineNumbers);

internal sealed class QueryPrintDialog : Window
{
    internal QueryPrintDialog(Localizer language, QueryPageSetup setup, bool pageSetup,
        IReadOnlyList<string> printers, bool supportsLineNumbers)
    {
        Name = pageSetup ? "QueryPageSetupDialog" : "QueryPrintDialog";
        Bind(TitleProperty, LocExtension.Bind(language, pageSetup ? "PrintPageSetupTitle" : "PrintTitle"));
        Width = 360;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var paper = new ComboBox { Name = "QueryPrintPaper" };
        paper.Items.Add(Choice("PrintA4"));
        paper.Items.Add(Choice("PrintLetter"));
        paper.SelectedIndex = setup.Letter ? 1 : 0;

        var orientation = new ComboBox { Name = "QueryPrintOrientation" };
        orientation.Items.Add(Choice("PrintPortrait"));
        orientation.Items.Add(Choice("PrintLandscape"));
        orientation.SelectedIndex = setup.Landscape ? 1 : 0;

        var margin = new NumericUpDown
        {
            Minimum = 18,
            Maximum = 144,
            Increment = 6,
            Value = (decimal)setup.Margin,
            FormatString = "0"
        };

        var printer = new ComboBox { Name = "QueryPrintDestination" };
        printer.Items.Add(Choice("PrintSavePdf"));
        foreach (var name in printers)
            printer.Items.Add(new ComboBoxItem { Content = name, Tag = name });
        printer.SelectedIndex = printers.Count > 0 ? 1 : 0;

        var lines = new CheckBox { Name = "QueryPrintLineNumbers" };
        lines.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "PrintIncludeLineNumbers"));
        var confirm = new Button { Name = "QueryPrintConfirm", IsDefault = true, Classes = { "accent" } };
        confirm.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, pageSetup ? "DialogOk" : "PrintContinue"));
        confirm.Click += (_, _) => Close(new QueryPrintChoice(
            new QueryPageSetup(paper.SelectedIndex == 1, orientation.SelectedIndex == 1, (double)(margin.Value ?? 36)),
            (printer.SelectedItem as ComboBoxItem)?.Tag as string, supportsLineNumbers && lines.IsChecked == true));
        var cancel = new Button { IsCancel = true };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "QueryOptionsCancel"));
        cancel.Click += (_, _) => Close();

        var form = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
        if (!pageSetup)
            form.Children.Add(Field("PrintDestination", printer));
        form.Children.Add(Field("PrintPaper", paper));
        form.Children.Add(Field("PrintOrientation", orientation));
        form.Children.Add(Field("PrintMargin", margin));
        if (!pageSetup && supportsLineNumbers)
            form.Children.Add(lines);
        form.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { confirm, cancel }
        });
        Content = form;

        ComboBoxItem Choice(string key)
        {
            var item = new ComboBoxItem();
            item.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            return item;
        }

        Control Field(string key, Control control)
        {
            var caption = new TextBlock();
            caption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
            control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
            return new StackPanel { Spacing = 4, Children = { caption, control } };
        }
    }
}
