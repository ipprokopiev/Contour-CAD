partial class Studio
{
    internal sealed partial class Pull
    {
        readonly double[][][][] regions;
        readonly Button pickButton;
        int[] selectedRegions=[];
        DockPanel picker;
        Point[] RegionPoints(int id)=>regions[id].SelectMany(r=>r).Select(p=>new Point(p[0],p[1])).ToArray();
        internal void SelectRegions(int[] ids)
        {
            Host.Children.Remove(picker); picker=null;
            selectedRegions=ids;
            pickButton.Content=T("Области","Profiles")+" · "+ids.Length+T("   Промени","   Change");
            loop=ids.SelectMany(RegionPoints).ToArray();
            var box=Rect.Empty;
            foreach(var p in loop) box.Union(p);
            center=new Point(box.X+box.Width/2,box.Y+box.Height/2);
            tool=null; ghostMesh=null; fitted=false;
            Change();
        }
        void OpenPicker()
        {
            if(picker!=null)return;
            var chosen=selectedRegions.ToHashSet();
            picker=new DockPanel { Background=ui.StagePaint };
            Host.Children.Add(picker);
            var paths=new List<System.Windows.Shapes.Path>();
            var menu=new WrapPanel { Margin=new Thickness(10) };
            DockPanel.SetDock(menu,Dock.Top); picker.Children.Add(menu);
            var ok=ui.Btn(menu,T("Изтегли","Extrude"),()=>SelectRegions(chosen.Order().ToArray()),true);
            ui.Btn(menu,T("Изчисти","Clear"),()=>{chosen.Clear(); PaintCells();});
            if(selectedRegions.Length>0) ui.Btn(menu,T("Назад","Back"),()=>{Host.Children.Remove(picker);picker=null;});
            menu.Children.Add(new TextBlock { Text=T("Влачи за височина · Ctrl за няколко области","Drag for height · Ctrl for multiple profiles"),Foreground=ui.Ink,Margin=new Thickness(12),VerticalAlignment=VerticalAlignment.Center });
            var box=Rect.Empty;
            foreach(var e in original.Items)box.Union(e.Bounds);
            double scale=800/Math.Max(box.Width,box.Height);
            Point Map(double[] p)=>new(10+(p[0]-box.Left)*scale,10+(box.Bottom-p[1])*scale);
            var canvas=new Canvas {Width=box.Width*scale+20,Height=box.Height*scale+20};
            picker.Children.Add(new Viewbox { Child=canvas, Margin=new Thickness(28) });

            void PaintCells()
            {
                ok.IsEnabled=chosen.Count>0;
                ok.Content=T("Изтегли","Extrude")+" · "+chosen.Count;
                for(int i=0;i<paths.Count;i++)
                    paths[i].Fill=B(chosen.Contains(i)?"#A30791EB":paths[i].IsMouseOver?"#605ABCF8":"#244890CA");
            }
            for(int i=0;i<regions.Length;i++)
            {
                int id=i;
                var shape=new PathGeometry {FillRule=FillRule.EvenOdd};
                foreach(var ring in regions[i])
                    shape.Figures.Add(new PathFigure(Map(ring[0]),[new PolyLineSegment(ring.Skip(1).Select(Map),true)],true));
                var path=new System.Windows.Shapes.Path { Data=shape, Stroke=B(ui.dark?"#84CBF8":"#125787"), StrokeThickness=1.6, Cursor=Cursors.Hand };
                paths.Add(path); canvas.Children.Add(path);
                path.MouseEnter+=(_,_)=>PaintCells();
                path.MouseLeave+=(_,_)=>PaintCells();
                Point press=default;
                path.MouseLeftButtonUp+=(_,e)=>{if(path.IsMouseCaptured) path.ReleaseMouseCapture();};
                path.MouseMove+=(_,e)=>{
                    if(!path.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || chosen.Count==0)return;
                    var point=e.GetPosition(Host);
                    if((point-press).Length<5)return;
                    path.ReleaseMouseCapture();
                    SelectRegions(chosen.Order().ToArray());
                    Host.Focus(); button=MouseButton.Left; previous=point;
                    BeginDrag(-1,press); initial=0;
                    Host.CaptureMouse();
                    MoveDrag(point,Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                    e.Handled=true;
                };
                path.MouseLeftButtonDown+=(_,e)=>{
                    e.Handled=true;
                    if(e.ClickCount==2){if(chosen.Count>0)SelectRegions(chosen.Order().ToArray());return;}
                    if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                    {
                        if(!chosen.Add(id))chosen.Remove(id);
                    }
                    else
                    {
                        if(!chosen.Contains(id)){chosen.Clear();chosen.Add(id);}
                        press=e.GetPosition(Host);path.CaptureMouse();
                    }
                    PaintCells();
                };
            }
            PaintCells();
        }
    }
}
