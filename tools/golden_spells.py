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
MAGIC=[*range(20),21,22,23,24,25,26,27,29]                 # 20, the teleport, is 27 and 29 one after the other; 26 calls a monster
SCENES=[*range(27)]
hi,lo,fight=(open(p,'rb').read() for p in(RAM+'/hi.bin',RAM+'/lo.bin',sys.argv[1]))
cases=[]
def piece(s):
    grow=(s[9]-s[2])//2 if len(s)>9 else 0
    return [s[0]+1+grow,s[1]+2+grow,*s[2:4],int(s[4]),s[5],grow]
for n in range(int(sys.argv[3]) if len(sys.argv)>3 else 64):
    r=random.Random(n);spell=MAGIC[n%len(MAGIC)];show=Show(hi,lo,fight)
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
            for k in range(8 if i==0 and spell==26 else r.randint(2,8)):
                x,y=free.pop();dead=k>0 and r.random()<.2 and not(spell==26 and i==0 and k==7)
                struct.pack_into('>HBBBB',b,8*k,r.choice([1,11,14,22,5,17,40,41,65,156,184]),0x80 if dead else 2,0 if dead else 10,x,y)
                if not dead:o=4*(y*w+x);owner[o],owner[o+1]=i,k
        units.append(b);wr(UNITS+SIZE*i,b)
    wr(0x6097150,owner);a=units[0];friendly=spell in(9,10,11,12,15,16,17,18,20,21,23,24,26,27,29);t=units[r.choice([0,1,2] if friendly else [3,4])]
    caster,target,seed=(a[4],a[5]),(a[60],a[61]) if spell==26 else (t[4],t[5]),r.randrange(65536)
    shown=show.cast(spell,caster,target,a[89],seed,(4,5))
    cases.append(dict(spell=spell,units=b''.join(units).hex(),target=target,seed=seed,pictures=[[p['tints'][ALL][0],p['sounds'],
        [piece(s) for s in p['sprites']],p['tints'][BEHIND],p['scroll'],p['turn'],p['rows'] if spell==26 else p['shown'] if spell in(27,29) else 0] for p in shown if 'tints' in p]))
# the bolts of the magic arrow: picture 0x1C of table 6 in FIGHT.DAT is y, x, tile, size, colours for each of its three parts
word=lambda a:fight[a]|fight[a+1]<<8
PARTS={fight[a+2]:(i,*struct.unpack('bb',fight[a:a+2])) for i in range(3) for a in [word(word(12)+2*0x1c)+5*i]}
def bolt(b):
    i,y,x=PARTS[b[3]];return [b[0]-x,b[1]-y,i]
free_near=lambda x,y:(x+1,y)
stages=[]
for n in range(4*len(SCENES)):
    r=random.Random(n);spell=SCENES[n%len(SCENES)];show=Scene(hi,lo,fight);x,y=r.randint(4,17),r.randint(5,13);b=bytearray(SIZE)
    for k in range(8):struct.pack_into('>HBBBB',b,8*k,0xffff,0,10,0,0)
    struct.pack_into('>HBBBB',b,0,r.choice([1,11,14,22,5,17,40,41,43,65,156,184]),2,r.randint(1,10),x,y);b[71],b[77],b[89]=1+n%5,1,1
    if spell==26:struct.pack_into('>HBBBB',b,56,r.randint(191,200),0,10,x,y)       # who is called
    wr(UNITS,b);other=None
    if spell==20 and n//len(SCENES)%2:
        other=1;c=bytearray(b);struct.pack_into('>HBBBB',c,0,r.choice([1,11,14,22,5,17,40,41,43,65,156,184]),2,10,*free_near(x,y));c[70]=1;wr(UNITS+SIZE,c)
    w=struct.unpack('>I',rd(0x6094310,4))[0];terrain=n//2%29;wr(0x609a950+4*(y*w+x)+1,bytes([terrain]));seed=r.randrange(65536)
    def where(o):return o and [o['xyz'][0]+(o['xyz'][2]//2 if o['mirrored'] else -(o['xyz'][2]//2)),o['xyz'][1]-o['xyz'][2]]
    def picture(p):
        a,b,z=p['sol']['xyz'];t=p['tints'];slant=z//2 if p['sol']['mirrored'] else -(z//2)
        return [a+slant,b-z,p['sol']['motion'],t[ALL][0],t[BEHIND],p['sounds'],[[s[0],s[1],*s[2:4],int(s[4]),s[5],0] for s in p['sprites']],[bolt(b) for b in p['fight']],p['scroll'],where(p['other'])]
    stages.append(dict(spell=spell,unit=b.hex(),target=c.hex() if other else None,terrain=terrain,seed=seed,pictures=[picture(p) for p in lit(show.scene(spell,0,seed,other if other or spell not in(20,26) else 0,7 if spell==26 else 0))]))
with gzip.open(sys.argv[2],'wt') as f:json.dump(dict(map=cases,stage=stages),f,separators=(',',':'))
print(len(stages),'scenes,',len(cases),'spells,',sum(len(c['pictures']) for c in cases),'pictures')
