"""One blow (0x0602E4AC) against blow()."""
import random,struct
from sh2 import *
if __name__=='__main__':load(open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read());random.seed(2)
class R:
    def __init__(s,x):s.x=x
    def __call__(s):s.x=((s.x+1)*0x3d09)&0xffff;return s.x
def blow(R,h,den,left):
    """returns (hit, expected left)"""
    if R()%36:
        first=True
        while 1:
            if R()%den>h:return 0,left
            if not first:break
            if left>0:left-=1;break
            first=False
    return int(R()%36!=1),left
def main():
    bad=0
    for i in range(200000):
        x=random.randrange(65536);h,den,l=random.randint(1,200),random.randint(60,140),random.randint(0,4)
        b=bytearray(44);b[12]=den;struct.pack_into('>h',b,10,h);struct.pack_into('>h',b,34,l);wr(0x609f1a0,b);wr(0x6081158,struct.pack('>H',x))
        q=call(0x0602e4ac,0x609f2a0,0x609f1a0,0x609f1e0);a=(q,struct.unpack('>h',rd(0x609f1a0+34,2))[0],r16(0x6081158))
        r=R(x);m=blow(r,h,den,l)+(r.x,)
        if a!=m:
            bad+=1
            if bad<6:print(h,den,l,'game',a,'ours',m)
    print('blows 200000 different',bad)
if __name__=='__main__':main()
