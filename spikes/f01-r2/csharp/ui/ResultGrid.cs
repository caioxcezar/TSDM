using Avalonia.Automation;
using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

sealed class ResultGrid : DockPanel {
    record Row(int Number,string?[] Cells);
    readonly List<Row> data=[];
    readonly ListBox list=new(){SelectionMode=SelectionMode.Single};
    readonly List<double> widths=[];
    readonly List<ColumnDefinition> headers=[];
    readonly List<WeakReference<Grid>> visible=[];
    (int row,int col) anchor,head;
    readonly int columns;
    public ResultGrid(string[] names) {
        AutomationProperties.SetName(list, "Result rows");
        Height=240; columns=names.Length;
        var header=new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition(52,GridUnitType.Pixel));
        for(int i=0;i<names.Length;i++){
            int column=i;
            widths.Add(Math.Clamp(names[i].Length*9+35,90,260));
            var def=new ColumnDefinition(widths[i],GridUnitType.Pixel);headers.Add(def);header.ColumnDefinitions.Add(def);
            var label=new TextBlock{Text=names[i],Margin=new Thickness(4,0)};
            label.PointerPressed+=(_,e)=>{Select(0,column,false);head=(data.Count-1,column);e.Handled=true;list.Focus();};
            var handle=new Thumb{Width=5,HorizontalAlignment=HorizontalAlignment.Right,Cursor=new Cursor(StandardCursorType.SizeWestEast)};
            AutomationProperties.SetName(handle, $"Resize column {i+1} {names[i]}");
            handle.DragDelta+=(sender,e)=>{
                widths[column]=Math.Max(45,widths[column]+e.Vector.X);
                def.Width=new GridLength(widths[column]);
                visible.RemoveAll(w=>!w.TryGetTarget(out _));
                foreach(var w in visible)if(w.TryGetTarget(out var g))g.ColumnDefinitions[column+1].Width=def.Width;
            };
            Grid.SetColumn(label,i+1);Grid.SetColumn(handle,i+1);header.Children.Add(label);header.Children.Add(handle);
        }
        SetDock(header,Avalonia.Controls.Dock.Top);Children.Add(header);
        list.ItemTemplate=new FuncDataTemplate<Row>((row,_)=>row==null ? new Border() : MakeRow(row));
        list.KeyDown+=async(_,e)=>{
            if(e.KeyModifiers!=KeyModifiers.Control)return;
            if(e.Key==Key.A){anchor=(0,0);head=(data.Count-1,columns-1);e.Handled=true;}
            if(e.Key==Key.C && data.Count>0){
                var text=string.Join("\n",data.Skip(Math.Min(anchor.row,head.row)).Take(Math.Abs(anchor.row-head.row)+1)
                    .Select(r=>string.Join("\t",r.Cells.Skip(Math.Min(anchor.col,head.col)).Take(Math.Abs(anchor.col-head.col)+1).Select(s=>s??"NULL"))));
                if(TopLevel.GetTopLevel(this)?.Clipboard is {} clip)await clip.SetTextAsync(text);
                e.Handled=true;
            }
        };
        Children.Add(list);
    }
    void Select(int row,int col,bool extend){head=(row,col);if(!extend)anchor=head;}
    Grid MakeRow(Row row){
        var grid=new Grid();visible.Add(new WeakReference<Grid>(grid));
        grid.ColumnDefinitions.Add(new ColumnDefinition(52,GridUnitType.Pixel));
        var num=new TextBlock{Text=row.Number.ToString(),Margin=new Thickness(3,0)};
        num.PointerPressed+=(_,_)=>{Select(row.Number-1,0,false);head=(row.Number-1,columns-1);};
        grid.Children.Add(num);
        for(int c=0;c<columns;c++){
            int column=c;var value=row.Cells[c];grid.ColumnDefinitions.Add(new ColumnDefinition(widths[c],GridUnitType.Pixel));
            var cell=new TextBlock{Text=(value??"NULL").Replace('\n',' ').Replace('\r',' ').Replace('\t',' '),TextTrimming=TextTrimming.CharacterEllipsis,Padding=new Thickness(3,0)};
            if(value==null){cell.Background=Brushes.LightYellow;cell.Foreground=Brushes.Black;}
            cell.PointerPressed+=(_,e)=>Select(row.Number-1,column,e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            cell.PointerEntered+=(_,e)=>{if(e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed)head=(row.Number-1,column);};
            Grid.SetColumn(cell,c+1);grid.Children.Add(cell);
        }
        return grid;
    }
    public void Append(string?[] cells){var row=new Row(data.Count+1,cells);data.Add(row);list.Items.Add(row);}
    public void ScrollToLast(){if(data.Count>0)list.ScrollIntoView(data.Count-1);}
}
