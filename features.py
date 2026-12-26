"""Operations on native OCCT shapes; all coordinates in millimetres."""
from math import pi, radians, hypot
from OCP.gp import gp_Pnt, gp_Vec, gp_Dir, gp_Ax1, gp_Ax2, gp_Ax3, gp_Trsf, gp_Circ, gp_Pnt2d, gp_Dir2d
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.BRepBuilderAPI import (BRepBuilderAPI_MakeWire, BRepBuilderAPI_MakeEdge, BRepBuilderAPI_MakePolygon,
    BRepBuilderAPI_MakeFace, BRepBuilderAPI_Transform, BRepBuilderAPI_RightCorner)
from OCP.BRepOffsetAPI import BRepOffsetAPI_ThruSections, BRepOffsetAPI_MakePipeShell, BRepOffsetAPI_MakeThickSolid
from OCP.BRepPrimAPI import BRepPrimAPI_MakeRevol
from OCP.BRepAlgoAPI import BRepAlgoAPI_Cut
from OCP.Geom import Geom_CylindricalSurface
from OCP.Geom2d import Geom2d_Line
from OCP.GeomAbs import GeomAbs_Plane, GeomAbs_Cylinder
from OCP.collections import List_TopoDS_Shape
from OCP.BRepLib import BRepLib
from OCP.TopoDS import TopoDS
from OCP.TopAbs import TopAbs_REVERSED

def check(ok, error='invalid'):
    if not ok:
        raise ValueError(error)

def describe(face, start, end):
    surface = BRepAdaptor_Surface(face)
    kind = surface.GetType()
    data = dict(Start=start, End=end, Kind='other', Normal=[], Radius=0., Internal=False)
    if kind == GeomAbs_Plane:
        n = surface.Plane().Axis().Direction()
        if face.Orientation()==TopAbs_REVERSED:
            n.Reverse()
        data.update(Kind='plane', Normal=n.Coord())
    if kind == GeomAbs_Cylinder:
        data.update(Kind='cylinder', Radius=surface.Cylinder().Radius(), Internal=face.Orientation()==TopAbs_REVERSED)
    return data

def polygon(points, closed=True):
    make=BRepBuilderAPI_MakePolygon()
    for p in points:
        make.Add(gp_Pnt(*p))
    if closed:
        make.Close()
    check(make.IsDone(),'profile')
    return make.Wire()

def profile(q):
    if q['radius']>0:
        circle=gp_Circ(gp_Ax2(gp_Pnt(*q['center']),gp_Dir(*q['normal'])),q['radius'])
        return BRepBuilderAPI_MakeWire(BRepBuilderAPI_MakeEdge(circle).Edge()).Wire()
    return polygon(q['points'])

def from_sketch(q):
    base=profile(q['first'])
    if q['op']=='Revolve':
        axis=gp_Ax1(gp_Pnt(*q['origin']),gp_Dir(*q['axis']))
        check(0<abs(q['angle'])<=360)
        return BRepPrimAPI_MakeRevol(BRepBuilderAPI_MakeFace(base).Face(),axis,radians(q['angle']),True).Shape()
    if q['op']=='Loft':
        loft=BRepOffsetAPI_ThruSections(True,False,1e-6)
        loft.AddWire(base)
        for section in q['sections']:
            loft.AddWire(profile(section))
        loft.Build()
        check(loft.IsDone())
        return loft.Shape()
    pipe=BRepOffsetAPI_MakePipeShell(polygon(q['path'],False))
    pipe.SetTransitionMode(BRepBuilderAPI_RightCorner)
    pipe.Add(base,False,False)
    pipe.Build()
    check(pipe.IsDone() and pipe.MakeSolid())
    return pipe.Shape()

def shell(body, face, size):
    check(size>0)
    removed=List_TopoDS_Shape()
    removed.Append(face)
    tool=BRepOffsetAPI_MakeThickSolid()
    tool.MakeThickSolidByJoin(body,removed,-size,1e-5)
    check(tool.IsDone())
    return tool.Shape()

def transform(body,q):
    kind=q['op']
    t=gp_Trsf()
    if kind=='Mirror':
        t.SetMirror(gp_Ax2(gp_Pnt(*q['origin']),gp_Dir(*q['axis'])))
        return [BRepBuilderAPI_Transform(body,t,True).Shape()]
    result=[]
    if kind=='Circular':
        count=q['count']
        check(2<=count<=100 and 0<abs(q['angle'])<=360)
        axis=gp_Ax1(gp_Pnt(*q['origin']),gp_Dir(*q['axis']))
        step=radians(q['angle'])/(count if abs(q['angle'])==360 else count-1)
        for i in range(1,count):
            t.SetRotation(axis,i*step)
            result.append(BRepBuilderAPI_Transform(body,t,True).Shape())
    else:
        nx,ny=q['counts']
        check(1<=nx and 1<=ny and 2<=nx*ny<=100)
        for i in range(nx):
            for j in range(ny):
                if i or j:
                    t.SetTranslation(gp_Vec(*q['u']).Multiplied(i).Added(gp_Vec(*q['v']).Multiplied(j)))
                    result.append(BRepBuilderAPI_Transform(body,t,True).Shape())
    return result

def thread(body,face,pitch,left):
    # Approximate 60 degree truncated profile swept along a cylindrical helix.
    surf=BRepAdaptor_Surface(TopoDS.Face(face))
    check(surf.GetType()==GeomAbs_Cylinder,'cylinder')
    cyl=surf.Cylinder()
    r=cyl.Radius()
    z0=surf.FirstVParameter()-1.233*pitch
    length=surf.LastVParameter()-z0+pitch
    check(.1<=pitch<=r and length/pitch<=52,'pitch')
    check(surf.LastUParameter()-surf.FirstUParameter()>6.27,'cylinder')
    ax=cyl.Position()
    loc=ax.Location().Translated(gp_Vec(ax.Direction()).Multiplied(z0))
    axis=gp_Ax3(loc,ax.Direction(),ax.XDirection())
    surface=Geom_CylindricalSurface(axis,r)
    angle=(-1 if left else 1)*2*pi*length/pitch
    line=Geom2d_Line(gp_Pnt2d(0.,0.),gp_Dir2d(angle,length))
    builder=BRepBuilderAPI_MakeWire()
    count=int(length/pitch)+1
    step=hypot(angle,length)/count
    for i in range(count):
        edge=BRepBuilderAPI_MakeEdge(line,surface,i*step,(i+1)*step).Edge()
        BRepLib.BuildCurves3d_s(edge,1e-8)
        builder.Add(edge)
    spine=builder.Wire()
    side=1 if face.Orientation()==TopAbs_REVERSED else -1
    def point(depth,height):
        return loc.Translated(gp_Vec(axis.XDirection()).Multiplied(r+side*pitch*depth)).Translated(
            gp_Vec(axis.Direction()).Multiplied(pitch*height)).Coord()
    section=polygon([point(-.04,-.39),point(.5,-.0782),point(.5,.0782),point(-.04,.39)])
    pipe=BRepOffsetAPI_MakePipeShell(spine)
    pipe.SetMode(True)
    pipe.SetMaxSegments(2000)
    pipe.SetMaxDegree(12)
    pipe.Add(section,False,False)
    pipe.Build()
    check(pipe.IsDone() and pipe.MakeSolid())
    cut=BRepAlgoAPI_Cut(body,pipe.Shape())
    check(cut.IsDone())
    return cut.Shape()



