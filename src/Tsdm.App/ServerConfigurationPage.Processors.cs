using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class ServerConfigurationPage
{
    internal static ServerConfigurationPage CreateProcessors(Localizer language, ServerConfigurationModel model)
    {
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesProcessorsPage", ServerConfigurationNames.ProcessorsPage)
        {
            _validate = () => model.ValidateProcessors(key => language[key])
        };
        var processors = page.Group("ServerPropertiesEnableProcessors");
        var automatic = Automatic("ServerProcessorAutomatic", "ServerPropertiesAutomaticProcessorAffinity");
        var automaticIo = Automatic("ServerIoAutomatic", "ServerPropertiesAutomaticIoAffinity");

        var rows = new StackPanel { Name = "ServerProcessorAffinityGrid", Spacing = 2 };
        rows.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerPropertiesEnableProcessors"));
        var scroller = new ScrollViewer
        {
            Content = rows,
            MaxHeight = 230,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        processors.Children.Add(scroller);

        var rendered = new List<(CheckBox Processor, CheckBox Io, IReadOnlyList<ServerLogicalProcessor> Cpus)>();
        ServerProcessorTopology? topology = null;
        var initialized = false;
        page._sync.Add(() =>
        {
            if (!initialized || !ReferenceEquals(topology, model.ProcessorTopology))
            {
                initialized = true;
                topology = model.ProcessorTopology;
                BuildRows();
            }

            var running = page.ShowsRunningValues;
            automatic.IsChecked = model.ProcessorAutomatic(running);
            automaticIo.IsChecked = model.IoAutomatic(running);
            automatic.IsEnabled = !running && model.CanEditProcessorAffinity;
            automaticIo.IsEnabled = !running && model.CanEditIoAffinity;
            foreach (var (processor, io, cpus) in rendered)
            {
                processor.IsEnabled = !running && model.CanEditProcessorAffinity && automatic.IsChecked != true;
                io.IsEnabled = !running && model.CanEditIoAffinity && automaticIo.IsChecked != true;
                processor.IsChecked = cpus.Count == 0 ? null : Summarize(cpus, cpu => model.ProcessorSelected(cpu, running));
                io.IsChecked = cpus.Count == 0 || topology?.SupportsIoAffinity != true
                    ? null : Summarize(cpus, cpu => model.IoSelected(cpu, running));
            }
        });

        automatic.IsCheckedChanged += (_, _) =>
        {
            if (page._syncing || page.ShowsRunningValues)
                return;
            model.SetAutomaticProcessors(automatic.IsChecked == true);
            page.Refresh();
        };
        automaticIo.IsCheckedChanged += (_, _) =>
        {
            if (page._syncing || page.ShowsRunningValues)
                return;
            model.SetAutomaticIo(automaticIo.IsChecked == true);
            page.Refresh();
        };

        var threads = page.Group("ServerPropertiesThreads");
        page.AddNumber(threads, "ServerMaxWorkerThreads", "ServerPropertiesMaxWorkerThreads", ServerConfigurationNames.MaxWorkerThreads);
        return page;

        CheckBox Automatic(string name, string key)
        {
            var check = new CheckBox { Name = name };
            check.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            processors.Children.Add(check);
            return check;
        }

        void BuildRows()
        {
            rows.Children.Clear();
            rendered.Clear();
            rows.Children.Add(Row(page.Label("ServerPropertiesProcessorHeading"),
                page.Label("ServerPropertiesProcessorAffinity"), page.Label("ServerPropertiesIoAffinity")));
            var all = topology?.Processors ?? [];
            AddRow(language["ServerPropertiesAllProcessors"], all, "All", 0);
            foreach (var group in all.GroupBy(cpu => cpu.NumaNode))
            {
                var id = group.Key.ToString(CultureInfo.InvariantCulture);
                AddRow(language.Format("ServerPropertiesNumaNode", group.Key), group.ToArray(), "Node" + id, 10);
                foreach (var cpu in group)
                    AddRow(language.Format("ServerPropertiesProcessorId", cpu.Id), [cpu],
                        cpu.Id.ToString(CultureInfo.InvariantCulture), 24);
            }
        }

        void AddRow(string title, IReadOnlyList<ServerLogicalProcessor> cpus, string suffix, int indent)
        {
            var name = new TextBlock
            {
                Text = title,
                Margin = new Thickness(indent, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var processor = Affinity("ServerProcessorAffinity" + suffix, "ServerPropertiesProcessorAffinity");
            var io = Affinity("ServerProcessorIo" + suffix, "ServerPropertiesIoAffinity");
            processor.IsCheckedChanged += (_, _) => Select(processor, model.SetProcessorSelected);
            io.IsCheckedChanged += (_, _) => Select(io, model.SetIoSelected);
            rows.Children.Add(Row(name, processor, io));
            rendered.Add((processor, io, cpus));

            CheckBox Affinity(string controlName, string key)
            {
                var check = new CheckBox { Name = controlName, HorizontalAlignment = HorizontalAlignment.Center };
                AutomationProperties.SetName(check, language.Format("ServerPropertiesProcessorAccessible", title, language[key]));
                return check;
            }

            void Select(CheckBox check, Action<int, bool> edit)
            {
                if (page._syncing || page.ShowsRunningValues || !check.IsEnabled)
                    return;
                foreach (var cpu in cpus)
                    edit(cpu.Id, check.IsChecked == true);
                page.Refresh();
            }
        }
    }

    private static bool? Summarize(IEnumerable<ServerLogicalProcessor> processors, Func<ServerLogicalProcessor, bool> isSelected)
    {
        var flags = processors.Select(isSelected).Distinct().Take(2).ToArray();
        return flags.Length == 1 ? flags[0] : null;
    }

    private static Grid Row(Control title, Control processor, Control io)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 6 };
        SetColumn(processor, 1);
        SetColumn(io, 2);
        row.Children.AddRange([title, processor, io]);
        return row;
    }
}
