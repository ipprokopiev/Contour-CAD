partial class MetalWindow
{
    internal record AxisReference(double Value, double Cross);
    readonly AxisReference[] references=new AxisReference[2];
    double[] referenceOwner;
    int picking=-1;
    bool pickOuter;
    internal static AxisReference PickReference(Result sheet,MetalSpec spec,double[] source,int axis,Point cursor,double tolerance,bool outer)
    {
        int j=1-axis;
        double at=axis==0?cursor.X:cursor.Y, cross=axis==0?cursor.Y:cursor.X;
        AxisReference best=null;
        double score=tolerance;
        void Segment(double value,double a,double b)
        {
            double foot=Math.Clamp(cross,Math.Min(a,b),Math.Max(a,b));
            double distance=new Vector(at-value,cross-foot).Length;
            if(distance<=score){score=distance;best=new(value,foot);}
        }
        var contour=sheet.FlatPaths?[0]??sheet.Outline;
        for(int i=0;i<contour.Length;i++)
        {
            var a=contour[i];var b=contour[(i+1)%contour.Length];
            if(Math.Abs(a[axis]-b[axis])<1e-7 && Math.Abs(a[j]-b[j])>1e-7)
                Segment(a[axis],a[j],b[j]);
        }
        foreach(var b in sheet.Bends)
            if(Horizontal(b)==(axis==1))Segment(b[0],b[1],b[2]);
        for(int id=0;id<3;id++)
        foreach(var row in Group(spec,id))
        {
            if(row==source)continue;
            double w=row[2]/2,h=row[^1]/2,r=id==2?0:Math.Min(w,h);
            double dx=Math.Max(0,Math.Abs(cursor.X-row[0])-w+r);
            double dy=Math.Max(0,Math.Abs(cursor.Y-row[1])-h+r);
            if(dx*dx+dy*dy>r*r+1e-8)continue;
            double extent=axis==0?w:h;
            return new(row[axis]+(outer?Math.CopySign(extent,at-row[axis]):0),row[j]);
        }
        return best;
    }
    Vector Gaps(Point p,double[] cut)
    {
        var d=NearestAxes(last,Spec,p,cut);
        if(cut!=null && referenceOwner==cut)
        {
            if(references[0]!=null)d.X=references[0].Value-p.X;
            if(references[1]!=null)d.Y=references[1].Value-p.Y;
        }
        return d;
    }
    void ReferenceMenu(Border box,int axis,double[] cut)
    {
        var menu=new ContextMenu();
        void Option(string caption,Action run)
        {
            var item=new MenuItem{Header=caption};
            item.Click+=(_,_)=>run();
            menu.Items.Add(item);
        }
        void Pick(bool outer)
        {
            picking=axis;pickOuter=outer;host.Cursor=Cursors.Cross;
            distances.Visibility=Visibility.Hidden;
            status.Text=(axis==0?"X · ":"Y · ")+(outer ?
                T("Щракнете върху желаната страна на изрез или линия","Click the desired side of a cutout or a line") :
                T("Изберете ръб, сгъвка или друг изрез за център","Pick an edge, bend or another cutout for its center"))+" · Esc";
        }
        Option(T("Ръб, сгъвка или център на изрез","Edge, bend or cutout center"),()=>Pick(false));
        Option(T("До края на друг изрез","To another cutout edge"),()=>Pick(true));
        Option(T("Автоматично · най-близък","Automatic · nearest"),()=>{
            references[axis]=null;MeasureCut(new(cut[0],cut[1]),cut);pinnedCut=true;
        });
        box.ContextMenu=menu;
        box.PreviewMouseRightButtonDown+=(_,e)=>{e.Handled=true;Open();};
        void Open()
        {
            if(distanceInput!=null || running)return;
            placing=false;StopBend();guide.Data=null;pinnedCut=true;
            menu.PlacementTarget=box;menu.IsOpen=true;
        }
        var arrow=new TextBlock{Text=" ▾ ",Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        arrow.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Open();};
        var text=box.Child;box.Child=null;
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        row.Children.Add(text);row.Children.Add(arrow);box.Child=row;
    }
    void PickAt(Point pos)
    {
        if(measured is not {skip: { } cut} m)return;
        var p=new Point((pos.X-patternLeft)/patternScale,(patternBottom-pos.Y)/patternScale);
        var hit=PickReference(last,Spec,cut,picking,p,7/(patternScale*sheetTransform.Matrix.M11),pickOuter);
        if(hit==null)
        {
            status.Text=picking==0?T("За X посочете вертикален ръб, сгъвка или друг изрез.","For X pick a vertical edge, bend or another cutout."):
                T("За Y посочете хоризонтален ръб, сгъвка или друг изрез.","For Y pick a horizontal edge, bend or another cutout.");
            return;
        }
        references[picking]=hit;
        MeasureCut(m.center,cut);pinnedCut=true;
        status.Text=T("Избран е нов ориентир. Щракнете върху размера за промяна.","Reference selected. Click the value to edit.");
    }
}
