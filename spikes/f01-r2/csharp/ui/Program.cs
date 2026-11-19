using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using ISegment = AvaloniaEdit.Document.ISegment;
using AvaloniaEdit.Highlighting.Xshd;
using AvaloniaEdit.Highlighting;
using Dock.Avalonia.Controls;
using Dock.Avalonia.Themes.Fluent;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Dock.Controls.ProportionalStackPanel;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Xml;
using AOrientation = Avalonia.Layout.Orientation;

class App : Application {
    [STAThread]
    static void Main(string[] args) {
        var builder=AppBuilder.Configure<App>().UsePlatformDetect();
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))builder=builder.UseWayland().With(new WaylandPlatformOptions { AppId="org.tsdm.TSDM" });
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"))) {
            DockSettings.UseManagedWindows = true;
            DockSettings.UseFloatingDockAdorner = false;
            DockSettings.UsePinnedDockWindow = false;
        }
        builder.StartWithClassicDesktopLifetime(args);
    }
    public override void Initialize() {
        Styles.Add(new FluentTheme());
        Styles.Add(new DockFluentTheme());
        // The Fluent templates render these controls as icons without text content.
        foreach (var (part, label) in new[] {
            ("PART_MenuButton", "Tool window menu"), ("PART_PinButton", "Toggle auto-hide"),
            ("PART_CloseButton", "Close pane"), ("PART_MaximizeRestoreButton", "Maximize or restore pane"),
            ("PART_ExpandCollapseChevron", "Expand or collapse item")
        }) {
            Styles.Add(new Style(s => s.Is<Button>().Name(part)) {
                Setters = { new Setter(AutomationProperties.NameProperty, label) }
            });
        }
        Styles.Add(new Style(s => s.OfType<ProportionalStackPanelSplitter>()) {
            Setters = { new Setter(AutomationProperties.NameProperty, "Resize dock panes") }
        });
        Styles.Add(new Style(s => s.OfType<ContentPresenter>().Name("PART_ClosePresenter").Descendant().OfType<Button>()) {
            Setters = { new Setter(AutomationProperties.NameProperty, "Close document") }
        });
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://TSDM/")) { Source=new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml") });
        RequestedThemeVariant = Environment.GetEnvironmentVariable("TSDM_THEME")=="dark" ? ThemeVariant.Dark : ThemeVariant.Light;
    }
    public override void OnFrameworkInitializationCompleted() {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow=new Shell();
        base.OnFrameworkInitializationCompleted();
    }
}

class LayoutFactory(Control explorer, Control document, Control properties) : Factory {
    public override IRootDock CreateLayout() {
        ToolDock Side(string title, Control content, Alignment align) {
            var tool=new Tool { Id=title,Title=title,Content=content };
            return new ToolDock { Id=title+"Dock",Alignment=align,Proportion=.21,ActiveDockable=tool,VisibleDockables=CreateList<IDockable>(tool) };
        }
        var doc=new Document { Id="query",Title="Query.sql",Content=document };
        var docs=new DocumentDock { Id="documents",ActiveDockable=doc,VisibleDockables=CreateList<IDockable>(doc) };
        var main=new ProportionalDock { Orientation=Dock.Model.Core.Orientation.Horizontal,ActiveDockable=docs,VisibleDockables=CreateList<IDockable>(
            Side("Object Explorer",explorer,Alignment.Left),new ProportionalDockSplitter(),docs,new ProportionalDockSplitter(),Side("Properties",properties,Alignment.Right)) };
        var root=(RootDock)CreateRootDock();root.ActiveDockable=main;root.VisibleDockables=CreateList<IDockable>(main);return root;
    }
}

