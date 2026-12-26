"""Parametric constant-width bent sheet. Lengths refer to straight tangent runs."""
import math,base64
from OCP.gp import gp_Pnt,gp_Vec,gp_Dir,gp_Ax2
from OCP.GC import GC_MakeArcOfCircle
from OCP.BRepBuilderAPI import BRepBuilderAPI_MakeEdge,BRepBuilderAPI_MakeWire,BRepBuilderAPI_MakeFace,BRepBuilderAPI_MakePolygon
from OCP.BRepPrimAPI import BRepPrimAPI_MakePrism,BRepPrimAPI_MakeCylinder
from OCP.BRepAlgoAPI import BRepAlgoAPI_Cut,BRepAlgoAPI_Fuse
from OCP.BRepExtrema import BRepExtrema_DistShapeShape
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.ShapeUpgrade import ShapeUpgrade_UnifySameDomain
from OCP.TopAbs import TopAbs_SOLID
from OCP.TopExp import TopExp
from OCP.collections import IndexedMap_TopoDS_Shape_TopTools_ShapeMapHasher as ShapeMap

def check(ok,msg):
    if not ok: raise ValueError(msg)

def only(s):
    solids=ShapeMap()
    TopExp.MapShapes_s(s,TopAbs_SOLID,solids)
    check(solids.Extent()==1 and BRepCheck_Analyzer(s).IsValid(),'Самопресичане или разделен детайл / Overlap or split part')
    return solids.FindKey(1)

def prism(coords,delta):
    loop=BRepBuilderAPI_MakePolygon()
    for p in coords:loop.Add(gp_Pnt(*p))
    loop.Close()
    return BRepPrimAPI_MakePrism(BRepBuilderAPI_MakeFace(loop.Wire()).Face(),gp_Vec(*delta)).Shape()

def boolean(a,b,join=False):
    op=(BRepAlgoAPI_Fuse if join else BRepAlgoAPI_Cut)(a,b)
    check(op.IsDone(),'Грешка при изрязване / Boolean failed')
    return only(op.Shape())

def dxf(outline,holes,bends):
    layers={'0':7,'CUT':7,'BEND_UP':5,'BEND_DOWN':1}
    tags=['0','SECTION','2','HEADER','9','$ACADVER','1','AC1015','9','$INSUNITS','70','4','0','ENDSEC',
          '0','SECTION','2','TABLES','0','TABLE','2','LAYER','5','1','100','AcDbSymbolTable','70',str(len(layers))]
    for i,(name,color) in enumerate(layers.items()):
        tags.extend(['0','LAYER','5',str(i+2),'330','1','100','AcDbSymbolTableRecord','100','AcDbLayerTableRecord','2',name,'70','0','62',str(color),'6','CONTINUOUS'])
    tags.extend(['0','ENDTAB','0','ENDSEC','0','SECTION','2','ENTITIES'])
    def entity(layer,x,y,*end):
        kind='Line' if len(end)==2 else 'Circle'
        tags.extend(['0',kind.upper(),'5',format(len(tags),'X'),'100','AcDbEntity','8',layer,'100','AcDb'+kind,'10',str(x),'20',str(y)])
        tags.extend(['11',str(end[0]),'21',str(end[1])] if len(end)==2 else ['40',str(end[0])])
    for a,b in zip(outline,outline[1:]+outline[:1]):entity('CUT',*a,*b)
    for x,y,d in holes:entity('CUT',x,y,d/2)
    for x,y,Y,angle,_ in bends:entity('BEND_UP' if angle>0 else 'BEND_DOWN',x,y,x,Y)
    tags.extend(['0','ENDSEC','0','EOF'])
    return base64.b64encode(('\r\n'.join(tags)+'\r\n').encode('ascii')).decode()

