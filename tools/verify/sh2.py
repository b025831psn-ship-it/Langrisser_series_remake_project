"""Runs functions of the game on a copy of its RAM. Build first: gcc -O2 -shared -fPIC -o libsh2run.so sh2.c
SH2_RAM = folder with hi.bin and lo.bin, 1 MB each: work RAM high and low saved from an emulator during a battle of part II."""
import os,sys
sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
RAM=os.environ.get("SH2_RAM",".")
import ctypes,struct
L=ctypes.CDLL(os.path.join(os.path.dirname(os.path.abspath(__file__)),'libsh2run.so'));U=ctypes.c_uint32
HI=(ctypes.c_uint8*(1<<20)).in_dll(L,'HI');LO=(ctypes.c_uint8*(1<<20)).in_dll(L,'LO')
g=lambda n:U.in_dll(L,n);NS=ctypes.c_int.in_dll(L,'nstub');ST=(U*64).in_dll(L,'stub');NL=ctypes.c_int.in_dll(L,'nlog');LG=((U*9)*4096).in_dll(L,'lg')
def buf(a):return (HI,a&0xfffff) if (a>>24)&15==6 else (LO,a&0xfffff)
def rd(a,n):b,o=buf(a);return bytes(b[o:o+n])
def wr(a,v):b,o=buf(a);ctypes.memmove(ctypes.addressof(b)+o,bytes(v),len(v))
r8=lambda a:rd(a,1)[0];r16=lambda a:struct.unpack('>H',rd(a,2))[0];r32=lambda a:struct.unpack('>I',rd(a,4))[0]
w32=lambda a,v:wr(a,struct.pack('>I',v&0xffffffff))
def load(hi,lo):wr(0x06000000,hi);wr(0x00200000,lo)
def stubs(l):
    NS.value=len(l)
    for i,x in enumerate(l):ST[i]=x
def call(f,*a,sp=0x06003f00,steps=50000000):
    r=L.call(U(f),(U*max(1,len(a)))(*[x&0xffffffff for x in a]),len(a),U(sp),U(steps))&0xffffffff
    if g('bad').value:raise RuntimeError('bad %08x at %08x'%(g('bad').value,g('badpc').value))
    return r
def log():return [tuple(LG[i]) for i in range(NL.value)]

TR=ctypes.c_int.in_dll(L,'ntrap');TP=(U*8).in_dll(L,'trap');TD=ctypes.c_int.in_dll(L,'trapped')
def traps(l):
    TR.value=len(l)
    for i,x in enumerate(l):TP[i]=x
def run(f,*a,handler=None,steps=50000000,sp=0x06003f00):
    """like call, but handler(addr) is called each time a trapped function is reached"""
    r=call(f,*a,steps=steps,sp=sp)
    while TD.value:
        h=handler(TD.value&0xffffffff)
        if h=='go':g('PC').value=TD.value
        elif h is not None:(U*16).in_dll(L,'R')[0]=h&0xffffffff
        r=L.resume_(U(steps))&0xffffffff
        if g('bad').value:raise RuntimeError('bad %08x at %08x'%(g('bad').value,g('badpc').value))
    return r
