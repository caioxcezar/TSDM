using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Execute Stored Procedure dialog (OE-004 §6.8): a grid of the procedure's parameters with
/// Parameter, Data Type, Output Parameter, Pass Null Value and Value columns. OK returns the edited rows.</summary>
internal sealed class ExecuteProcedureDialog : Window
{
    private static readonly string[] HeaderKeys =
    [
        "ExecuteProcedureParameterHeader",
        "ExecuteProcedureDataTypeHeader",
        "ExecuteProcedureOutputHeader",
        "ExecuteProcedurePassNullHeader",
        "ExecuteProcedureValueHeader"
    ];

    public ExecuteProcedureDialog(Localizer language, string displayName, IReadOnlyList<ExecuteProcedureParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(parameters);

        Name = "ExecuteProcedureDialog";
        Width = 720;
        MinWidth = 480;
        Height = 420;
        MinHeight = 240;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = language.Format("ExecuteProcedureTitle", displayName);
        Rows = parameters.Select(parameter => new ExecuteProcedureParameterValue(parameter)).ToArray();

        var grid = new Grid
        {
            Name = "ExecuteProcedureParameters",
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,*"),
            Margin = new Thickness(4)
        };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < HeaderKeys.Length; column++)
        {
            var header = new TextBlock
            {
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(6, 4),
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Bind(TextBlock.TextProperty, LocExtension.Bind(language, HeaderKeys[column]));
            Grid.SetColumn(header, column);
            grid.Children.Add(header);
        }

        for (var index = 0; index < Rows.Count; index++)
        {
            var row = Rows[index];
            var parameter = row.Parameter;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var gridRow = index + 1;

            AddCell(grid, gridRow, 0, new TextBlock { Text = parameter.Name });
            AddCell(grid, gridRow, 1, new TextBlock { Text = parameter.DataType });
            AddCell(grid, gridRow, 2, new TextBlock
            {
                Text = language[parameter.IsOutput ? "ExecuteProcedureOutputYes" : "ExecuteProcedureOutputNo"]
            });

            var value = new TextBox
            {
                Name = "Value_" + parameter.Name,
                MinWidth = 160,
                IsEnabled = row.CanEditValue
            };
            AutomationProperties.SetName(value, language.Format("ExecuteProcedureValueName", parameter.Name));
            value.TextChanged += (_, _) => row.Value = value.Text ?? string.Empty;

            var passNull = new CheckBox
            {
                Name = "PassNull_" + parameter.Name,
                IsChecked = false,
                IsEnabled = !parameter.IsTableType,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            AutomationProperties.SetName(passNull, language.Format("ExecuteProcedurePassNullName", parameter.Name));
            passNull.IsCheckedChanged += (_, _) =>
            {
                row.PassNull = passNull.IsChecked == true;
                value.IsEnabled = row.CanEditValue;
            };

            AddCell(grid, gridRow, 3, passNull);
            AddCell(grid, gridRow, 4, value);
        }

        var parametersLabel = new TextBlock { Margin = new Thickness(0, 0, 0, 4) };
        parametersLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ExecuteProcedureParametersLabel"));

        Control body = grid;
        if (Rows.Count == 0)
        {
            var empty = new TextBlock
            {
                Name = "ExecuteProcedureNoParameters",
                Margin = new Thickness(6),
                TextWrapping = TextWrapping.Wrap
            };
            empty.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ExecuteProcedureNoParameters"));
            body = new StackPanel { Children = { grid, empty } };
        }

        var scroller = new ScrollViewer
        {
            Content = body,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = scroller
        };

        var okButton = new Button
        {
            Name = "Ok",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            Classes = { "accent" }
        };
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += (_, _) => Close(Rows);

        var cancelButton = new Button
        {
            Name = "Cancel",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Click += (_, _) => Close(null);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0),
            Children = { okButton, cancelButton }
        };

        var layout = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(parametersLabel, DockSide.Top);
        DockPanel.SetDock(actions, DockSide.Bottom);
        layout.Children.Add(parametersLabel);
        layout.Children.Add(actions);
        layout.Children.Add(frame);
        Content = layout;
    }

    /// <summary>The editable rows in declaration order; the dialog result on OK.</summary>
    public IReadOnlyList<ExecuteProcedureParameterValue> Rows { get; }

    private static void AddCell(Grid grid, int row, int column, Control control)
    {
        control.Margin = new Thickness(6, 3);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
