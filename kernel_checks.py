import sys, os, math
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from kernel import build
def run(op,**kw):
    r=build(dict(op=op,**kw))['Bodies']
    print(op, len(r), r[0]['Volume'],flush=True)
    return r[0]
box=dict(radius=0,normal=[0,0,1],points=[[0,0,0],[40,0,0],[40,30,0],[0,30,0]])
circle=dict(radius=5,center=[0,0,0],normal=[0,0,1])
a=run('Extrude',**box,height=20)
f=next(i for i,v in enumerate(a['Faces']) if v['Normal']==(0.,0.,1.))
s=run('Shell',data=[a['Data']],face=f,size=2)
assert abs(s['Volume']-(24000-36*26*18))<1e-5
run('Mirror',data=[a['Data']],origin=[0,0,0],axis=[1,0,0])
run('Rectangular',data=[a['Data']],counts=[2,2],u=[60,0,0],v=[0,60,0])
run('Circular',data=[a['Data']],count=4,axis=[0,0,1],origin=[0,0,0],angle=360)
run('Sweep',first=circle,path=[[0,0,0],[0,0,25],[20,0,45]])
run('Loft',first=box,sections=[dict(circle,center=[20,15,35])])
ring=run('Revolve',first=circle,origin=[15,0,0],axis=[0,1,0],angle=360)
assert abs(ring['Volume']-30*25*math.pi**2)<1e-4
b=run('Extrude',**circle,height=12)
f=next(i for i,v in enumerate(b['Faces']) if v['Kind']=='cylinder')
run('Thread',data=[b['Data']],face=f,pitch=1.5,left=False)
b=run('Hole',data=[a['Data']],center=[15,15,-1],normal=[0,0,1],height=22,radius=4.25)
f=next(i for i,v in enumerate(b['Faces']) if v['Kind']=='cylinder')
run('Thread',data=[b['Data']],face=f,pitch=1.5,left=True)
