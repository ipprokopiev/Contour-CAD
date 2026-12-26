partial class MetalWindow
{
    Point FlatPoint(double x,double y)=>new(patternLeft+x*patternScale,patternBottom-y*patternScale);
    (int owner,int index,Point screen)? CornerAt(Point pos)
    {
        (int,int,Point)? found=null;
        double best=16/sheetTransform.Matrix.M11;
        void Consider(int owner,int index,double x,double y)
        {
            var pt=FlatPoint(x,y);double d=(pt-pos).Length;
            if(d<best){best=d;found=(owner,index,pt);}
        }
        for(int i=0;i<last.Outline.Length;i++)Consider(0,i,last.Outline[i][0],last.Outline[i][1]);
        for(int i=0;i<Spec.Windows.Length;i++)
        {
            var w=Spec.Windows[i];
            for(int j=0;j<4;j++)Consider(i+1,j,w[0]+(j==0||j==3?-1:1)*w[2]/2,w[1]+(j<2?-1:1)*w[3]/2);
        }
        return found;
    }
    void RadiusDialog(int owner,int index)
    {
        var old=Spec.Corners.FirstOrDefault(c=>c[0]==owner && c[1]==index);
        var pane=new StackPanel{Margin=new Thickness(16)};
        var dlg=new Window{Title=T("Закръгляне","Fillet"),Owner=this,Width=305,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=pane,Background=PanelColor,ResizeMode=ResizeMode.NoResize};
        app.StyleWindow(dlg);
        Heading(T("Радиус, mm","Radius, mm"),pane);
        var field=Field(Exact(old?[2]??3),pane);
        Note(pane,T("Въведете 0 за премахване.","Enter 0 to remove."));
        var row=Row(pane);
        double radius=0;
        Tool(row,T("Приложи","Apply"),()=>{
            try{radius=Parse(field);if(radius<0)throw new InvalidDataException();dlg.DialogResult=true;}
            catch{field.BorderBrush=Brushes.Red;field.SelectAll();}
        },true).IsDefault=true;
        Tool(row,T("Отказ","Cancel"),dlg.Close).IsCancel=true;
        dlg.Loaded+=(_,_)=>{field.Focus();field.SelectAll();};
        if(dlg.ShowDialog()!=true)return;
        var list=Spec.Corners.Where(a=>a!=old).ToList();
        if(radius>0)list.Add([owner,index,radius]);
        ChangeSheet(Spec with {Corners=list.ToArray()});
    }
    readonly Dictionary<(int type,int id),Button> elementRows=[];
    void RefreshElements()
    {
        bool editable=!Spec.IsTray && Spec.Angles.Length==0;
        plateSize.Cursor=editable?Cursors.Hand:Cursors.Arrow;
        plateSize.ToolTip=editable?T("Щракнете за размери","Click to resize"):T("Размер на разгъвката","Flat pattern size");
        plateSize.Text=$"{Num(last.Length)} × {Num(SheetWidth)} × {Num(Spec.T)}"+(editable?"   ✎":"");
        elements.Children.Clear();elementRows.Clear();
        void Add(int type,int id,string text)
        {
            var btn=Tool(elements,ToolName(type)+" "+(id+1)+"   ·   "+text,()=>PickElement(type,id));
            btn.FontSize=12;btn.HorizontalContentAlignment=HorizontalAlignment.Left;btn.Padding=new Thickness(6,4,4,4);
            btn.Background=PanelColor;elementRows[(type,id)]=btn;
            if(type==2)return;
            var menu=new ContextMenu();
            var remove=new MenuItem{Header=T("Изтрий","Delete")};
            remove.Click+=(_,_)=>{
                var s=Spec;
                ChangeSheet(type switch{
                    5=>s with {Polygons=s.Polygons.Where((_,i)=>i!=id).ToArray()},
                    6=>s with {Marks=s.Marks.Where((_,i)=>i!=id).ToArray()},
                    7=>s with {Corners=s.Corners.Where((_,i)=>i!=id).ToArray()},
                    _=>RemoveCut(s,type==1?0:type-2,id)});
            };
            menu.Items.Add(remove);btn.ContextMenu=menu;
        }
        for(int i=0;i<last.Bends.Length;i++)
        {
            var b=last.Bends[i];Add(2,i,(Horizontal(b)?"Y ":"X ")+Num(b[0])+"   "+Num(b[3])+"°");
        }
        foreach(int type in new[]{1,3,4,5,6,7})
        {
            var rows=ElementData(type);
            for(int i=0;i<rows.Length;i++)
            {
                var a=rows[i];
                Add(type,i,type==7?"R "+Num(a[2]):type==6?Num(new Vector(a[2]-a[0],a[3]-a[1]).Length)+" mm":
                    $"X {Num(a[0])}  Y {Num(a[1])}"+(type==1?"  Ø"+Num(a[2]):""));
            }
        }
        if(elementRows.Count==0)Note(elements,T("Изберете инструмент отляво.","Select a tool on the left."));
    }
    double[][] ElementData(int type)=>type switch{1=>Spec.Holes,2=>last.Bends,3=>Spec.Slots,4=>Spec.Windows,5=>Spec.Polygons,6=>Spec.Marks,_=>Spec.Corners};
    void PickElement(int type,int id)
    {
        if(running)return;
        EndPlacement();
        if(!flat)ShowResult(last,true);
        foreach(var entry in elementRows)entry.Value.Background=entry.Key==(type,id)?app.Selected:PanelColor;
        var a=ElementData(type)[id];
        if(type==7){RadiusDialog((int)a[0],(int)a[1]);return;}
        if(type==2)
        {
            bool h=Horizontal(a);
            guide.Data=new LineGeometry(h?FlatPoint(a[1],a[0]):FlatPoint(a[0],a[1]),h?FlatPoint(a[2],a[0]):FlatPoint(a[0],a[2]));
            if(id+1<bendPick.Items.Count){bendPick.SelectedIndex=id+1;bendAngle.BringIntoView();}
        }
        else if(type==6)guide.Data=new LineGeometry(FlatPoint(a[0],a[1]),FlatPoint(a[2],a[3]));
        else if(type==5)guide.Data=new EllipseGeometry(FlatPoint(a[0],a[1]),a[2]*patternScale,a[2]*patternScale);
        else{MeasureCut(new(a[0],a[1]),a);pinnedCut=true;}
        status.Text=elementRows[(type,id)].Content.ToString();
    }
    bool SelectFlat(Point pos)
    {
        var p=SheetPoint(pos); double tol=6/(patternScale*sheetTransform.Matrix.M11);
        foreach(var (type,id) in elementRows.Keys.Reverse())
        {
            var a=ElementData(type)[id];
            bool match;
            if(type==7)continue;
            if(type==2)
            {
                bool h=Horizontal(a);
                double along=h?p.X:p.Y;
                match=along>=a[1] && along<=a[2] && Math.Abs((h?p.Y:p.X)-a[0])<tol;
            }
            else if(type==6)
            {
                var start=new Point(a[0],a[1]);var d=new Point(a[2],a[3])-start;
                match=(p-start-d*Math.Clamp(Vector.Multiply(p-start,d)/d.LengthSquared,0,1)).Length<tol;
            }
            else if(type==5)match=(p-new Point(a[0],a[1])).Length<=a[2];
            else match=Math.Abs(p.X-a[0])<=a[2]/2 && Math.Abs(p.Y-a[1])<=a[^1]/2;
            if(match){PickElement(type,id);return true;}
        }
        guide.Data=null;
        foreach(var btn in elementRows.Values)btn.Background=PanelColor;
        return false;
    }
}
