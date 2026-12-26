partial class MetalWindow
{
    readonly Button[] palette=new Button[8];
    readonly StackPanel elements=new(), toolSettings=new();
    readonly TextBlock plateSize=new(){FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4)};
    TextBox polygonSides,polygonRadius;
    int activeTool;
    Point? markStart;
    readonly object dragKey=new();
    string ToolName(int i)=>new[]{T("Избор","Select"),T("Отвор","Hole"),T("Сгъвка","Bend"),T("Прорез","Slot"),
        T("Правоъгълник","Rectangle"),T("Многоъгълник","Polygon"),T("Права линия","Line"),T("Закръгляне","Fillet")}[i];
    void InitSheetPalette()
    {
        var settings=root.Children.OfType<ScrollViewer>().Single(v=>v.Content==options);
        root.Children.Remove(settings);Docked(settings,Dock.Right);
        settings.Content=null;
        var right=new StackPanel{Margin=new Thickness(9,4,9,10)};
        settings.Content=right;settings.Width=302;
        Heading(T("ПЛОЧА  /  mm","PLATE  /  mm"),right);
        plateSize.Foreground=TextColor;right.Children.Add(plateSize);
        plateSize.MouseLeftButtonDown+=(_,_)=>{
            if(running || last==null || Spec.IsTray || Spec.Angles.Length!=0)return;
            var panel=new StackPanel{Margin=new Thickness(16)};
            var dlg=new Window{Title=T("Размер на плочата","Plate size"),Owner=this,Width=320,SizeToContent=SizeToContent.Height,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel,Background=PanelColor,ResizeMode=ResizeMode.NoResize};
            app.StyleWindow(dlg);
            Heading(T("Дължина X, mm","Length X, mm"),panel);var x=Field(Exact(last.Length),panel);
            Heading(T("Ширина Y, mm","Width Y, mm"),panel);var y=Field(Exact(SheetWidth),panel);
            Heading(T("Дебелина, mm","Thickness, mm"),panel);var t=Field(Exact(Spec.T),panel);
            var row=Row(panel);
            MetalSpec next=null;
            Tool(row,T("Приложи","Apply"),()=>{
                try{
                    bool across=Spec.BendAxis=="X";
                    next=Spec with {Runs=[Parse(across?y:x)],Width=Parse(across?x:y),T=Parse(t)};
                    dlg.DialogResult=true;
                }catch(Exception ex){Note(panel,ex.Message);}
            },true).IsDefault=true;
            Tool(row,T("Отказ","Cancel"),dlg.Close).IsCancel=true;
            if(dlg.ShowDialog()==true)ChangeSheet(next);
        };
        Heading(T("ЕЛЕМЕНТИ","ELEMENTS"),right);
        right.Children.Add(new ScrollViewer{Content=elements,MaxHeight=195,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        options.Margin=new Thickness(0,6,0,4);right.Children.Add(options);right.Children.Add(summary);
        var left=new StackPanel{Margin=new Thickness(8,4,8,8)};
        Docked(new ScrollViewer{Content=left,Width=194,Background=PanelColor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Dock.Left);
        Heading(T("ИНСТРУМЕНТИ","TOOLS"),left);
        string[] icons=["Select","Hole","SheetMetal","Slot","Rectangle","Polygon","Line","Fillet"];
        for(int i=0;i<palette.Length;i++)
        {
            int id=i;
            var button=palette[i]=Tool(left,ToolName(i),()=>UseTool(id));
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Padding=new Thickness(8,8,4,8);
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(app.ToolIcon(icons[i],23));
            row.Children.Add(new TextBlock{Text=ToolName(i),Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            button.Content=row;
            Point down=default;
            button.PreviewMouseLeftButtonDown+=(_,e)=>down=e.GetPosition(button);
            button.PreviewMouseMove+=(_,e)=>{
                if(!button.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(button)-down).Length<6)return;
                button.ReleaseMouseCapture();
                if(!flat){UseTool(id);return;}
                DragDrop.DoDragDrop(button,new DataObject("ContourSheetTool",dragKey),DragDropEffects.Copy);
            };


            button.PreviewMouseLeftButtonDown+=(_,_)=>dragTool=id;
        }
        left.Children.Add(toolSettings);
        polygonSides=new TextBox{Text="6",Width=55,Padding=new Thickness(5)};
        polygonRadius=new TextBox{Text="10",Width=70,Padding=new Thickness(5)};
        PaletteState(0);
        host.AllowDrop=true;
        host.DragOver+=(_,e)=>{
            e.Effects=ReferenceEquals(e.Data.GetData("ContourSheetTool"),dragKey)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        host.Drop+=(_,e)=>{
            if(!ReferenceEquals(e.Data.GetData("ContourSheetTool"),dragKey) || running || !flat)return;
            e.Handled=true;
            var pos=e.GetPosition(blank);
            UseTool(dragTool,pos);
        };
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape && activeTool!=0 && distanceInput==null && picking<0){EndPlacement();e.Handled=true;}
        };
    }
    int dragTool;
    void PaletteState(int id)
    {
        if(palette[0]==null)return;
        activeTool=id;markStart=null;
        for(int i=0;i<palette.Length;i++)
        {
            palette[i].Background=i==id?app.Selected:PanelColor;
            palette[i].Foreground=i==id?Accent:TextColor;
        }
        toolSettings.Children.Clear();
        if(id==5)
        {
            Note(toolSettings,T("Страни  /  Радиус, mm","Sides  /  Radius, mm"));
            toolSettings.Children.Add(polygonSides);toolSettings.Children.Add(polygonRadius);
        }
        Note(toolSettings,id switch{
            2=>T("Влачете върху листа. Задайте оста и ъгъла вдясно.","Drag on the sheet. Set axis and angle on the right."),
            5=>T("Посочете центъра на изреза.","Pick the cutout center."),
            6=>T("Начало и край на маркировката. DXF слой MARK.","Pick two points for a marking line. DXF layer MARK."),
            7=>T("Изберете външен ъгъл на листа или ъгъл на правоъгълен изрез.","Pick a convex sheet corner or a rectangular cutout corner."),
            _=>T("Изберете инструмент или го плъзнете върху разгъвката. Esc за избор.","Click a tool or drag it onto the flat pattern. Esc to select.")});
    }
    Point SheetPoint(Point pos)=>PatternPoint(pos,patternLeft,patternBottom,patternScale);
    void UseTool(int id,Point? drop=null)
    {
        if(running)return;
        EndPlacement();
        if(!flat)
        {
            var spec=ReadSpec();
            Compute(Request(spec),res=>{Remember(spec);Spec=spec;ShowResult(res,true);UseTool(id);});
            return;
        }
        if(id==0){if(drop is Point p)SelectFlat(p);return;}
        if(id is 1 or 3 or 4)
        {
            int type=id==1?0:id-2;
            if(drop==null){StartShape(type);return;}
            kind.SelectedIndex=type;
            if(!Synced())return;
            BeginPlacement();PlaceHole(drop.Value,false);return;
        }
        if(id==2)
        {
            if(drop==null){Run("bend",true);return;}
            if(!Synced())return;
            ArmBend();bendPick.SelectedIndex=0;
            var p=SheetPoint(drop.Value);
            if(autoEdge)edgeAxis=Math.Min(p.X,last.Length-p.X)<Math.Min(p.Y,SheetWidth-p.Y)?"Y":"X";
            bendOffset.Text=Exact(Axis=="X"?p.Y:p.X);ApplyBend();return;
        }
        PaletteState(id);host.Cursor=Cursors.Cross;
        if(drop is Point target) PlaceExtra(target);
    }
    bool Synced()
    {
        try
        {
            if(System.Text.Json.JsonSerializer.Serialize(ReadSpec())==System.Text.Json.JsonSerializer.Serialize(Spec))return true;
            status.Text=T("Първо обновете модела.","Update the model first.");
        }
        catch(Exception ex){status.Text=ex.Message;}
        return false;
    }
    void ChangeSheet(MetalSpec next)
    {
        if(!Synced() || running)return;
        var transform=sheetTransform.Matrix;
        Compute(Request(next),res=>{
            EndPlacement();Remember(next);Spec=next;Inputs(next);ShowResult(res,true);sheetTransform.Matrix=transform;
        });
    }
    static MetalSpec RemoveCut(MetalSpec s,int type,int index)
    {
        var next=ReplaceGroup(s,type,Group(s,type).Where((_,i)=>i!=index).ToArray());
        if(type!=2)return next;
        return next with {Corners=s.Corners.Where(a=>a[0]!=index+1).Select(a=>a[0]>index+1?new[]{a[0]-1,a[1],a[2]}:a).ToArray()};
    }
    bool PaletteClick(MouseButtonEventArgs e)
    {
        if(running)return true;
        if(activeTool>=5)
        {
            if(e.ChangedButton==MouseButton.Right){EndPlacement();return true;}
            if(e.ChangedButton==MouseButton.Left){PlaceExtra(e.GetPosition(blank));return true;}
        }
        if(activeTool==0 && e.ChangedButton==MouseButton.Left && distanceInput==null)
            return SelectFlat(e.GetPosition(blank));
        return false;
    }
    bool PaletteMove(Point pos)
    {
        if(activeTool<5 || running || host.IsMouseCaptured)return false;
        var p=SheetPoint(pos);
        if(activeTool==5)
        {
            guide.Data=null;
            if(int.TryParse(polygonSides.Text,out int n) && n>=3 && n<=64 &&
                double.TryParse(polygonRadius.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double r) && r>0 && r<100000)
            {
                var pts=Enumerable.Range(0,n).Select(i=>pos+new Vector(Math.Cos(i*Math.Tau/n),-Math.Sin(i*Math.Tau/n))*(r*patternScale)).ToArray();
                guide.Data=new PathGeometry([new PathFigure(pts[0],[new PolyLineSegment(pts.Skip(1),true)],true)]);
            }
        }
        if(activeTool==6 && markStart is Point a)guide.Data=new LineGeometry(a,pos);
        if(activeTool==7)
        {
            var c=CornerAt(pos);
            guide.Data=c==null?null:new EllipseGeometry(c.Value.screen,6,6);
        }
        status.Text=ToolName(activeTool)+$"   X {Num(p.X)}    Y {Num(p.Y)} mm";
        return true;
    }
    void PlaceExtra(Point pos)
    {
        try
        {
            var p=SheetPoint(pos);
            if(activeTool==7)
            {
                if(CornerAt(pos) is {} c)RadiusDialog(c.owner,c.index);
                else status.Text=T("Посочете ъгъл.","Pick a corner.");
                return;
            }
            if(p.X<0 || p.X>last.Length || p.Y<0 || p.Y>SheetWidth)return;
            if(activeTool==5)
                ChangeSheet(Spec with { Polygons=[..Spec.Polygons,[p.X,p.Y,Parse(polygonRadius),Parse(polygonSides)]] });
            if(activeTool==6)
            {
                if(markStart==null){markStart=pos;return;}
                var a=SheetPoint(markStart.Value);
                if((p-a).Length>.01)ChangeSheet(Spec with {Marks=[..Spec.Marks,[a.X,a.Y,p.X,p.Y]]});
            }
        }
        catch(Exception ex){status.Text=ex.Message;}
    }
}
