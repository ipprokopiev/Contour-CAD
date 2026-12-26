"""Apply assembly transforms to independent OCCT components."""
from OCP.gp import gp_Trsf
from OCP.BRepBuilderAPI import BRepBuilderAPI_Transform
from OCP.BRepAlgoAPI import BRepAlgoAPI_Common
from OCP.BRepExtrema import BRepExtrema_DistShapeShape
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.BRepGProp import BRepGProp
from OCP.GProp import GProp_GProps

def position(shapes, poses):
    result=[]
    for p in poses:
        t=gp_Trsf()
        t.SetValues(*p['matrix'])
        result.append(BRepBuilderAPI_Transform(shapes[p['index']],t,True).Shape())
    return result

def inspect(shapes,frames,clearance):
    hits={}
    for step,poses in enumerate(frames):
        items=position(shapes,poses)
        boxes=[]
        for i,s in enumerate(items):
            box=Bnd_Box()
            BRepBndLib.Add_s(s,box)
            box.Enlarge(clearance/2+1e-6)
            for j,b in enumerate(boxes):
                if box.IsOut(b):
                    continue
                op=BRepAlgoAPI_Common(items[j],s)
                if not op.IsDone():
                    raise ValueError('Intersection failure')
                props=GProp_GProps()
                BRepGProp.VolumeProperties_s(op.Shape(),props,1e-7)
                vol=abs(props.Mass())
                distance=0.
                if vol<1.e-7:
                    test=BRepExtrema_DistShapeShape(items[j],s)
                    if not test.IsDone():
                        raise ValueError('Distance failure')
                    distance=test.Value()
                    if distance>clearance+1.e-6:
                        continue
                    vol=0.
                key=(j,i)
                prior=hits.get(key)
                if not prior or vol>prior['Volume'] or distance<prior['Gap']:
                    hits[key]=dict(A=j,B=i,Volume=vol,Gap=distance,Step=step)
            boxes.append(box)
    return dict(Hits=list(hits.values()))
