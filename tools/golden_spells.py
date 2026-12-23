"""Records spells on the map and the scenes before them from the original's own code, for the tests of pc/Rules/Spectacle.

Usage: SH2_RAM=FOLDER python3 tools/golden_spells.py FIGHT.DAT pc/data/golden/spells.json.gz [CASES]
Build tools/verify/libsh2run.so first (see tools/verify/sh2.py). The battlefields are random, everybody is on the original's screen.
The file holds {"map": [...], "stage": [...]}; tests: pc/Rules.Tests/SpellShowTests.cs."""
import gzip,json,os,random,struct,sys
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'verify'))
from sh2 import *
from spell_show import Show
from spell_scene import Scene,lit,ALL,BEHIND
UNITS,SIZE,COUNT=0x609cdb0,104,20
SPELLS=[0,2,3,7,9,10,11,12,15,16,17,18,21,22,23,24]
hi,lo,fight=(open(p,'rb').read() for p in(RAM+'/hi.bin',RAM+'/lo.bin',sys.argv[1]))
cases=[]
def piece(s):
    grow=(s[9]-s[2])//2 if len(s)>9 else 0
    return [s[0]+1+grow,s[1]+2+grow,*s[2:4],int(s[4]),s[5],grow]
for n in range(int(sys.argv[3]) if len(sys.argv)>3 else 64):
    r=random.Random(n);spell=SPELLS[n%len(SPELLS)];show=Show(hi,lo,fight)
    w=struct.unpack('>I',rd(0x6094310,4))[0];h=struct.unpack('>I',rd(0x60880f0,4))[0]
    free=[(x,y) for x in range(4,18) for y in range(5,14)];r.shuffle(free);owner=bytearray(rd(0x6097150,4*w*h))
    for i in range(w*h):owner[4*i]=owner[4*i+1]=255
    units=[]
    for i in range(COUNT):
        b=bytearray(SIZE)
        for k in range(8):struct.pack_into('>HBBBB',b,8*k,0xffff,0,10,0,0)
        b[70]=i
        if i<5:
            b[71]=1+i;b[77]=[1,1,3,4,4][i];b[89]=r.randint(1,10)
            for k in range(r.randint(2,8)):
                x,y=free.pop();dead=k>0 and r.random()<.2
                struct.pack_into('>HBBBB',b,8*k,r.choice([1,11,14,22,5,17,40,41,65,156,184]),0x80 if dead else 2,0 if dead else 10,x,y)
                if not dead:o=4*(y*w+x);owner[o],owner[o+1]=i,k
        units.append(b);wr(UNITS+SIZE*i,b)
    wr(0x6097150,owner);a=units[0];friendly=spell in(9,10,11,12,15,16,17,18,21,23,24);t=units[r.choice([0,1,2] if friendly else [3,4])]
    caster,target,seed=(a[4],a[5]),(t[4],t[5]),r.randrange(65536)
    shown=show.cast(spell,caster,target,a[89],seed,(4,5))
    cases.append(dict(spell=spell,units=b''.join(units).hex(),target=target,seed=seed,pictures=[[max(0,p['tint'][0]) if p['tint'] else 0,p['sounds'],
        [piece(s) for s in p['sprites']]] for p in shown]))
# the bolts of the magic arrow: picture 0x1C of table 6 in FIGHT.DAT is y, x, tile, size, colours for each of its three parts
word=lambda a:fight[a]|fight[a+1]<<8
PARTS={fight[a+2]:(i,*struct.unpack('bb',fight[a:a+2])) for i in range(3) for a in [word(word(12)+2*0x1c)+5*i]}
def bolt(b):
    i,y,x=PARTS[b[3]];return [b[0]-x,b[1]-y,i]
stages=[]
for n in range(4*len(SPELLS)):
    r=random.Random(n);spell=SPELLS[n%len(SPELLS)];show=Scene(hi,lo,fight);x,y=r.randint(4,17),r.randint(5,13);b=bytearray(SIZE)
    for k in range(8):struct.pack_into('>HBBBB',b,8*k,0xffff,0,10,0,0)
    struct.pack_into('>HBBBB',b,0,r.choice([1,11,14,22,5,17,40,41,43,65,156,184]),2,r.randint(1,10),x,y);b[71],b[77],b[89]=1+n%5,1,1
    wr(UNITS,b);w=struct.unpack('>I',rd(0x6094310,4))[0];terrain=n//2%29;wr(0x609a950+4*(y*w+x)+1,bytes([terrain]));seed=r.randrange(65536)
    def picture(p):
        a,b,z=p['sol']['xyz'];t=p['tints'];slant=z//2 if p['sol']['mirrored'] else -(z//2)
        return [a+slant,b-z,p['sol']['motion'],t[ALL][0],t[BEHIND],p['sounds'],[[s[0],s[1],*s[2:4],int(s[4]),s[5],0] for s in p['sprites']],[bolt(b) for b in p['fight']]]
    stages.append(dict(spell=spell,unit=b.hex(),terrain=terrain,seed=seed,pictures=[picture(p) for p in lit(show.scene(spell,0,seed))]))
with gzip.open(sys.argv[2],'wt') as f:json.dump(dict(map=cases,stage=stages),f,separators=(',',':'))
print(len(stages),'scenes,',len(cases),'spells,',sum(len(c['pictures']) for c in cases),'pictures')
