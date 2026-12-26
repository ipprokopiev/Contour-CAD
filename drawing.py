"""One vector drawing model shared by the preview, PDF and DXF writers."""
import os, io, math, base64
from OCP.HLRBRep import HLRBRep_Algo,HLRBRep_HLRToShape
from OCP.HLRAlgo import HLRAlgo_Projector
from OCP.gp import gp_Ax2,gp_Pnt,gp_Dir
from OCP.BRepLib import BRepLib
from OCP.TopAbs import TopAbs_EDGE,TopAbs_FACE
from OCP.TopExp import TopExp
from OCP.TopoDS import TopoDS
from OCP.collections import IndexedMap_TopoDS_Shape_TopTools_ShapeMapHasher as ShapeMap
from OCP.BRepAdaptor import BRepAdaptor_Curve,BRepAdaptor_Surface
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.BRepPrimAPI import BRepPrimAPI_MakeBox
from OCP.BRepAlgoAPI import BRepAlgoAPI_Common
from OCP.GeomAbs import GeomAbs_Line, GeomAbs_Circle,GeomAbs_Plane
from reportlab.pdfgen import canvas
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.lib.units import mm
from PIL import Image,ImageDraw,ImageFont

font=os.path.join(os.environ.get('WINDIR','C:/Windows'),'Fonts','arial.ttf')
pdfmetrics.registerFont(TTFont('CAD',font))
def enc(b):
    return base64.b64encode(b).decode('ascii')

def parts(s,typ):
    if s.IsNull():return []
    items=ShapeMap()
    TopExp.MapShapes_s(s,typ,items)
    return [items.FindKey(i+1) for i in range(items.Extent())]

def segments(s,section=False):
    for edge in parts(s,TopAbs_EDGE):
        curve=BRepAdaptor_Curve(TopoDS.Edge(edge))
        a,b=curve.FirstParameter(),curve.LastParameter()
        typ=curve.GetType()
        circle=None
        n=1 if typ==GeomAbs_Line else 96
        if typ==GeomAbs_Circle:
            c=curve.Circle()
            if abs(b-a-2*math.pi)<1e-5 and not section:
                circle=(*c.Location().Coord()[:2],c.Radius())
            n=max(6,min(720,math.ceil(abs(b-a)*max(18,math.sqrt(c.Radius()/0.04)))))
        points=[]
        for i in range(n+1):
            x,y,z=curve.Value(a+(b-a)*i/n).Coord()
            points.append((x,z if section else y))
        yield points,circle

def project(shapes,direction,right,hidden):
    algo=HLRBRep_Algo()
    for shape in shapes:
        algo.Add(shape)
    algo.Projector(HLRAlgo_Projector(gp_Ax2(gp_Pnt(),gp_Dir(*direction),gp_Dir(*right))))
    algo.Update()
    algo.Hide()
    out=HLRBRep_HLRToShape(algo)
    paths=[]
    sets=[('EDGE',out.VCompound()),('EDGE',out.OutLineVCompound())]
    if hidden:sets=[('HIDDEN',out.HCompound()),('HIDDEN',out.OutLineHCompound())]+sets
    for layer,s in sets:
        if s.IsNull():continue
        BRepLib.BuildCurves3d_s(s)
        for pts,c in segments(s):
            paths.append((layer,pts,c))
    return paths

def section(shapes,box):
    x,y,z,X,Y,Z=box
    mid=(y+Y)/2
    tool=BRepPrimAPI_MakeBox(gp_Pnt(x-1,mid,z-1),gp_Pnt(X+1,Y+1,Z+1)).Shape()
    cut=[]
    regions=[]
    for shape in shapes:
        clip=BRepAlgoAPI_Common(shape,tool)
        if not clip.IsDone():raise ValueError('Section')
        part=clip.Shape()
        faces=parts(part,TopAbs_FACE)
        if faces:cut.append(part)
        for f in faces:
            surf=BRepAdaptor_Surface(TopoDS.Face(f))
            if surf.GetType()!=GeomAbs_Plane:continue
            plane=surf.Plane()
            if abs(plane.Axis().Direction().Y())<.999999 or abs(plane.Location().Y()-mid)>1e-5:continue
            edges=[]
            for pts,_ in segments(f,True):edges.extend(zip(pts,pts[1:]))
            if edges:regions.append(edges)
    if not regions:raise ValueError('No material at section / Няма материал в разреза')
    return cut,regions

