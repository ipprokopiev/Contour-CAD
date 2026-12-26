partial class Studio
{
    internal sealed partial class Pull
    {
        readonly double[][][][] regions;
        readonly Button pickButton;
        int[] selectedRegions=[];
        internal readonly TextBox dimension = new() { Width=88,Padding=new Thickness(7,4,7,4),FontSize=14,FontWeight=FontWeights.SemiBold,
            HorizontalAlignment=HorizontalAlignment.Left, VerticalAlignment=VerticalAlignment.Top,Background=Brushes.White, Foreground=Brushes.Black,
            BorderBrush=Brushes.DodgerBlue, BorderThickness=new Thickness(2), Visibility=Visibility.Collapsed };
        Point[] RegionPoints(int id)=>regions[id].SelectMany(r=>r).Select(p=>new Point(p[0],p[1])).ToArray();
        internal void SelectRegions(int[] ids)
        {
            selectedRegions=ids;
            pickButton.Content=ids.Length==0 ? T("Избери в изгледа","Pick in viewport") : T("Области","Profiles")+" · "+ids.Length+T("    × Изчисти","    × Clear");
            pickButton.IsEnabled=ids.Length>0;
            if(ids.Length>0)
            {
                loop=ids.SelectMany(RegionPoints).ToArray();
                var box=Rect.Empty;
                foreach(var p in loop) box.Union(p);
                center=new Point(box.X+box.Width/2,box.Y+box.Height/2);
            }
            tool=null; ghostMesh=null; Hits=new int[solids.Length]; excluded.Clear();
            Change();
        }
        void DrawProfiles(Sketch sk)
        {
            for(int i=0;i<regions.Length;i++)
            {
                int id=i;
                bool selected=selectedRegions.Contains(i);
                var shape=new PathGeometry {FillRule=FillRule.EvenOdd};
                foreach(var ring in regions[i])
                {
                    var pts=ring.Select(p=>Screen(sk.World(new Point(p[0],p[1]),start))).ToArray();
                    shape.Figures.Add(new PathFigure(pts[0],[new PolyLineSegment(pts.Skip(1),true)],true));
                }
                var normal=B(selected?"#800591ED":"#283F98CF");
                var path=new System.Windows.Shapes.Path { Data=shape, Stroke=B(selected?"#0089EF":ui.dark?"#84CBF8":"#125787"),
                    StrokeThickness=selected?2:1.3,Fill=normal,Cursor=Cursors.Hand };
                path.MouseEnter+=(_,_)=>path.Fill=B("#9972D6FF");
                path.MouseLeave+=(_,_)=>path.Fill=normal;
                path.MouseLeftButtonDown+=(_,e)=>{
                    e.Handled=true;
                    Host.Focus();
                    var press=e.GetPosition(Host);
                    if(selected && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                    {
                        SelectRegions(selectedRegions.Where(k=>k!=id).ToArray());return;
                    }
                    if(!selected) SelectRegions([..selectedRegions,id]);
                    button=MouseButton.Left; previous=press;
                    BeginDrag(-1,press); initial=0; fromProfile=true;
                    Host.CaptureMouse();
                };
                overlay.Children.Add(path);
            }
        }
        bool fromProfile;
        void InitDimension()
        {
            dimension.SetBinding(TextBox.TextProperty,new System.Windows.Data.Binding("Text"){
                Source=height,Mode=System.Windows.Data.BindingMode.TwoWay,
                UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged });
            dimension.ToolTip=T("Дължина в mm · Enter за прилагане","Distance in mm · Enter to apply");
            dimension.GotKeyboardFocus+=(_,_)=>dimension.SelectAll();
            dimension.PreviewMouseLeftButtonDown+=(_,e)=>{if(!dimension.IsKeyboardFocusWithin){e.Handled=true;dimension.Focus();}};
            Host.Children.Add(dimension);
            Host.PreviewTextInput+=(_,e)=>{
                if(dimension.Visibility!=Visibility.Visible || dimension.IsKeyboardFocusWithin || e.Text.Length!=1 || !"0123456789-+.".Contains(e.Text))return;
                dimension.Focus();dimension.SetCurrentValue(TextBox.TextProperty,e.Text);dimension.CaretIndex=e.Text.Length;e.Handled=true;
            };
        }
    }
}
