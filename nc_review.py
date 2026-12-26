"""Independent check of the virtual MillPlate fixture. No controller or serial I/O."""
import sys,math,pathlib,re
sample=pathlib.Path(sys.argv[1]).read_text('ascii').splitlines()
def require(ok,desc):
    if not ok: raise ValueError(desc)
require(sample[0].startswith('(CONTOUR SIM 3X V1 - SIMULATION ONLY'), 'Unexpected post')
require(sample[2:5]==['G21 G17 G90 G94 G54','G0 Z10','M3 S9000'] and sample[-2:]==['M5','M30'],'Modal setup')
moves=0
seconds=length=0.
tip=[0.,0.,10.]
# 0.25 mm cells. Reconstruct the swept disks directly from the exported commands.
grid=[[0.]*480 for _ in range(320)]
for line in sample[5:-2]:
    if line.startswith('(') and line.endswith(')'): continue
    require(re.fullmatch(r'G[01] X-?[0-9.]+ Y-?[0-9.]+ Z-?[0-9.]+( F[0-9.]+)?',line),line)
    words=line.split()
    x,y,z=tip
    X,Y,Z=[float(token[1:]) for token in words[1:4]]
    require(0<=X<=120 and 0<=Y<=80 and -16<=Z<=10,'Envelope')
    require((x==X and y==Y) or z==Z,'Nonorthogonal plunge')
    if words[0]=='G0':
        require(z==Z==10 and len(words)==4,'Rapid')
        feed=4000
    else:
        feed=float(words[4][1:])
        require(feed==(120 if z!=Z else 600),'Unexpected F')
    d=math.dist(tip,[X,Y,Z]);seconds+=60*d/feed;length+=d
    # The test has two box fixtures and a 32 mm stickout.
    if min(z,Z)<=6:
        for i in range(math.ceil(d*10)+1):
            t=min(1.,i/max(.000001,10*d))
            a=x+t*(X-x);b=y+t*(Y-y)
            for l in (0,110):
                require(math.hypot(a-min(l+10,max(l,a)),b-min(50,max(30,b)))>4,'Clamp collision')
    if Z<0:
        require(x==X or y==Y,'Test uses orthogonal feeds')
        for row in range(max(0,int(4*(min(y,Y)-4))),min(320,math.ceil(4*(max(y,Y)+4)))):
            for col in range(max(0,int(4*(min(x,X)-4))),min(480,math.ceil(4*(max(x,X)+4)))):
                a,b=(col+.5)/4,(row+.5)/4
                dx=max(0,min(x,X)-a,a-max(x,X));dy=max(0,min(y,Y)-b,b-max(y,Y))
                if math.hypot(dx,dy)<=4:grid[row][col]=min(grid[row][col],Z)
    tip=[X,Y,Z];moves+=1
require(tip[2]==10,'Retract')
for row in range(320):
    for col in range(480):
        a,b=(col+.5)/4,(row+.5)/4
        expected=-6 if math.hypot(max(0,abs(a-60)-28),max(0,abs(b-40)-16))<=4 else 0
        if math.hypot(abs(a-60)-45,abs(b-40)-28)<=4:expected=-12
        require(grid[row][col]==expected,f'Material mismatch at X{a} Y{b}')
print(f'{moves} moves, {length:.3f} mm, {seconds:.2f} seconds. 153600 sample cells match the test drawing.')
