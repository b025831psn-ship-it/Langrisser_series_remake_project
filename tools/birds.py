"""Draws the birds over the maps: `birds.py pc/Game/look/birds.png`. Seen from above at 45 degrees, flying to the right; eight pictures of one
beat of the wings and a ninth with wings held out. N dots each, 24 to a cell as for the figures."""
import math, sys
from PIL import Image
N=23; K=.72; SIZE=.82
def frame(k,frames=8):
    a=math.radians(8+37*math.cos(2*math.pi*k/frames)) if k<frames else math.radians(9)
    fold=1-.16*max(0,-math.sin(2*math.pi*k/frames)) if k<frames else 1
    # wing outline: (along the body forward, out from the body) in dots
    wing=[(2.6,0),(3.9,4.2),(1.7,8.2),(-2.6,12.0),(-2.2,8.2),(-1.4,4.4),(-2.2,0)]
    wing=[(f*SIZE,o*SIZE) for f,o in wing]
    px={}
    def place(f,o,side):
        up=o*math.sin(a); out=o*math.cos(a)*fold
        return (N/2+f-(1-fold)*o*.5, N/2+side*out*K-up*K)
    def poly(pts,col):
        for y in range(N):
            for x in range(N):
                cx,cy=x+.5,y+.5; ins=False
                for (x1,y1),(x2,y2) in zip(pts,pts[1:]+pts[:1]):
                    if (y1>cy)!=(y2>cy) and cx<(x2-x1)*(cy-y1)/(y2-y1)+x1: ins=not ins
                if ins: px[x,y]=col(cx,cy)
    def wingc(side):
        tip=place(-1,9.2*SIZE,side)[1]; root=place(0,0,side)[1]
        light=side>0
        def c(x,y):
            o=(y-root)/((tip-root) or 1e-6)
            if abs(tip-root)<2: o=.5
            if o>1: return 'd'
            return ('g' if (a>.45 and side>0) or (a<-.1 and side<0) else 'w' if x>N/2-.5+(-2.5*o) else 'g')
        return c
    out=[(f,o) for f,o in wing]
    poly([place(f,o,-1) for f,o in out],wingc(-1))
    # body and tail
    body=[(5.6,-.2),(4.4,-1.6),(1,-1.9),(-3.5,-1.1),(-6.4,-1.7),(-6.4,1.2),(-3.5,.9),(1,1.7),(4.4,1.3)]
    body=[(x*SIZE,y*SIZE) for x,y in body]
    if a>0: poly([place(f,o,1) for f,o in out],wingc(1))
    poly([(N/2+x,N/2+y) for x,y in body],lambda x,y:'w' if y<N/2+.6 else 'g')
    if a<=0: poly([place(f,o,1) for f,o in out],wingc(1))
    px[int(N/2+5.6*SIZE),int(N/2)]=px[int(N/2+5.6*SIZE+1),int(N/2)]='y'
    rim=[(x,y) for x in range(N) for y in range(N) if (x,y) not in px and any((x+i,y+j) in px for i,j in((1,0),(-1,0),(0,1),(0,-1)))]
    im=Image.new('RGBA',(N,N)); C={'w':(240,243,248),'g':(168,180,202),'d':(74,84,108),'y':(226,150,40)}
    for p,c in px.items(): im.putpixel(p,C[c]+(255,))
    for p in rim: im.putpixel(p,(44,54,78,255))
    return im
fr=[frame(k) for k in range(9)]
sheet=Image.new('RGBA',(N*9,N))
for i,f in enumerate(fr): sheet.paste(f,(i*N,0))
sheet.save(sys.argv[1])