class Shell : Window {
    readonly TextEditor editor=new() { ShowLineNumbers=true,FontSize=14,Text="SELECT TOP (100) *\nFROM TsdmSpike.dbo.Mixed;" };
    readonly TextBlock status=new(){Text="Ready",Margin=new Thickness(8,3)};
    readonly StackPanel results=new();
    readonly TreeView tree=new();
    readonly Button stop=new(){Content="Stop",IsEnabled=false};
    CancellationTokenSource? running,loading;
    bool chord;
    public Shell(){
        Title="TSDM";Width=1280;Height=800;
        if(Environment.GetEnvironmentVariable("TSDM_SCROLL")=="1"){Width=1920;Height=1080;}
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("TSDM.Sql.xshd");
        using var xml=XmlReader.Create(stream!);
        editor.SyntaxHighlighting=HighlightingLoader.Load(xml,HighlightingManager.Instance);
        editor.Options.HighlightCurrentLine=true;
        AutomationProperties.SetName(editor, "SQL editor");
        AutomationProperties.SetName(editor.TextArea, "Query text");
        AutomationProperties.SetName(tree, "Object Explorer");
        var root=new DockPanel();
        var menu=new Menu();
        AutomationProperties.SetName(menu, "Main menu");
        foreach (var (title,items) in new (string,string[])[]{
            ("_File",["New Query","Open","Save"]),("_Edit",["Undo","Redo","Copy"]),("_View",["Object Explorer","Properties"]),
            ("_Query",["Execute","Cancel"]),("_Git",["Changes"]),("_Project",["Add New Item"]),("_Tools",["Options"]),("_Extensions",["Manage Extensions"]),("_Window",["New Window"]),("_Help",["About TSDM"])}){
            var group=new MenuItem{Header=title};
            foreach(var name in items){var item=new MenuItem{Header=name};if(name=="New Query"){
                    item.Header="New";var query=new MenuItem{Header="Query"};query.Click+=(_,_)=>editor.Text="";item.Items.Add(query);
                }
                if(name=="Execute")item.Click+=async(_,_)=>await Execute();group.Items.Add(item);}
            menu.Items.Add(group);
        }
        DockPanel.SetDock(menu,Avalonia.Controls.Dock.Top);root.Children.Add(menu);
        var toolbar=new StackPanel{Orientation=AOrientation.Horizontal,Spacing=6,Margin=new Thickness(6,3)};
        Button Button(string name,Action act){var b=new Button{Content=name};b.Click+=(_,_)=>act();return b;}
        var execute=Button("Execute",async()=>await Execute());ToolTip.SetTip(execute,"Execute this document");
        stop.Click+=(_,_)=>running?.Cancel();ToolTip.SetTip(stop,"Stop the active query");
        toolbar.Children.Add(execute);toolbar.Children.Add(stop);
        toolbar.Children.Add(Button("Theme",()=>{var app=Application.Current!;app.RequestedThemeVariant=app.ActualThemeVariant==ThemeVariant.Dark?ThemeVariant.Light:ThemeVariant.Dark;}));
        DockPanel.SetDock(toolbar,Avalonia.Controls.Dock.Top);root.Children.Add(toolbar);
        DockPanel.SetDock(status,Avalonia.Controls.Dock.Bottom);root.Children.Add(status);
        var split=new Grid{RowDefinitions=new RowDefinitions("*,5,*")};split.Children.Add(editor);
        var divider=new GridSplitter{ResizeDirection=Avalonia.Controls.GridResizeDirection.Rows};AutomationProperties.SetName(divider, "Resize editor and results");Grid.SetRow(divider,1);split.Children.Add(divider);
        var gridScroll=new ScrollViewer{Content=results,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(gridScroll, "Query results");Grid.SetRow(gridScroll,2);split.Children.Add(gridScroll);
        var exp=new DockPanel();
        var tools=new StackPanel{Orientation=AOrientation.Horizontal};
        tools.Children.Add(Button("Refresh",async()=>await Refresh()));tools.Children.Add(Button("Stop",()=>loading?.Cancel()));
        DockPanel.SetDock(tools,Avalonia.Controls.Dock.Top);exp.Children.Add(tools);exp.Children.Add(tree);
        var factory=new LayoutFactory(exp,split,new TextBlock{Text="Connection\nsql2022",Margin=new Thickness(8)});
        string stateDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"tsdm-spike2");
        string layoutPath=Path.Combine(stateDir,"layout.json");
        var serializer=new Dock.Model.Avalonia.Json.AvaloniaDockSerializer();
        IRootDock layout=factory.CreateLayout();
        if(File.Exists(layoutPath)){
            try{
                var saved=serializer.Deserialize<RootDock>(File.ReadAllText(layoutPath));
                if(saved!=null){RestoreContent(saved);layout=saved;}
            }catch(Exception ex){status.Text="Layout restore: "+ex.Message;}
        }
        void RestoreContent(IDockable dockable){
            if(dockable is Document d)d.Content=split;
            if(dockable is Tool t)t.Content=t.Id=="Object Explorer"?exp:new TextBlock{Text="Connection\nsql2022"};
            if(dockable is IDock dock && dock.VisibleDockables!=null)foreach(var child in dock.VisibleDockables)RestoreContent(child);
        }
        factory.InitLayout(layout);
        Closing+=(_,_)=>{
            try{
                Directory.CreateDirectory(stateDir);
                var tmp=layoutPath+"."+Environment.ProcessId;
                File.WriteAllText(tmp,serializer.Serialize((RootDock)layout));File.Move(tmp,layoutPath,true);
            }catch(Exception ex){Console.Error.WriteLine("Layout save: "+ex.Message);}
        };
        root.Children.Add(new DockControl{Factory=factory,Layout=layout});Content=root;
        KeyDown+=async(_,e)=>{
            if(e.Key==Key.F5){e.Handled=true;await Execute();}
            if(e.KeyModifiers==KeyModifiers.Control && e.Key==Key.K){chord=true;status.Text="Ctrl+K, waiting for second key";e.Handled=true;}
            else if(chord && e.Key==Key.C){editor.Document.Insert(0,"-- ");chord=false;status.Text="Commented";e.Handled=true;}
            if(e.KeyModifiers==KeyModifiers.Control && e.Key==Key.Space){
                var suggestions=new CompletionWindow(editor.TextArea);
                foreach(var word in new[]{"SELECT","FROM","WHERE","ORDER BY"})suggestions.CompletionList.CompletionData.Add(new Keyword(word));
                suggestions.Show();e.Handled=true;
            }
        };
        if(Environment.GetEnvironmentVariable("TSDM_SQL") is {} path) editor.Text=File.ReadAllText(path);
        Opened+=async(_,_)=>{
            if(Environment.GetEnvironmentVariable("TSDM_E2")=="1"){await Bench();Close();return;}
            await Refresh();
            if(Environment.GetEnvironmentVariable("TSDM_SCROLL")=="1")editor.Text="SELECT * FROM TsdmSpike.dbo.Mixed";
            if(Environment.GetEnvironmentVariable("TSDM_RUN")=="1")await Execute();
        };
    }
    async Task Bench(){
        foreach(var n in new[]{10000,100000}){
            editor.Text=Environment.GetEnvironmentVariable("TSDM_EDITOR_CORPUS") is {} dir ? File.ReadAllText(Path.Combine(dir,n+".sql")) : string.Concat(Enumerable.Repeat("SELECT 1;\n",n));editor.CaretOffset=0;editor.ScrollToHome();
            await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
            var samples=new List<double>();
            for(int i=0;i<50;i++){
                var watch=Stopwatch.StartNew();editor.Document.Insert(0,"a");
                editor.TextArea.TextView.EnsureVisualLines();
                UpdateLayout();
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            samples.Sort();Console.WriteLine($"{n} lines, p95 {samples[47]:F3} ms");
        }
    }
    async Task Query(string sql,Action<JsonElement> receive,CancellationToken token){
        var start=new ProcessStartInfo(Environment.GetEnvironmentVariable("TSDM_QUERY")??throw new Exception("Set TSDM_QUERY")){
            RedirectStandardOutput=true,RedirectStandardInput=true,UseShellExecute=false};
        start.ArgumentList.Add("C");
        using var p=Process.Start(start)!;
        using var registration=token.Register(()=>{if(!p.HasExited)p.Kill(true);});
        await p.StandardInput.WriteAsync(sql);p.StandardInput.Close();
        int delivered=0;
        while(await p.StandardOutput.ReadLineAsync(token) is {} line){using var d=JsonDocument.Parse(line);receive(d.RootElement);if(++delivered%256==0)await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);}
        await p.WaitForExitAsync(token);
        if(p.ExitCode!=0)throw new Exception("Query process exited "+p.ExitCode);
    }
    async Task Refresh(){
        loading?.Cancel();var source=new CancellationTokenSource();loading=source;
        tree.Items.Clear();
        try{await Query("SELECT name FROM sys.databases ORDER BY name",e=>{
            if(e.GetProperty("ev").GetString()!="row")return;
            var name=e.GetProperty("cells")[0].GetString()!;
            var item=new TreeViewItem{Header=name};AutomationProperties.SetName(item, name);item.Items.Add("Tables");
            item.PropertyChanged+=async(_,change)=>{
                if(change.Property!=TreeViewItem.IsExpandedProperty || !item.IsExpanded || item.Items.Count!=1 || !Equals(item.Items[0],"Tables"))return;
                item.Items.Clear();
                try{await Query("SELECT name FROM ["+name.Replace("]","]]")+"].sys.tables ORDER BY name",row=>{
                    if(row.GetProperty("ev").GetString()=="row")item.Items.Add(row.GetProperty("cells")[0].GetString());
                },source.Token);}catch(Exception ex){status.Text=ex.Message;}
            };
            tree.Items.Add(item);
        },source.Token);}catch(Exception ex){status.Text=ex.Message;}
    }
    async Task Execute(){
        if(running!=null)return;running=new();stop.IsEnabled=true;results.Children.Clear();
        try{
            ResultGrid? rows=null; int count=0;
            var scrolling=Environment.GetEnvironmentVariable("TSDM_SCROLL")=="1";
            List<double> frames=[]; TimeSpan? previous=null;
            void Frame(TimeSpan now){
                if(running==null)return;
                if(count>0 && previous.HasValue){frames.Add((now-previous.Value).TotalMilliseconds);rows?.ScrollToLast();}
                previous=now;RequestAnimationFrame(Frame);
            }
            if(scrolling)RequestAnimationFrame(Frame);
            await Query(editor.Text,e=>{
                switch(e.GetProperty("ev").GetString()){
                case "columns":
                    if(rows!=null){
                        var above=rows;var splitter=new Thumb{Height=5,Cursor=new Cursor(StandardCursorType.SizeNorthSouth)};
                        AutomationProperties.SetName(splitter, "Resize result set");
                        splitter.DragDelta+=(_,args)=>above.Height=Math.Max(45,above.Height+args.Vector.Y);
                        results.Children.Add(splitter);
                    }
                    rows=new ResultGrid(e.GetProperty("cols").EnumerateArray().Select(c=>c.GetProperty("name").GetString()??"").ToArray());
                    results.Children.Add(rows);break;
                case "row": rows?.Append(e.GetProperty("cells").EnumerateArray().Select(c=>c.GetString()).ToArray());count++;break;
                case "error":status.Text=e.GetProperty("text").GetString();break;
                }
            },running.Token);status.Text=$"Finished · {count} rows";
            if(scrolling && frames.Count>0){frames.Sort();Console.Error.WriteLine($"G1 rows={count} frames={frames.Count} p95={frames[(int)Math.Ceiling(.95*frames.Count)-1]:F3} ms peak={Process.GetCurrentProcess().PeakWorkingSet64}");}
        }catch(Exception ex){status.Text=ex.Message;}finally{running.Dispose();running=null;stop.IsEnabled=false;}
    }
}


sealed class Keyword(string text) : ICompletionData {
    public Avalonia.Media.IImage? Image => null;
    public string Text => text;
    public object Content => text;
    public object Description => text;
    public double Priority => 0;
    public void Complete(TextArea area, ISegment segment, EventArgs args) => area.Document.Replace(segment,text);
}
