using System.Windows.Controls.Primitives;
partial class MetalWindow
{
    readonly Canvas lipLayer = new();
    ComboBox lipDirection;
    TextBox dragAngle;
    Point ProjectWall(double[] h,int i)
    {
        var d = new Point3D(h[i],h[i+1],h[i+2])-focus;
        var right = Vector3D.CrossProduct(cam.LookDirection,cam.UpDirection);
        double scale = host.ActualWidth/cam.Width;
        return new Point(host.ActualWidth/2+scale*Vector3D.DotProduct(d,right),
                         host.ActualHeight/2-scale*Vector3D.DotProduct(d,cam.UpDirection));
    }
    void PositionLips()
    {
        foreach(Thumb dot in lipLayer.Children)
        {
            var p=ProjectWall((double[])dot.Tag,1);
            Canvas.SetLeft(dot,p.X-9); Canvas.SetTop(dot,p.Y-9);
        }
    }
    double[] ReadReturns(int id,bool angles)
    {
        List<double> result=[];
        if (angles) result.Add(Parse(fields[$"angle{id}_0"]));
        if (Parse(fields["lip"+id])!=0)
            for(int j=1;fields.TryGetValue($"extra{id}_{j}",out var box);j++)
            {
                double size=Parse(box);
                if(size==0) break;
                result.Add(angles ? Parse(fields[$"angle{id}_{j}"]) : size);
            }
        return result.ToArray();
    }
    internal static MetalSpec SetReturn(MetalSpec m,int id,int level,double value,double angle)
    {
        var lips=m.Lips.ToArray();
        var extra=m.ExtraLips.ToArray();
        var angles=m.LipAngles.ToArray();
        if(level==0) lips[id]=value;
        if(value==0) extra[id]=extra[id].Take(Math.Max(0,level-1)).ToArray();
        else if(level>0)
        {
            var list=extra[id].ToList();
            if(level>list.Count) list.Add(value); else list[level-1]=value;
            extra[id]=list.ToArray();
        }
        angles[id]=Enumerable.Range(0,extra[id].Length+1).Select(j=>j==level ? angle : m.LipAngles[id][j]).ToArray();
        return m with { Lips=lips, ExtraLips=extra, LipAngles=angles };
    }
    void BuildLips()
    {
        lipLayer.Children.Clear();
        if (flat || frame || !Spec.IsTray || last.WallHandles==null) return;
        foreach(var h in last.WallHandles)
        {
            int id=(int)h[0], level=(int)h[7];
            var sizes=new[]{Spec.Lips[id]}.Concat(Spec.ExtraLips[id]).ToArray();
            double current=sizes.ElementAtOrDefault(level);
            double available=level==0 ? Spec.Flanges[id][0] : Math.Abs(sizes[level-1]);
            double angle=level<Spec.LipAngles[id].Length ? Spec.LipAngles[id][level] : 90;
            var dot = new Thumb { Width=18,Height=18,Tag=h,Cursor=Cursors.Hand,
                ToolTip=T("Влачи за борд","Drag for return")+" · "+(level+1)+" · "+Num(current)+" mm" };
            var style=new FrameworkElementFactory(typeof(Border));
            style.SetValue(Border.BackgroundProperty,Paint(level==0 ? "#EB690F" : "#008661"));
            style.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            style.SetValue(Border.BorderBrushProperty,Brushes.White);
            style.SetValue(Border.BorderThicknessProperty,new Thickness(2));
            dot.Template=new ControlTemplate(typeof(Thumb)){VisualTree=style};
            lipLayer.Children.Add(dot);
            Point origin=default;
            double value=0;
            bool moved=false;
            dot.DragStarted+=(_,_)=>{
                origin=Mouse.GetPosition(host); moved=false; value=current;
                try
                {
                    if(current==0) angle=Parse(dragAngle);
                    if(angle<1 || angle>179) throw new InvalidDataException(T("Изберете ъгъл от 1° до 179°.","Choose an angle from 1° to 179°."));
                }
                catch(Exception ex){dot.CancelDrag(); Error(ex);}
            };
            dot.DragDelta+=(_,_)=>{
                var motion=Mouse.GetPosition(host)-origin;
                if (!moved && motion.Length<3) return;
                moved=true;
                var p=ProjectWall(h,1);
                var down=ProjectWall(h,4)-p;
                if (down.Length<.15*host.ActualWidth/cam.Width) down=new Vector(0,host.ActualWidth/cam.Width);
                double delta=Vector.Multiply(motion,down)/down.LengthSquared;
                double ba=Spec.Table.FirstOrDefault(r=>r[0]==angle)?[1] ?? Math.PI*angle/180*(Spec.R+Spec.T*Spec.K);
                double start=Math.Abs(current);
                double max=available-ba-.1;
                double size=Math.Clamp(Math.Round(start+delta,1),0,Math.Max(0,Math.Floor(max*10)/10));
                value=size*(current!=0 ? Math.Sign(current) : lipDirection.SelectedIndex==0 ? 1 : -1);
                var pos=p+down*(size-start);
                Canvas.SetLeft(dot,pos.X-9); Canvas.SetTop(dot,pos.Y-9);
                status.Text=T("Борд ","Return ")+(level+1)+" · "+Num(angle)+"° · "+Num(value)+" mm   ·   "+T("Оставаща права ","Remaining run ")+Num(available-(size>0 ? size+ba : 0))+" mm";
            };
            dot.DragCompleted+=(_,e)=>{
                PositionLips();
                if (e.Canceled || !moved || running) return;
                try
                {
                    if (System.Text.Json.JsonSerializer.Serialize(ReadSpec())!=System.Text.Json.JsonSerializer.Serialize(Spec))
                        throw new InvalidDataException(T("Първо обновете модела.","Update the model first."));
                    if (value==0 && current==0)
                        throw new InvalidDataException(T("Влачете към предната сгъвка. Нужна е дължина за радиуса.","Drag toward the base. Allow room for the bend radius."));
                    var next=SetReturn(Spec,id,level,value,angle);
                    Compute(Request(next),res=>{
                        Remember(next); Spec=next; Inputs(next); ShowResult(res,false);
                    });
                }
                catch(Exception ex){Error(ex);}
            };
        }
    }
}