def sheet(m,result,preview):
    t,r,k,w,g=(m[key] for key in ['T','R','K','Width','Relief'])
    lengths,angles,holes,table=(m[key] for key in ['Runs','Angles','Holes','Table'])
    check(0.05<=t<=100 and .05<=r<=1000 and 0<=k<=1 and .1<=w<=50000 and 0<=g<w/2-.01,'Дебелина, радиус, K или освобождаване / Thickness, radius, K or relief')
    check(1<=len(lengths)<=21 and len(angles)+1==len(lengths) and len(holes)<=60 and len(table)<=40,'Проверете броя на полетата / Check row counts')
    check(all(0.1<=s<=50000 for s in lengths) and all(1<=abs(a)<=180 for a in angles),'Прави участъци ≥ 0.1 mm, ъгли ±1° … ±180° / Check lengths and angles')
    rates=dict(table)
    check(len(rates)==len(table) and all(1<=a<=180 and .001<=b<=10000 for a,b in rates.items()),'Невалидна компенсация / Invalid allowance table')
    # Mid-thickness arc for the solid. Only the developed length uses K.
    p=0j;rot=1+0j;along=0.;rho=r+t/2
    sides=[[],[]];runs=[];bends=[];bottom=[(0.,0.)]
    for i,s in enumerate(lengths):
        start=p;end=p+s*rot
        left=t/2 if i and g else 0
        right=t/2 if i<len(angles) and g else 0
        check(s>left+right+.001,'Застъпени освобождавания / Overlapping reliefs')
        runs.append((along,s,start,rot,left,right))
        for path,sign in zip(sides,[-1,1]):
            offset=1j*rot*sign*t/2
            path.append((start+offset,end+offset))
        along+=s;p=end
        if i==len(angles):break
        angle=angles[i];turn=math.radians(angle)
        direction=1 if angle>0 else -1
        c=p+direction*rho*rot*1j
        half=complex(math.cos(turn/2),math.sin(turn/2))
        u=rot*half**2
        for path,sign in zip(sides,[-1,1]):
            v=-1j*rot*(direction*rho-sign*t/2)
            path.append((c+v,c+v*half,c+v*half**2))
        p=c-direction*rho*u*1j;rot=u
        ba=rates.get(abs(angle),abs(turn)*(r+k*t))
        if g:bottom.extend([(along-t/2,0),(along-t/2,g),(along+ba+t/2,g),(along+ba+t/2,0)])
        bends.append([along+ba/2,g,w-g,angle,ba])
        along+=ba
    bottom.append((along,0.))
    outline=bottom+[(x,w-y) for x,y in reversed(bottom)]
    # Boundaries must not touch except at adjacent endpoints.
    lower,upper=sides
    chain=lower+[(lower[-1][-1],upper[-1][-1])]+[edge[::-1] for edge in reversed(upper)]+[(upper[0][0],lower[0][0])]
    def xyz(a,y):return (a.real,y,a.imag)
    def edge(path):
        pts=[gp_Pnt(*xyz(pt,g)) for pt in path]
        if len(pts)==2:return BRepBuilderAPI_MakeEdge(*pts).Edge()
        return BRepBuilderAPI_MakeEdge(GC_MakeArcOfCircle(*pts).Value()).Edge()
    wire=BRepBuilderAPI_MakeWire()
    edges=[]
    for i,path in enumerate(chain):
        e=edge(path)
        for j,other in enumerate(edges[:-1]):
            if j==0 and i==len(chain)-1:continue
            dist=BRepExtrema_DistShapeShape(e,other)
            check(dist.IsDone() and dist.Value()>1.e-6,'Самопресичане на сгънатия детайл / Folded profile overlaps')
        edges.append(e);wire.Add(e)
    face=BRepBuilderAPI_MakeFace(wire.Wire()).Face()
    check(BRepCheck_Analyzer(face).IsValid(),'Самопресичане / Overlap')
    folded=only(BRepPrimAPI_MakePrism(face,gp_Vec(0,w-2*g,0)).Shape())
    if g:
        for x,s,a,u,left,right in runs:
            b=a+s*u;off=1j*u*t/2
            quad=[a+u*left-off,b-u*right-off,b-u*right+off,a+u*left+off]
            for y in [0,w-g]:
                folded=boolean(folded,prism([xyz(pt,y) for pt in quad],(0,g,0)),True)
        clean=ShapeUpgrade_UnifySameDomain(folded,True,True,False);clean.Build();folded=only(clean.Shape())
    flat=prism([(x,y,0) for x,y in outline],(0,0,t))
    for i,(x,y,d) in enumerate(holes):
        rad=d/2
        check(.05<=rad and rad<y<w-rad and all(math.hypot(x-X,y-Y)>rad+D/2+1.e-6 for X,Y,D in holes[:i]),'Застъпване на отвори или ръб / Hole overlap or edge clash')
        hit=next((v for v in runs if v[0]+v[4]+rad<x<v[0]+v[1]-v[5]-rad),None)
        check(hit,'Отвор пресича сгъвка, освобождаване или край / Hole crosses bend, relief or end')
        x0,s,a,u,_,_=hit
        start=a+u*(x-x0)-1j*u*(t/2+.001)
        axis=gp_Ax2(gp_Pnt(*xyz(start,y)),gp_Dir(*xyz(u*1j,0)))
        folded=boolean(folded,BRepPrimAPI_MakeCylinder(axis,rad,t+.002).Shape())
        flat=boolean(flat,BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(x,y,-1),gp_Dir(0,0,1)),rad,t+2).Shape())
    response=dict(Bodies=[result(folded)])
    if preview:
        response.update(Flat=result(flat),Outline=outline,Bends=bends,Length=along,Dxf=dxf(outline,holes,bends))
    return response

