partial class MetalWindow
{
    readonly Canvas distances = new();
    TextBox distanceInput;
    bool pinnedCut;
    internal static MetalSpec MoveCut(MetalSpec spec,double[] cut,int axis,double gap,double value)
    {
        if(!double.IsFinite(value) || value<=0 || !double.IsFinite(gap))
            throw new InvalidDataException("Положителен размер / Positive distance required");
        for(int id=0;id<3;id++)
        {
            var rows=Group(spec,id);
            int i=Array.IndexOf(rows,cut);
            if(i<0)continue;
            var copy=rows.ToArray();
            copy[i]=cut.ToArray();
            copy[i][axis]=cut[axis]+gap-(gap==0 ? -value : Math.CopySign(value,gap));
            return ReplaceGroup(spec,id,copy);
        }
        throw new InvalidDataException("Изберете изрез / Select a cutout");
    }
    void EditDistance(Border box,double[] cut,int axis,double gap)
    {
        if(running || distanceInput!=null)return;
        pinnedCut=true;
        placing=false; StopBend(); host.Cursor=null; guide.Data=null;
        string initial=Math.Abs(gap).ToString("0.######");
        var field=distanceInput=new TextBox { Text=initial,Width=100,
            Padding=new Thickness(4,2,4,2),Background=Brushes.White,Foreground=Brushes.Black,
            BorderBrush=box.Background,BorderThickness=new Thickness(2),FontSize=14 };
        box.Child=field;
        status.Text=T("Размер от центъра в mm · Enter за преместване · Esc за отказ","Distance from center in mm · Enter to move · Esc to cancel");
        field.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){ e.Handled=true; MeasureCut(new Point(cut[0],cut[1]),cut); pinnedCut=true; return; }
            if(e.Key!=Key.Enter && e.Key!=Key.Tab)return;
            e.Handled=true;
            bool nextAxis=e.Key==Key.Tab;
            try
            {
                if(System.Text.Json.JsonSerializer.Serialize(ReadSpec())!=System.Text.Json.JsonSerializer.Serialize(Spec))
                    throw new InvalidDataException(T("Първо обновете модела.","Update the model first."));
                if(field.Text==initial)
                {
                    MeasureCut(new Point(cut[0],cut[1]),cut); pinnedCut=true;
                    if(nextAxis)OpenDistance(1-axis);
                    return;
                }
                var next=MoveCut(Spec,cut,axis,gap,Parse(field));
                int id=Enumerable.Range(0,3).First(k=>Group(Spec,k).Contains(cut));
                var moved=Group(next,id)[Array.IndexOf(Group(Spec,id),cut)];
                var zoom=sheetTransform.Matrix;
                Compute(Request(next),res=>{
                    Remember(next); Spec=next;
                    fields[new[]{"holes","slots","windows"}[id]].Text=RowsText(Group(next,id));
                    ShowResult(res,true); sheetTransform.Matrix=zoom;
                    referenceOwner=moved;
                    MeasureCut(new Point(moved[0],moved[1]),moved); pinnedCut=true;
                    status.Text=$"X {Num(moved[0])}   Y {Num(moved[1])} mm   ·   "+T("Щракнете върху размер за промяна","Click a dimension to edit");
                    if(nextAxis) Dispatcher.InvokeAsync(()=>OpenDistance(1-axis));
                },ex=>{
                    status.Text=ex.Message;
                    Dispatcher.InvokeAsync(()=>{field.Focus();field.SelectAll();});
                });
            }
            catch(Exception ex){status.Text=ex.Message;field.SelectAll();}
        };
        Dispatcher.InvokeAsync(()=>{if(distanceInput==field){field.Focus();field.SelectAll();}});
    }
    internal void OpenDistance(int axis)
    {
        if(measured is not {skip: { } cut} m)return;
        var box=distances.Children.OfType<Border>().ElementAtOrDefault(axis);
        if(box==null)return;
        var d=Gaps(m.center,cut);
        EditDistance(box,cut,axis,axis==0?d.X:d.Y);
    }
    (Point center,double[] skip)? measured;
    internal static Vector NearestAxes(Result sheet,MetalSpec spec,Point p,double[] skip=null)
    {
        double Axis(bool y)
        {
            int k=y?1:0, j=1-k;
            double at=y?p.Y:p.X, cross=y?p.X:p.Y, best=double.PositiveInfinity;
            void Consider(double pos)
            {
                if(Math.Abs(pos-at)<Math.Abs(best)) best=pos-at;
            }
            var paths=sheet.FlatPaths??[sheet.Outline];
            for(int pathId=0;pathId<paths.Length;pathId++)
            {
            if(pathId>0 && pathId<=spec.Windows.Length && ReferenceEquals(spec.Windows[pathId-1],skip))continue;
            var contour=paths[pathId];
            for(int i=0;i<contour.Length;i++)
            {
                var a=contour[i]; var b=contour[(i+1)%contour.Length];
                if(a[j]==b[j])continue;
                double u=(cross-a[j])/(b[j]-a[j]);
                if(u>=0 && u<=1)Consider(a[k]+u*(b[k]-a[k]));
            }
            }
            foreach(var b in sheet.Bends)
                if(Horizontal(b)==y && cross>=b[1] && cross<=b[2])Consider(b[0]);
            for(int type=0;type<3;type++)
            foreach(var cut in Group(spec,type))
            {
                if(ReferenceEquals(skip,cut) || (type==2 && paths.Length>spec.Windows.Length))continue;
                double w=cut[2]/2,h=cut[^1]/2;
                double radius=type==2?0:Math.Min(w,h);
                double transverse=y?w:h, along=y?h:w;
                double offset=Math.Abs(cross-cut[j]);
                if(offset>transverse)continue;
                // Intersection with the straight portion or the circular end of a slot.
                double d=Math.Max(0,offset-transverse+radius);
                double reach=along-radius+Math.Sqrt(Math.Max(0,radius*radius-d*d));
                Consider(cut[k]-reach);Consider(cut[k]+reach);
            }
            return best;
        }
        return new Vector(Axis(false),Axis(true));
    }
    void ClearDistances()
    {
        if(picking>=0){picking=-1; distances.Visibility=Visibility.Visible; host.Cursor=null;}
        pinnedCut=false; distanceInput=null; measured=null; distances.Children.Clear();
    }
    bool HoverCut(Point pos)
    {
        var p=PatternPoint(pos,patternLeft,patternBottom,patternScale);
        foreach(var cut in Spec.Holes.Concat(Spec.Slots).Concat(Spec.Windows))
        {
            if(Math.Abs(p.X-cut[0])>cut[2]/2 || Math.Abs(p.Y-cut[1])>cut[^1]/2)continue;
            if(measured?.skip!=cut) MeasureCut(new Point(cut[0],cut[1]),cut);
            return true;
        }
        return false;
    }
    internal void MeasureCut(Point p,double[] skip=null)
    {
        ClearDistances();
        if(!flat || p.X<0 || p.Y<0 || p.X>last.Length || p.Y>SheetWidth)return;
        if(referenceOwner!=skip){referenceOwner=skip; Array.Clear(references);}
        var gap=Gaps(p,skip);
        if(!double.IsFinite(gap.X+gap.Y))return;
        measured=(p,skip);
        double z=sheetTransform.Matrix.M11;
        var center=new Point(patternLeft+p.X*patternScale,patternBottom-p.Y*patternScale);
        Canvas.SetLeft(distances,center.X); Canvas.SetTop(distances,center.Y);
        distances.RenderTransform=new ScaleTransform(1/z,1/z);
        void Draw(bool vertical,double mm)
        {
            var color=Paint(vertical?"#08765B":"#BC490E");
            double span=mm*patternScale*z*(vertical?-1:1);
            Point At(double a,double b)=>vertical?new Point(b,a):new Point(a,b);
            void Line(Point a,Point b)
            {
                distances.Children.Add(new System.Windows.Shapes.Line { X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,Stroke=color,StrokeThickness=1.6,IsHitTestVisible=false });
            }
            if(skip!=null && references[vertical?1:0] is { } target)
            {
                double offset=(target.Cross-(vertical?p.X:p.Y))*patternScale*z*(vertical?1:-1);
                var marker=At(span,offset);
                distances.Children.Add(new System.Windows.Shapes.Line {X1=At(span,0).X,Y1=At(span,0).Y,X2=marker.X,Y2=marker.Y,Stroke=color,StrokeThickness=1,StrokeDashArray=new DoubleCollection{4,3},IsHitTestVisible=false});
                var dot=new System.Windows.Shapes.Ellipse{Width=9,Height=9,Stroke=color,Fill=Brushes.White,StrokeThickness=2,IsHitTestVisible=false};
                Canvas.SetLeft(dot,marker.X-4.5);Canvas.SetTop(dot,marker.Y-4.5);distances.Children.Add(dot);
            }
            Line(new Point(),At(span,0));
            Line(At(span,-5),At(span,5));
            Line(At(span,0),At(span-Math.Sign(span)*Math.Min(6,Math.Abs(span)/2),-3));
            Line(At(span,0),At(span-Math.Sign(span)*Math.Min(6,Math.Abs(span)/2),3));
            var label=new TextBlock { Text=(vertical?"Y  ":"X  ")+Math.Abs(mm).ToString("0.##")+" mm",
                FontWeight=FontWeights.SemiBold,FontSize=13,Foreground=Brushes.White,Padding=new Thickness(6,2,6,2) };
            var box=new Border { Background=color,CornerRadius=new CornerRadius(4),Child=label };
            box.IsHitTestVisible=skip!=null;
            if(skip!=null)
            {
                box.Cursor=Cursors.Hand;
                box.ToolTip=T("Клик за размер · ▾ за избор на ориентир","Click to edit · ▾ to choose reference");
                ReferenceMenu(box,vertical?1:0,skip);
                box.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;OpenDistance(vertical?1:0);};
            }
            box.Measure(new Size(999,999));
            double w=box.DesiredSize.Width,h=box.DesiredSize.Height;
            double x=vertical?(gap.X<0?10:-w-10):Math.Clamp(span/2,-110,110)-w/2;
            double y=vertical?Math.Clamp(span/2,-90,90)-h/2:(gap.Y>0?12:-h-12);
            Canvas.SetLeft(box,x);Canvas.SetTop(box,y);distances.Children.Add(box);
        }
        Draw(false,gap.X);Draw(true,gap.Y);
    }
}