def hatch(edges,gap):
    vals=[a[1]-a[0] for a,b in edges]+[b[1]-b[0] for a,b in edges]
    low=min(vals)
    for i in range(1,1+min(2000,int((max(vals)-low)/gap))):
        level=low+i*gap
        points=[]
        for a,b in edges:
            p=a[1]-a[0];q=b[1]-b[0]
            if (p>level)==(q>level):continue
            x=a[0]+(level-p)*(b[0]-a[0])/(q-p)
            points.append((x,x+level))
        points.sort()
        for u,v in zip(points[::2],points[1::2]):yield u,v

colors={'EDGE':'#132d40','HIDDEN':'#71808a','CENTER':'#157091','DIM':'#1b5872','FRAME':'#15354b','HATCH':'#627f8b'}
widths={'EDGE':.38,'HIDDEN':.18,'CENTER':.15,'DIM':.2,'FRAME':.28,'HATCH':.16}
def dxf_string(text):
    return ''.join(ch if 32<=ord(ch)<127 else '\\U+%04X'%ord(ch) for ch in text)

class Page:
    def __init__(self,w,h,title):
        self.w,self.h=w,h
        self.buf=io.BytesIO()
        self.pdf=canvas.Canvas(self.buf,pagesize=(w*mm,h*mm),pageCompression=1)
        self.pdf.setTitle(title)
        self.res=2300/w
        self.img=Image.new('RGB',(2300,round(h*self.res)),'white')
        self.draw=ImageDraw.Draw(self.img)
        self.fonts={}
        self.dxf=['0','SECTION','2','HEADER','9','$ACADVER','1','AC1015','9','$INSUNITS','70','4','0','ENDSEC',
            '0','SECTION','2','TABLES','0','TABLE','2','LAYER','5','1','100','AcDbSymbolTable','70',str(len(colors)+1)]
        self.handle=16
        for name in ['0',*colors]:
            self.handle+=1
            self.dxf.extend(['0','LAYER','5',format(self.handle,'X'),'330','1','100','AcDbSymbolTableRecord','100','AcDbLayerTableRecord','2',name,'70','0','62','7','6','CONTINUOUS'])
        self.dxf.extend(['0','ENDTAB','0','ENDSEC','0','SECTION','2','ENTITIES'])
    def entity(self,kind,layer,fields):
        self.handle+=1
        self.dxf.extend(['0',kind,'5',format(self.handle,'X'),'100','AcDbEntity','8',layer,'100','AcDb'+kind.title(),*fields])
        if kind=='TEXT':self.dxf.extend(['100','AcDbText'])
    def path(self,pts,layer='EDGE',circle=None):
        if len(pts)<2:return
        if layer in ('HIDDEN','CENTER'):
            phase=0
            for (x,y),(X,Y) in zip(pts,pts[1:]):
                dist=math.hypot(X-x,Y-y)
                if dist<1e-7:continue
                length=2.2 if layer=='HIDDEN' else 4.2
                t=0
                while t<dist-1e-7:
                    draw=phase<length-1e-7
                    end=min(dist,t+(length if draw else length+1.1)-phase)
                    if draw:self.stroke([(x+t*(X-x)/dist,y+t*(Y-y)/dist),(x+end*(X-x)/dist,y+end*(Y-y)/dist)],layer)
                    phase+=end-t;t=end
                    if phase>=length+1.1-1e-7:phase=0
            return
        self.stroke(pts,layer,circle)
    def stroke(self,pts,layer,circle=None):
        pdf=self.pdf
        pdf.setStrokeColor(colors[layer]);pdf.setLineWidth(widths[layer]*mm)
        path=pdf.beginPath();path.moveTo(pts[0][0]*mm,pts[0][1]*mm)
        for x,y in pts[1:]:path.lineTo(x*mm,y*mm)
        pdf.drawPath(path)
        if self.draw:
            self.draw.line([(x*self.res,(self.h-y)*self.res) for x,y in pts],fill=colors[layer],width=max(1,round(widths[layer]*self.res)))
            if circle:
                x,y,r=circle
                self.entity('CIRCLE',layer,['10',str(x),'20',str(y),'40',str(r)])
            else:
                for (x,y),(X,Y) in zip(pts,pts[1:]):
                    if abs(x-X)+abs(y-Y)<1.e-7:continue
                    self.entity('LINE',layer,['10',str(x),'20',str(y),'11',str(X),'21',str(Y)])
    def line(self,x,y,X,Y,layer='FRAME'):
        self.path([(x,y),(X,Y)],layer)
    def rect(self,x,y,w,h):
        self.path([(x,y),(x+w,y),(x+w,y+h),(x,y+h),(x,y)],'FRAME')
    def text(self,x,y,text,height=3,limit=120,center=False):
        text=' '.join(str(text).split())[:110]
        height=min(height,limit/max(.01,pdfmetrics.stringWidth(text,'CAD',1)))
        if center:x-=pdfmetrics.stringWidth(text,'CAD',height)/2
        self.pdf.setFillColor(colors['FRAME']);self.pdf.setFont('CAD',height*mm)
        self.pdf.drawString(x*mm,y*mm,text)
        if self.draw:
            px=max(5,round(height*self.res))
            if px not in self.fonts:self.fonts[px]=ImageFont.truetype(font,px)
            self.draw.text((x*self.res,(self.h-y)*self.res),text,font=self.fonts[px],anchor='ls',fill=colors['FRAME'])
            self.entity('TEXT','FRAME',['10',str(x),'20',str(y),'40',str(height*.74),'1',dxf_string(text)])
    def dim(self,x,y,X,Y,value,vertical=False):
        def ln(*p):self.line(*p,'DIM')
        if vertical:
            a=x-9;ln(x-1,y,a-2,y);ln(x-1,Y,a-2,Y);ln(a,y,a,Y)
            for t,k in [(y,1),(Y,-1)]:
                for u in (-.7,.7):ln(a,t,a+u,t+2.2*k)
            self.text(a-5,(y+Y)/2,value,3,8,True)
        else:
            a=y-8;ln(x,y-1,x,a-2);ln(X,y-1,X,a-2);ln(x,a,X,a)
            for t,k in [(x,1),(X,-1)]:
                for u in (-.7,.7):ln(t,a,t+2.2*k,a+u)
            self.text((x+X)/2,a-4,value,3,22,True)
    def finish(self,bom,en):
        if bom:
            self.draw=None
            for i,(name,count) in enumerate(bom):
                row=i%23
                if row==0:
                    self.pdf.showPage()
                    self.rect(8,8,self.w-16,self.h-16)
                    self.text(15,self.h-21,'PARTS LIST' if en else 'СПЕЦИФИКАЦИЯ',5)
                    self.text(15,self.h-31,'№')
                    self.text(35,self.h-31,'Component' if en else 'Компонент')
                    self.text(self.w-42,self.h-31,'Quantity' if en else 'Брой')
                y=self.h-39-6.8*row
                self.line(14,y+4.8,self.w-14,y+4.8)
                self.text(15,y,i+1);self.text(35,y,name,3,self.w-85);self.text(self.w-42,y,count)
        self.pdf.save()
        self.dxf.extend(['0','ENDSEC','0','EOF'])
        image=io.BytesIO();self.img.save(image,'PNG')
        return dict(Pdf=enc(self.buf.getvalue()),Dxf=enc(('\r\n'.join(self.dxf)+'\r\n').encode('ascii')),Preview=enc(image.getvalue()))

