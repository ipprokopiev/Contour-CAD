partial class Board
{
    internal bool DimensionMode, ShowGrid=true;
    readonly string[] typed=["",""];
    int slot;
    void ClearInput(){slot=0;typed[0]=typed[1]="";}
    internal bool InputKey(Key key)
    {
        if(start==null || Tool==null || Keyboard.Modifiers!=ModifierKeys.None)return false;
        int digit=key switch
        {
            >=Key.D0 and <=Key.D9 => key-Key.D0,
            >=Key.NumPad0 and <=Key.NumPad9 => key-Key.NumPad0,
            _=>-1
        };
        if(digit>=0){if(typed[slot].Length<12)typed[slot]+=digit;}
        else if(key is Key.Decimal or Key.OemPeriod or Key.OemComma)
        {
            if(!typed[slot].Contains('.'))typed[slot]+=typed[slot] is "" or "-" ? "0." : ".";
        }
        else if(key is Key.OemMinus or Key.Subtract)
        {
            if(Tool==ShapeType.Line && slot==1) typed[slot]=typed[slot].StartsWith('-')?typed[slot][1..]:"-"+typed[slot];
        }
        else if(key==Key.Back){if(typed[slot].Length>0)typed[slot]=typed[slot][..^1];}
        else if(key==Key.Tab){if(Tool!=ShapeType.Circle)slot=1-slot;}
        else if(key==Key.Enter){Down(Screen(mouse));return true;}
        else return false;
        preview=Candidate(start.Value,mouse);InvalidateVisual();return true;
    }
    Entity Sized(Entity e)
    {
        if(typed[0]=="" && typed[1]=="")return e;
        double Read(int i,double fallback)=>double.TryParse(typed[i],NumberStyles.Float,CultureInfo.InvariantCulture,out double n)? n:fallback;
        var d=e.Delta;
        if(e.Type==ShapeType.Rectangle)
        {
            d=new Vector(Math.CopySign(Read(0,Math.Abs(d.X)),d.X),Math.CopySign(Read(1,Math.Abs(d.Y)),d.Y));
            if(e.Constraint==Rule.Square)d.Y=Math.CopySign(d.X,d.Y);
        }
        else
        {
            double length=e.Type==ShapeType.Circle ? Read(0,2*d.Length)/2 : Read(0,d.Length);
            double angle=typed[1]=="" ? Math.Atan2(d.Y,d.X) : Read(1,0)*Math.PI/180;
            double x=Math.Cos(angle),y=Math.Sin(angle);
            d=new Vector(Math.Abs(x)<1e-12?0:x*length,Math.Abs(y)<1e-12?0:y*length);
            if(typed[1]!="")e=e with {Constraint=Rule.Free};
        }
        return e with {B=e.A+d};
    }
    string InputLabel(Entity e)
    {
        string Field(int i,double value,string unit)
        {
            string s=(typed[i]==""?value.ToString("0.###"):typed[i])+unit;
            return slot==i?"[ "+s+" ]":s;
        }
        return e.Type switch {
            ShapeType.Circle=>"Ø "+Field(0,e.Radius*2," mm"),
            ShapeType.Rectangle=>Field(0,Math.Abs(e.Delta.X)," mm")+" × "+Field(1,Math.Abs(e.Delta.Y)," mm"),
            _=>Field(0,e.Radius," mm")+"  ∠ "+Field(1,Math.Atan2(e.Delta.Y,e.Delta.X)*180/Math.PI,"°")
        };
    }
}
