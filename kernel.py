"""Local, line-delimited JSON bridge to the native Open CASCADE kernel."""
import sys, io, json, base64, os, tempfile, math
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import features
from OCP.gp import gp_Pnt, gp_Vec, gp_Dir, gp_Ax2
from OCP.BRep import BRep_Builder, BRep_Tool
from OCP.BRepTools import BRepTools
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepBuilderAPI import BRepBuilderAPI_MakePolygon, BRepBuilderAPI_MakeFace
from OCP.BRepPrimAPI import BRepPrimAPI_MakePrism, BRepPrimAPI_MakeCylinder
from OCP.BRepAlgoAPI import BRepAlgoAPI_Fuse, BRepAlgoAPI_Cut, BRepAlgoAPI_Common
from OCP.BRepFilletAPI import BRepFilletAPI_MakeChamfer, BRepFilletAPI_MakeFillet
from OCP.BRepMesh import BRepMesh_IncrementalMesh
from OCP.BRepGProp import BRepGProp
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.BRepAdaptor import BRepAdaptor_Curve
from OCP.GProp import GProp_GProps
from OCP.TopLoc import TopLoc_Location
from OCP.TopTools import TopTools_FormatVersion
from OCP.collections import IndexedMap_TopoDS_Shape_TopTools_ShapeMapHasher as TopTools_IndexedMapOfShape
from OCP.TopAbs import TopAbs_SOLID, TopAbs_FACE, TopAbs_EDGE, TopAbs_REVERSED
from OCP.TopExp import TopExp
from OCP.TopoDS import TopoDS, TopoDS_Shape, TopoDS_Compound
from OCP.STEPControl import STEPControl_Reader, STEPControl_Writer, STEPControl_AsIs
from OCP.IFSelect import IFSelect_RetDone

def require(test, error="invalid"):
    if not test:
        raise ValueError(error)

def parts(s, kind):
    items = TopTools_IndexedMapOfShape()
    TopExp.MapShapes_s(s, kind, items)
    return [items.FindKey(i+1) for i in range(items.Extent())]

def read(data):
    s = TopoDS_Shape()
    BRepTools.Read_s(s, io.BytesIO(base64.b64decode(data, validate=True)), BRep_Builder())
    require(not s.IsNull())
    return s

def volume(s):
    props = GProp_GProps()
    BRepGProp.VolumeProperties_s(s, props, 1.e-7)
    return props.Mass()