def num(x):return ('%.3f'%x).rstrip('0').rstrip('.')
def sheet(shapes,q):
    en=q['en']
    def tr(bg,eng):return eng if en else bg
    w,h={'A4':(297,210),'A3':(420,297),'A2':(594,420),'A1':(841,594),'A0':(1189,841)}[q['paper']]
    if q.get('portrait'):w,h=h,w
    first=q.get('first',False)
    page=Page(w,h,q['title'])
    box=Bnd_Box()
    for shape in shapes:BRepBndLib.AddOptimal_s(shape,box,False,False)
    bounds=box.CornerMin().Coord()+box.CornerMax().Coord()
    x,y,z,X,Y,Z=bounds;dx,dy,dz=X-x,Y-y,Z-z
    cellw=(w-20)/2;cellh=(h-45)/2
    hidden=q['hidden']
    cut,regions=section(shapes,bounds) if q['section'] else (shapes,[])
    views=[
        (tr('ОТГОРЕ','TOP'),0,1,dx,dy,project(shapes,(0,0,1),(1,0,0),hidden)),
        (tr('РАЗРЕЗ A–A','SECTION A–A') if regions else tr('ОТПРЕД','FRONT'),0,0,dx,dz,project(cut,(0,-1,0),(1,0,0),hidden and not regions)),
        (tr('ОТДЯСНО','RIGHT'),1,0,dy,dz,project(shapes,(1,0,0),(0,1,0),hidden)),
        (tr('ИЗОМЕТРИЯ','ISOMETRIC'),1,1,0,0,project(shapes,(1,-1,1),(1,1,0),False))]
    limits=[]
    for _,_,_,_,_,paths in views:
        pts=[p for layer,line,c in paths for p in line]
        if not pts:raise ValueError('Projection unavailable')
        a,b=zip(*pts);limits.append((min(a),min(b),max(a),max(b)))
    fit=min(min((cellw-44)/max(.001,c-a),(cellh-32)/max(.001,d-b)) for a,b,c,d in limits)
    scale=q['scale'] or next((f for f in [10,5,2,1,.5,.4,.25,.2,.1,.05,.02,.01,.005,.001] if f<=fit),fit*.95)
    if scale>fit+1e-7:raise ValueError('Мащабът не се побира / Scale does not fit')
    ratio=(num(scale)+':1') if scale>=1 else ('1:'+num(1/scale))
    page.rect(7,7,w-14,h-14)
    for index,(title,col,row,sx,sy,paths) in enumerate(views):
        if first:col,row=1-col,1-row
        a,b,c,d=limits[index];cx=10+cellw*(col+.5);cy=36+cellh*(row+.5)-1
        ox=cx-(a+c)*scale/2;oy=cy-(b+d)*scale/2
        def P(pt):return (ox+pt[0]*scale,oy+pt[1]*scale)
        page.text(cx,36+cellh*(row+1)-6,title,3.2,70,True)
        if index==1:
            for region in regions:
                for start,end in hatch(region,3/scale):page.path([P(start),P(end)],'HATCH')
        circles={}
        for layer,pts,circle in paths:
            raw=None
            if circle and layer=='EDGE':
                px,py=P(circle);r=circle[2]*scale;raw=(px,py,r)
                circles[(round(px,4),round(py,4),round(r,4))]=raw
            page.path([P(t) for t in pts],layer,raw)
        if index==0 and regions:
            Y0=oy+(y+Y)*scale/2
            page.line(P((a,0))[0]-3,Y0,P((c,0))[0]+3,Y0,'CENTER')
            for pos in [P((a,0))[0]-6,P((c,0))[0]+6]:page.text(pos,Y0+1,'A',3,6,True)
        if index<3 and q['dimensions']:
            for px,py,r in circles.values():
                if r>.9:
                    page.line(px-r-1,py,px+r+1,py,'CENTER')
                    page.line(px,py-r-1,px,py+r+1,'CENTER')
            l,t=P((a,b));r,u=P((c,d))
            if index==0:page.dim(l,t,r,t,num(dx))
            if index!=1:page.dim(l,t,l,u,num(sy),True)
            if index==0 and circles:
                group={}
                for px,py,radius in circles.values():
                    key=num(2*radius/scale)
                    group[key]=group.get(key,0)+1
                desc='    '.join((str(cnt)+'× ' if cnt>1 else '')+'Ø'+diam for diam,cnt in sorted(group.items(),key=lambda s:float(s[0]))[:5])
                page.text(cx,36+cellh*(row+1)-10,desc,2.7,cellw-12,True)
    page.line(7,31,w-7,31)
    page.line(w-114,7,w-114,31);page.line(w-46,7,w-46,31)
    page.text(12,21,q['title'],5,w-135)
    page.text(12,12,q['note'] or tr('Размери в mm. Не измервайте от листа.','Dimensions in mm. Do not scale drawing.'),3,w-135)
    page.text(w-110,23,'CONTOUR CAD   /   0.9.1',3.3,60)
    page.text(w-110,15,tr('Мащаб  ','Scale  ')+ratio+'   ·   '+q['paper']+'   ·   mm',3,61)
    page.text(w-110,9,tr('Проекция по първи метод','First-angle projection') if first else tr('Проекция по трети метод','Third-angle projection'),2.6,60)
    page.text(w-42,23,q['number'],3.8,31)
    page.text(w-42,14,tr('Рев. ','Rev. ')+q['revision'],3,31)
    page.text(w-42,9,q['date'],2.5,31)
    result=page.finish(q.get('bom'),en)
    result['Scale']=ratio
    return result






