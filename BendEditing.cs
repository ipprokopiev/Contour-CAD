partial class MetalWindow
{
    ComboBox bendAxis, bendPick;
    TextBox bendAngle, bendOffset;
    bool bendMode, dragBend;
    double? rejectedPosition;
    int rejectedIndex;
    string rejectedAxis;
    Button retryReverse;
    Point dragOrigin;
    bool followMotion;
    void ClearRejected()
    {
        rejectedPosition=null;
        if(retryReverse!=null) retryReverse.Visibility=Visibility.Collapsed;
        guide.Stroke=Paint("#006AA3");
        guide.Data=null;
    }
    void RejectBend(Exception ex)
    {
        ArmBend();
        status.Text=ex.Message+"  ·  "+T("Преместете червената линия или променете ъгъла и натиснете „Задай“.","Move the red line or change the angle and click Set.");
        if(!double.TryParse(bendOffset.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double d) || !double.IsFinite(d))return;
        rejectedPosition=d; rejectedIndex=bendPick.SelectedIndex; rejectedAxis=Axis;
        retryReverse.Visibility=Visibility.Visible;
        guide.Stroke=Paint("#D43527");
        DrawBendGuide(d);
    }
    bool autoEdge, syncing;
    string edgeAxis = "Y";
    int AutoIndex => tray ? 2 : 3;
    string Axis => bendAxis.SelectedIndex == AutoIndex ? edgeAxis : bendAxis.SelectedIndex switch { 0 => "X", 2 => "Z", _ => "Y" };
    void BendFields(MetalSpec m)
    {
        Heading(T("СГЪВКА    /    Ос    ·    Ъгъл °    ·    mm", "BEND    /    Axis    ·    Angle °    ·    mm"));
        var row = Row(options);
        var auto = T("От ръб","Edge");
        bendAxis = Choice(tray ? ["X · XY","Y · XY",auto] : ["X · XY","Y · XY","Z · XZ",auto],
            autoEdge ? AutoIndex : m.BendAxis == "X" ? 0 : m.BendAxis == "Z" ? 2 : 1, row);
        bendAxis.Width = 82;
        bendAngle = Field("90", row, 62);
        bendOffset = Field("", row, 75);
        bendAngle.ToolTip = T("Ъгъл от ±1° до ±180°", "Angle from ±1° to ±180°");
        bendOffset.ToolTip = T("От долния край за X, от левия за Y и Z", "From bottom for X, from left for Y and Z");
        row = Row(options);
        bendPick = Choice([T("Нова","New"), .. Enumerable.Range(1,tray ? m.Flanges.Count(f=>f[0]>0) : m.Angles.Length).Select(i => "#" + i)],0,row);
        bendPick.Width = 75;
        bendAxis.SelectionChanged += (_,_) => {
            if (syncing) return;
            autoEdge = bendAxis.SelectedIndex == AutoIndex;
            bendPick.SelectedIndex = 0;
        };
        bendPick.SelectionChanged += (_,_) => {
            int i = bendPick.SelectedIndex - 1;
            if (i >= 0 && last?.Bends?.Length > i)
            {
                edgeAxis = Horizontal(last.Bends[i]) ? "X" : Spec.BendAxis;
                syncing = true;
                if (!autoEdge) bendAxis.SelectedIndex = edgeAxis == "X" ? 0 : edgeAxis == "Z" ? 2 : 1;
                syncing = false;
                bendAngle.Text = Exact(last.Bends[i][3]);
                bendOffset.Text = Exact(last.Bends[i][0]);
            }
            else bendOffset.Clear();
        };
        Tool(row,T("Влачи","Drag"),()=>Run("bend",true),true);
        Tool(row,T("Задай","Set"),()=>Run("offset",true));
        retryReverse=Tool(options,T("Обърни и опитай отново","Reverse and retry"),()=>{
            bendAngle.Text=Exact(-Parse(bendAngle));
            ApplyBend();
        });
        retryReverse.Visibility=Visibility.Collapsed;
        Note(options,T("Кутия · „От ръб“ → „Влачи“. Започнете близо до края и влачете навътре. При втора ос ъглите се изрязват.", "Box · Edge → Drag. Start near an edge and drag inward. A second axis trims the corners."));
    }
    void ArmBend()
    {
        PaletteState(2);
        bendMode = true;
        host.Cursor = Cursors.Cross;
        status.Text = T("Влачете върху листа или хванете сгъвка. Esc за край.", "Drag on the sheet or grab a bend. Esc to finish.");
    }
    void StopBend()
    {
        ClearRejected();
        bendMode = false;
        if (dragBend) { dragBend = false; host.ReleaseMouseCapture(); }
    }
    double Offset(Point p, string axis) => (axis == "X" ? patternBottom - p.Y : p.X - patternLeft) / patternScale;
    void StartBend(Point p)
    {
        if (running || Offset(p,"Y") < 0 || Offset(p,"Y") > last.Length || Offset(p,"X") < 0 || Offset(p,"X") > SheetWidth) return;
        double x = Offset(p,"Y"), y = Offset(p,"X");
        followMotion=false; dragOrigin=p;
        if(rejectedPosition is double d && bendPick.SelectedIndex==rejectedIndex && Axis==rejectedAxis && Math.Abs(Offset(p,Axis)-d)*patternScale<10)
        {
            ClearRejected(); dragBend=host.CaptureMouse(); TraceBend(p); return;
        }
        ClearRejected();
        if (autoEdge) edgeAxis = Math.Min(x,last.Length-x) < Math.Min(y,SheetWidth-y) ? "Y" : "X";
        int hit = Array.FindIndex(last.Bends,0,bendPick.Items.Count-1,b => {
            bool h = Horizontal(b);
            double along = h ? x : y;
            return (autoEdge || h == (Axis=="X")) && along >= b[1] && along <= b[2] &&
                Math.Abs(b[0]-(h ? y : x))*patternScale < 8;
        });
        if (hit >= 0)
        {
            edgeAxis = Horizontal(last.Bends[hit]) ? "X" : Spec.BendAxis;
            bendPick.SelectedIndex = hit+1;
        }
        else
        {
            followMotion=autoEdge && !tray && last.Bends.Length==2;
            if (bendPick.SelectedIndex > 0) bendPick.SelectedIndex = 0;
        }
        dragBend = host.CaptureMouse();
        TraceBend(p);
    }
    void TraceBend(Point p)
    {
        var delta=p-dragOrigin;
        if(followMotion && delta.Length>6)
        {
            if(Math.Abs(delta.Y)>1.5*Math.Abs(delta.X)) edgeAxis="X";
            if(Math.Abs(delta.X)>1.5*Math.Abs(delta.Y)) edgeAxis="Y";
        }
        double d = Math.Round(Offset(p,Axis),2);
        bendOffset.Text = Exact(d);
        DrawBendGuide(d);
        status.Text = Axis + "    " + bendOffset.Text + " mm    ·    " + bendAngle.Text + "°";
    }
    void DrawBendGuide(double d)
    {
        double x = patternLeft + d*patternScale, y = patternBottom - d*patternScale;
        double lo = 0, hi = Axis == "X" ? last.Length : SheetWidth;
        if (tray)
        {
            double Pad(int id)
            {
                var wall = Spec.Flanges[id];
                double a = Math.Abs(wall[1]);
                return wall[0] == 0 ? 0 : wall[0] + (Spec.Table.FirstOrDefault(r=>r[0]==a)?[1] ?? Math.PI*a/180*(Spec.R+Spec.K*Spec.T));
            }
            int i = Axis == "X" ? 0 : 2;
            lo = Pad(i)+Spec.Relief;
            hi -= Pad(i+1)+Spec.Relief;
        }
        guide.Data = Axis == "X"
            ? new LineGeometry(new Point(patternLeft+lo*patternScale,y),new Point(patternLeft+hi*patternScale,y))
            : new LineGeometry(new Point(x,patternBottom-lo*patternScale),new Point(x,patternBottom-hi*patternScale));
    }
    void DropBend(Point p)
    {
        TraceBend(p);
        dragBend = false;
        host.ReleaseMouseCapture();
        ApplyBend();
    }
    void ApplyBend()
    {
        try
        {
            double position = Parse(bendOffset);
            var selectedAxis = Axis;
            var next = PlaceBend(Spec,last,bendPick.SelectedIndex-1,selectedAxis,position,Parse(bendAngle));
            var zoom = sheetTransform.Matrix;
            EndPlacement();
            Compute(Request(next), res => {
                Remember(next); Spec = next; Inputs(next); ShowResult(res,true);
                sheetTransform.Matrix = zoom;
                bendPick.SelectedIndex = Array.FindIndex(res.Bends,0,bendPick.Items.Count-1,b=>Horizontal(b)==(selectedAxis=="X") && Math.Abs(b[0]-position)<.00001)+1;
                ArmBend();
            },RejectBend);

        }
        catch(Exception ex) { RejectBend(ex); }
    }
    static MetalSpec BoxBend(MetalSpec m, Result data, int index, string axis, double position, double angle)
    {
        if (axis is not ("X" or "Y") || Math.Abs(angle) is < 1 or > 90 || data.Bends.Any(b=>Math.Abs(b[3])>90))
            throw new InvalidDataException("Кутия · ос X или Y, ъгли ±1° … ±90° / Box · X or Y, angles ±1° … ±90°");
        double height = data.Outline.Max(p=>p[1]);
        double[] pads = new double[4];
        double[][] walls = [[0,90],[0,90],[0,90],[0,90]];
        void Wall(int id,double pos,double degrees,double allowance)
        {
            double reach = id%2==0 ? pos : (id<2 ? data.Length : height)-pos;
            if (reach-allowance/2 < .1)
                throw new InvalidDataException("Сгъвката е твърде близо до ръба / Bend too close to edge");
            pads[id] = reach+allowance/2;
            walls[id] = [reach-allowance/2,degrees];
        }
        // The kernel walks the base counter-clockwise starting at the front.
        int[] order = m.IsTray ? new[]{2,1,3,0}.Where(i=>m.Flanges[i][0]>0).ToArray() : [];
        if (!m.IsTray && data.Bends.Length>2)
            throw new InvalidDataException("До две сгъвки на ос за кутия / At most two bends per axis for a box");
        for (int i=0;i<(m.IsTray ? order.Length : data.Bends.Length);i++)
        {
            if (i==index) continue;
            var b=data.Bends[i];
            bool h=Horizontal(b);
            int side = data.Bends.Length==2 ? i : b[0] <= (h ? height : data.Length)/2 ? 0 : 1;
            Wall(m.IsTray ? order[i] : (h ? 2 : 0)+side,b[0],b[3],b[4]);
        }
        int first = axis=="X" ? 2 : 0;
        int target = index>=0 ? order[index] : first+(position <= (first==2 ? height : data.Length)/2 ? 0 : 1);
        if (target/2 != first/2 || pads[target]>0)
            throw new InvalidDataException("Този ръб вече има сгъвка. Влачете линията за промяна. / Edge occupied. Drag the existing line.");
        double a=Math.Abs(angle);
        double ba=m.Table.FirstOrDefault(r=>r[0]==a)?[1] ?? Math.PI*a/180*(m.R+m.K*m.T);
        Wall(target,position,angle,ba);
        double width=data.Length-pads[0]-pads[1], depth=height-pads[2]-pads[3];
        if (Math.Min(width,depth)<=2*m.Relief+.1)
            throw new InvalidDataException("Няма достатъчно място за дъно / Not enough room for the base");
        return m with { BendAxis="Y", Runs=[width], Width=depth, Angles=[], Flanges=walls };
    }
    internal static MetalSpec PlaceBend(MetalSpec m, Result data, int index, string axis, double position, double angle)
    {
        if (m.IsTray || (index < 0 && data.Bends.Length > 0 && axis != m.BendAxis && axis != "Z" && m.BendAxis != "Z"))
            return BoxBend(m,data,index,axis,position,angle);
        if (index >= data.Bends.Length || (axis != m.BendAxis && data.Bends.Length > (index < 0 ? 0 : 1)))
            throw new InvalidDataException("Изберете обща ос за успоредните сгъвки / Use the same axis for parallel bends");
        if (Math.Abs(angle) < 1 || Math.Abs(angle) > 180)
            throw new InvalidDataException("Ъгъл / Angle ±1° … ±180°");
        double height = data.Outline.Max(p=>p[1]);
        double length = axis == "X" ? height : data.Length;
        var lines = data.Bends.Where((_,i)=>i!=index).Select(b=>(pos:b[0],deg:b[3])).ToList();
        lines.Add((position,angle));
        lines.Sort((a,b)=>a.pos.CompareTo(b.pos));
        List<double> spans = [];
        double end = 0;
        foreach(var line in lines)
        {
            double a = Math.Abs(line.deg);
            double allowance = m.Table.FirstOrDefault(r=>r[0]==a)?[1] ?? Math.PI*a/180*(m.R+m.K*m.T);
            spans.Add(line.pos-allowance/2-end);
            end = line.pos+allowance/2;
        }
        spans.Add(length-end);
        if (spans.Any(s=>s<0.1)) throw new InvalidDataException("Твърде близо до ръб или сгъвка / Too close to edge or bend");
        return m with { BendAxis=axis, Width=axis=="X"?data.Length:height, Runs=spans.ToArray(), Angles=lines.Select(l=>l.deg).ToArray() };
    }
}