def frame(m,result,preview):
    X,Y,H,a,t,stock,kerf,weld=(m[key] for key in ['X','Y','Height','Size','T','Stock','Kerf','Weld'])
    cross=m['Cross'];mitre=m['Mitre'];shelf=m['Shelf'];custom=m['Axes']
    check(2<=a<=1500 and (t==0 or .1<=t<a/2-.05),'Проверете сечението / Invalid square profile')
    check(1<=stock<=100000 and 0<=kerf<=100 and 0<=weld<=a/3,'Проверете пръта, среза и шева / Check stock, kerf and fillet size')
    solids=[];cuts=[];welds=[]
    def bar(label,length,point,miter=False):
        check(.05<=length<=50000 and (not miter or length>2*a),'Твърде къс профил / Invalid member length')
        def shape(inset):
            height=m.get("Depth",a) if custom and m.get("Profile",0)==1 else a
            check(2<=height<=1500 and height>2*t+.05,"Проверете височината на сечението / Invalid profile height")
            d=inset
            e=a-inset
            # The inner void passes through the oblique and square end planes.
            over=1 if inset else 0
            lo=d if miter else 0
            hi=e if miter else 0
            points=[(lo-over,d),(length-lo+over,d),(length-hi+over,e),(hi-over,e)]
            if inset:
                points=[(x-2*a if i in (0,3) else x+2*a,y) for i,(x,y) in enumerate(points)]
            base=[point(x,y,inset) for x,y in points]
            delta=tuple(c-b for b,c in zip(base[0],point(*points[0],height-inset)))
            return prism(base,delta)
        if custom and m.get('Profile',0)==2:
            axis=gp_Ax2(origin,gp_Dir(delta))
            s=BRepPrimAPI_MakeCylinder(axis,a/2,length).Shape()
            if t:
                start=origin.Translated(d.Multiplied(-1))
                tool=BRepPrimAPI_MakeCylinder(gp_Ax2(start,gp_Dir(delta)),a/2-t,length+2).Shape()
                s=boolean(s,tool)
        else:
            s=shape(0)
            if t:s=boolean(s,shape(t))
        cuts.append(dict(Id=len(solids)+1,Role=label,Length=length,Angle=45 if miter else 90))
        solids.append(s)
    if custom:
        check(len(custom)<=60,'До 60 оси / Up to 60 axes')
        for line in custom:
            check(len(line)==6 and all(abs(v)<=1e5 for v in line),'XYZ')
            origin=gp_Pnt(*line[:3]);delta=gp_Vec(origin,gp_Pnt(*line[3:]))
            check(delta.Magnitude()>.05,'Нулева ос / Zero-length axis')
            d=delta.Normalized();u=gp_Vec(0,0,1)
            depth=m.get('Depth',a) if m.get('Profile',0)==1 else a
            if abs(d.Z())>=.99:u=gp_Vec(0,1,0)
            u=u.Crossed(d).Normalized();v=d.Crossed(u)
            def point(x,y,z):
                return origin.Translated(d.Multiplied(x).Added(u.Multiplied(y-a/2)).Added(v.Multiplied(z-depth/2))).Coord()
            bar('Axis',delta.Magnitude(),point)
    else:
        check(2*a+2*weld+.1<X<=50000 and 2*a+.1<Y<=50000 and (H==0 or a+weld+.1<H<=50000),'Недостатъчно място за профилите / Insufficient frame clearance')
        check(isinstance(cross,int) and 0<=cross<=30 and (not cross or (X-2*a)/(cross+1)>a),'Застъпени напречници / Crossbars overlap')
        check(shelf==0 or 0<shelf<H-2*a-weld-.1,'Проверете нивото на рафта / Invalid shelf level')
        z0=max(0,H-a)
        for side in [0,1]:
            bar('Rail',X,lambda x,y,z:(x,Y-y if side else y,z0+z),mitre)
            bar('End',Y if mitre else Y-2*a,lambda x,y,z:(X-y if side else y,x+(0 if mitre else a),z0+z),mitre)
        for i in range(cross):
            center=a+(i+1)*(X-2*a)/(cross+1)
            bar('Brace',Y-2*a,lambda x,y,z:(center-a/2+y,x+a,z0+z))
        if H:
            for x0 in [0,X-a]:
                for y0 in [0,Y-a]:
                    bar('Leg',z0,lambda x,y,z:(x0+y,y0+z,x))
            if shelf:
                for side in [0,1]:
                    bar('ShelfX',X-2*a,lambda x,y,z:(a+x,(Y-a if side else 0)+y,shelf+z))
                    bar('ShelfY',Y-2*a,lambda x,y,z:((X-a if side else 0)+y,a+x,shelf+z))
            if weld:
                for x0,sign in [(a,1),(X-a,-1)]:
                    for y0 in [0,Y-a]:
                        welds.append(prism([(x0,y0,z0),(x0+sign*weld,y0,z0),(x0,y0,z0-weld)],(0,a,0)))
    # First fit decreasing. Do not charge a saw pass after an exact end-of-stock fit.
    free=[]
    for row in sorted(cuts,key=lambda c:-c['Length']):
        length=row['Length']
        check(length<=stock+1e-7,'Детайл по-дълъг от пръта / Stock too short')
        i=next((i for i,f in enumerate(free) if f+1e-7>=length),len(free))
        if i==len(free):free.append(stock)
        loss=min(kerf,max(0,free[i]-length))
        free[i]=max(0,free[i]-length-loss)
        row.update(Bar=i+1,Loss=loss)
    response=dict(Bodies=[result(s) for s in solids+welds])
    if preview:response.update(Cuts=cuts,Free=free)
    return response