def result(s):
    require(BRepCheck_Analyzer(s).IsValid() and volume(s)>1e-10)
    buf = io.BytesIO()
    BRepTools.Write_s(s, buf, False, False, TopTools_FormatVersion.TopTools_FormatVersion_CURRENT)
    mesh = BRepMesh_IncrementalMesh(s, .035, False, .13, True)
    require(mesh.IsDone())
    xyz, indices, lines, faces = [], [], [], []
    for f in parts(s,TopAbs_FACE):
        face = TopoDS.Face(f)
        first=len(xyz)//3
        loc = TopLoc_Location()
        tri = BRep_Tool.Triangulation_s(face,loc)
        require(tri is not None)
        transform = loc.Transformation()
        offset = len(xyz)//3-1
        require(len(indices)+3*tri.NbTriangles()<=1800000,"limit")
        for i in range(1,tri.NbNodes()+1):
            xyz.extend(tri.Node(i).Transformed(transform).Coord())
        for i in range(1,tri.NbTriangles()+1):
            a,b,c = tri.Triangle(i).Get()
            if face.Orientation()==TopAbs_REVERSED:
                b,c = c,b
            indices.extend((offset+a, offset+b, offset+c))
        faces.append(features.describe(face,first,len(xyz)//3))
    for edge in parts(s,TopAbs_EDGE):
        e = TopoDS.Edge(edge)
        points = []
        if not BRep_Tool.Degenerated_s(e):
            curve = BRepAdaptor_Curve(e)
            start, end = curve.FirstParameter(), curve.LastParameter()
            n = 1 if 'Line' in str(curve.GetType()) else 96
            for i in range(n+1):
                points.extend(curve.Value(start+(end-start)*i/n).Coord())
        lines.append(points)
    bounds=Bnd_Box()
    BRepBndLib.AddOptimal_s(s,bounds,False,False)
    return dict(Data=base64.b64encode(buf.getvalue()).decode(),Volume=volume(s),XYZ=xyz,Indices=indices,Edges=lines,Faces=faces,Bounds=bounds.CornerMin().Coord()+bounds.CornerMax().Coord())

def regions(q):
    from OCP.BOPAlgo import BOPAlgo_Builder
    from OCP.gp import gp_Circ
    from OCP.BRepBuilderAPI import BRepBuilderAPI_MakeEdge
    builder=BOPAlgo_Builder()
    x,y,X,Y=q['bounds']
    pad=max(X-x,Y-y,1)
    frame=BRepBuilderAPI_MakePolygon()
    for a,b in [(x-pad,y-pad),(X+pad,y-pad),(X+pad,Y+pad),(x-pad,Y+pad)]:
        frame.Add(gp_Pnt(a,b,0))
    frame.Close()
    builder.AddArgument(BRepBuilderAPI_MakeFace(frame.Wire()).Face())
    for line in q['segments']:
        a,b,c,d=line
        if d is None:
            curve=gp_Circ(gp_Ax2(gp_Pnt(a,b,0),gp_Dir(0,0,1)),c)
            edge=BRepBuilderAPI_MakeEdge(curve)
        else:edge=BRepBuilderAPI_MakeEdge(gp_Pnt(a,b,0),gp_Pnt(c,d,0))
        builder.AddArgument(edge.Edge())
    builder.Perform()
    require(not builder.HasErrors(),'profile')
    faces=[]
    for f in parts(builder.Shape(),TopAbs_FACE):
        box=Bnd_Box();BRepBndLib.Add_s(f,box)
        if box.CornerMin().X()>x-pad/2:faces.append(TopoDS.Face(f))
    return faces

def rings(face):
    from OCP.TopAbs import TopAbs_WIRE,TopAbs_INTERNAL
    from OCP.BRepTools import BRepTools_WireExplorer
    from OCP.GeomAbs import GeomAbs_Line
    result=[]
    for w in parts(face,TopAbs_WIRE):
        if w.Orientation()==TopAbs_INTERNAL:continue
        walk=BRepTools_WireExplorer(TopoDS.Wire(w),face)
        pts=[]
        while walk.More():
            e=walk.Current();c=BRepAdaptor_Curve(e)
            a,b=c.FirstParameter(),c.LastParameter()
            if e.Orientation()==TopAbs_REVERSED:a,b=b,a
            n=1 if c.GetType()==GeomAbs_Line else max(4,math.ceil(abs(b-a)*24))
            for i in range(n):pts.append(c.Value(a+(b-a)*i/n).Coord()[:2])
            walk.Next()
        if len(pts)>=3:result.append(pts)
    return result

def region_tool(q):
    from OCP.gp import gp_Trsf
    from OCP.BRepBuilderAPI import BRepBuilderAPI_Transform
    from OCP.ShapeUpgrade import ShapeUpgrade_UnifySameDomain
    faces=regions(q)
    tool=None
    for i in q['ids']:
        require(0<=i<len(faces),'profile')
        part=BRepPrimAPI_MakePrism(faces[i],gp_Vec(0,0,q['height'])).Shape()
        tool=part if tool is None else BRepAlgoAPI_Fuse(tool,part).Shape()
    clean=ShapeUpgrade_UnifySameDomain(tool,True,True,False);clean.Build()
    tr=gp_Trsf()
    tr.SetValues(*q['matrix'])
    return BRepBuilderAPI_Transform(clean.Shape(),tr,True).Shape()

def build(q):
    if q['op']=='Regions':return dict(Bodies=[],Regions=[rings(f) for f in regions(q)])
    op = q['op']
    if op=='MeshSolid':
        from OCP.BRepBuilderAPI import BRepBuilderAPI_Sewing,BRepBuilderAPI_MakeSolid
        from OCP.TopAbs import TopAbs_SHELL
        from OCP.ShapeUpgrade import ShapeUpgrade_UnifySameDomain
        xyz=q['xyz']; faces=q['faces']
        require(12<=len(faces)<=9000 and len(faces)%3==0,'4–3000 triangles')
        sew=BRepBuilderAPI_Sewing(1e-6)
        for i in range(0,len(faces),3):
            loop=BRepBuilderAPI_MakePolygon()
            for v in faces[i:i+3]:
                loop.Add(gp_Pnt(*xyz[v*3:v*3+3]))
            loop.Close()
            sew.Add(BRepBuilderAPI_MakeFace(loop.Wire()).Face())
        sew.Perform()
        shells=parts(sew.SewedShape(),TopAbs_SHELL)
        require(len(shells)==1 and sew.NbFreeEdges()==0,'One closed shell required')
        solid=BRepBuilderAPI_MakeSolid(TopoDS.Shell(shells[0])).Solid()
        clean=ShapeUpgrade_UnifySameDomain(solid,True,True,False)
        clean.Build()
        require(abs(volume(clean.Shape())-q['volume'])<max(.0001,q['volume']*1e-5),'Volume mismatch')
        return dict(Bodies=[result(clean.Shape())])
    if op in ('SheetMetal','FrameMetal'):
        import metal
        return (metal.sheet if op=='SheetMetal' else metal.frame)(q['spec'],result,q.get('preview',False))
    shapes = [read(x) for x in q.get('data',[])]
    if op in ('Interference','Drawing') or 'poses' in q:
        import assembly
        if op=='Interference':
            return assembly.inspect(shapes,q['frames'],q['clearance'])
        if 'poses' in q:
            shapes=assembly.position(shapes,q['poses'])
        if op=='Drawing':
            import drawing
            return drawing.sheet(shapes,q)
    if op=='PullContacts':
        tool=shapes[0]
        hits=[]
        for body in shapes[1:]:
            common=BRepAlgoAPI_Common(body,tool)
            require(common.IsDone(),'intersection')
            if volume(common.Shape())>1e-9:
                hits.append(2)
            else:
                union=BRepAlgoAPI_Fuse(body,tool)
                require(union.IsDone(),'intersection')
                hits.append(1 if len(parts(union.Shape(),TopAbs_SOLID))==1 else 0)
        return dict(Free=hits)
    if op=='PullBoolean':
        tool=shapes[0]
        mode=q['mode']
        require(len(shapes)>1 and mode in ('Cut','Join','Intersect'))
        output=[]
        for target in shapes[1:]:
            algo={'Join':BRepAlgoAPI_Fuse,'Cut':BRepAlgoAPI_Cut,'Intersect':BRepAlgoAPI_Common}[mode](target,tool)
            require(algo.IsDone(),'miss')
            algo.SimplifyResult()
            value=algo.Shape()
            solids=parts(value,TopAbs_SOLID)
            if mode=='Join':
                require(len(solids)==1,'miss')
                tool=solids[0]
            else:
                if mode=='Cut':
                    require(volume(value)<volume(target)-1e-9,'miss')
                else:
                    require(len(solids)>0,'miss')
                output.extend(solids)
        if mode=='Join':
            output=[tool]
        require(output,'empty')
        require(len(output)<=100,'limit')
        return dict(Bodies=[result(x) for x in output])
    if op=='Load':
        return dict(Bodies=[result(s) for s in shapes])
    if op in ('Import','STEP'):
        with tempfile.TemporaryDirectory() as tmp:
            path=os.path.join(tmp,'exchange.step')
            if op=='Import':
                with open(path,'wb') as f:
                    f.write(base64.b64decode(q['file']))
                reader=STEPControl_Reader()
                require(reader.ReadFile(path)==IFSelect_RetDone and reader.TransferRoots()>0)
                s=reader.OneShape()
            else:
                writer=STEPControl_Writer()
                for body in shapes:
                    require(writer.Transfer(body,STEPControl_AsIs)==IFSelect_RetDone)
                require(writer.Write(path)==IFSelect_RetDone)
                with open(path,'rb') as f:
                    return dict(File=base64.b64encode(f.read()).decode())
    elif op in ('Mirror','Rectangular','Circular'):
        return dict(Bodies=[result(x) for x in features.transform(shapes[0],q)])
    elif op in ('Loft','Sweep','Revolve'):
        s=features.from_sketch(q)
    elif op in ('Thread','Shell'):
        target=shapes[0]
        face=parts(target,TopAbs_FACE)[q['face']]
        s=features.shell(target,face,q['size']) if op=='Shell' else features.thread(target,face,q['pitch'],q['left'])
        require(volume(s)<volume(target)-1e-9,'miss')
    elif op=='RegionTool':s=region_tool(q)
    elif op=='Extrude':
        normal=q['normal']
        if q['radius']>0:
            s=BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(*q['center']),gp_Dir(*normal)),q['radius'],q['height']).Shape()
        else:
            wire=BRepBuilderAPI_MakePolygon()
            for p in q['points']:
                wire.Add(gp_Pnt(*p))
            wire.Close()
            face=BRepBuilderAPI_MakeFace(wire.Wire()).Face()
            require(BRepCheck_Analyzer(face).IsValid())
            s=BRepPrimAPI_MakePrism(face,gp_Vec(*normal).Multiplied(q['height'])).Shape()
    elif op=='Hole':
        target=shapes[0]
        tool=BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(*q['center']),gp_Dir(*q['normal'])),q['radius'],q['height']).Shape()
        s=BRepAlgoAPI_Cut(target,tool).Shape()
        require(volume(s)<volume(target)-1e-9,'miss')
    elif op in ('Cut','Join','Intersect'):
        a,b=shapes
        algo={'Cut':BRepAlgoAPI_Cut,'Join':BRepAlgoAPI_Fuse,'Intersect':BRepAlgoAPI_Common}[op](a,b)
        algo.SimplifyResult()
        s=algo.Shape()
        if op=='Cut':
            require(volume(s)<volume(a)-1e-9,'miss')
    elif op in ('Fillet','Chamfer'):
        a=shapes[0]
        algo=(BRepFilletAPI_MakeFillet if op=='Fillet' else BRepFilletAPI_MakeChamfer)(a)
        edges=parts(a,TopAbs_EDGE)
        for i in q['ids']:
            require(0<=i<len(edges))
            algo.Add(q['size'],TopoDS.Edge(edges[i]))
        algo.Build()
        require(algo.IsDone())
        s=algo.Shape()
    else:
        raise ValueError('invalid')
    solids=parts(s,TopAbs_SOLID)
    require(len(solids)>0,'empty')
    require(len(solids)<=100,'limit')
    require(op!='Join' or len(solids)==1,'miss')
    return dict(Bodies=[result(x) for x in solids])

if __name__=='__main__':
    for line in sys.stdin:
        try:
            response=json.dumps(build(json.loads(line)),allow_nan=False,separators=(',',':'))
        except Exception as e:
            response=json.dumps(dict(Error=str(e)[:220] or 'invalid'))
        print('\n@CAD@'+response,flush=True)
