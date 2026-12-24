"""Random battles played by the Python models, for comparing the PC version's C# rules (pc/Rules.Tests/BattleTests.cs).

    LANG_FILES=files golden_battle.py pc/data/golden/battle.json.gz [CASES]

The models themselves were compared with the original program (tools/verify). Battles stand on the map of scenario 1.
Kinds: ai = whole computer turns without spells, choose / heal = the computer's spells, cast = effects of spells,
start = beginning of a phase, cells = where one can teleport and whom one can attack, end = after a player's spell."""
import gzip,json,os,random,struct,sys
import lgdata as lg
import ai_model as ai
import rule_model as rm
import spell_choice as sc
import turn_model as tm
from ai_model import C
DATA=lg.Scenario([e for e in lg.archive(lg.Game(os.environ.get('LANG_FILES','files'),2).file('SCEN.DAT'))][0])
KINDS,MAP=DATA.unpack(3),DATA.unpack(5);W,H=MAP[0],MAP[1];TILE=MAP[2:2+W*H];TERRAIN=bytes(KINDS[2*t] for t in TILE)
ATTR=bytes(b for i in range(256) for b in(KINDS[2*i],KINDS[2*i+1],0,0))
OK=[c for c in range(1,len(C)) if C[c][2]<17 and C[c][4]>0 and C[c][6]>0];SOL=[c for c in OK if C[c][6]>=3]
class Rng:
    def __init__(s,v):s.v=v
    def __call__(s):s.v=(s.v+1)*0x3D09&65535;return s.v
def units(r,n=10,size=(20,20),ailist=(0,1,2,0x40,0x20,0x80,0x10,4,8),types=(0,1,1,2,3),spells=None,states=False):
    """as tools/verify/world.py make()"""
    free=[(x,y) for x in range(1,size[0]-1) for y in range(1,size[1]-1)];us=[];occ={};ids=r.sample(range(1,200),20)
    for i in range(20):
        b=bytearray(104)
        for k in range(8):struct.pack_into('>HBBBB',b,8*k,0xffff,0,10,0,0)
        b[70]=i
        if i<n:
            b[71]=ids[i];b[77]=r.choice([1,3,4,4,8]);c=r.choice([q for q in free if q not in occ])
            for k in range(r.randint(1,8)):
                near=[q for q in free if q not in occ and abs(q[0]-c[0])+abs(q[1]-c[1])<=(0 if k==0 else 4)]
                if not near:continue
                q=r.choice(near);dead=k>0 and r.random()<.15
                struct.pack_into('>HBBBB',b,8*k,r.choice(SOL),130 if dead else 2,0 if dead else r.choice([10,10,10,r.randint(1,10)]),*q)
                if not dead:occ[q]=(i,k)
            b[72]=r.choice([0,0,r.randint(1,30)]);b[73]=r.choice([0,0,r.randint(1,32)]);b[74]=r.choice([0,20,50])
            struct.pack_into('>H',b,68,r.choice([0,0,0,1,2,0x200,0x800]));b[75]=r.choice(types)
            b[76]=r.choice(ailist)|r.choice(ailist);b[78]=ids[r.randrange(n)];b[81]=ids[r.randrange(n)];b[82]=r.randint(0,2)
            b[79],b[80]=r.choice(free);b[83],b[84],b[85]=r.randint(15,50),r.randint(10,40),r.randint(3,9)
            b[87]=r.choice([0,r.randint(1,30)]);b[86]=r.randint(0,b[87]);b[89]=r.randint(1,10);b[91],b[92],b[93]=r.randint(0,5),r.randint(5,12),r.randint(5,12)
            if spells:struct.pack_into('>I',b,64,spells(r))
            if states:
                b[68]|=r.choice([0,0,2,4,8,16]);b[69]|=r.choice([0,4,8,12,0x20])
                if r.random()<.3:b[94]=r.choice([1,3,4,8])
                for k in range(8):b[8*k+2]|=r.choice([0,0,8,16,24])
        us.append(b)
    return us
join=lambda us:b''.join(bytes(u) for u in us)
def game(us):return ai.Game(join(us),W,H,TERRAIN)
def turn(r):
    us=units(r)
    if r.random()<.5:
        for u in us[:10]:
            for k in range(8):
                if r.random()<.2:u[8*k+2]|=r.choice([1,8])
    raw=join(us);G=game(us);G.light=r.random()<.5;i=r.randrange(10);u=G.u[i];own=r.random()<.1
    if G.captor(u):return None
    try:G.act(u,own)
    except(IndexError,KeyError,TypeError):return None                # goals outside the map, which the game does not have
    log=[['m',x[1],x[2],*x[3]] if x[0]=='move' else ['a',x[1],x[2],*x[3],x[4],x[5]] if x[0]=='attack' else ['r',x[1]] for x in G.log]
    return dict(units=raw.hex(),unit=i,own=own,light=G.light,out=log)
def spellbits(r):k=r.random();return 1<<r.randrange(26)|(0 if k<.6 else r.getrandbits(27)&0x7dfffff)
def choose(r):
    us=units(r,spells=spellbits,ailist=(0,1,2,0x40,0x20,0x80,0x10,8));G=game(us);out=[]
    for i in range(10):
        # in play 0x06093DFC stands just before the map when the computer weighs its spells: no thunder on water
        u=G.u[i];out.append(sc.choose(G,u,(0,0)) if u.mp else None)
    return dict(units=join(us).hex(),out=out)
def heal(r):
    us=units(r,spells=lambda r:r.getrandbits(14)|r.choice([0,0x200,0x400,0x800,0x1000]))
    for u in us[:10]:
        u[3]=r.randint(1,7);u[86]=r.randint(0,20)
        if r.random()<.1:u[2]=16
    G=game(us);return dict(units=join(us).hex(),out=[sc.heal(G,G.u[i]) for i in range(10)])
def tiles():return bytearray(b for c in range(W*H) for b in(TILE[c],TERRAIN[c],0,0))
def cast(r):
    us=units(r,spells=spellbits,states=r.random()<.5);before=join(us).hex();i=r.randrange(10);u=us[i]
    if u[0]==255:return None
    k=7 if rm.live(u,7) and r.random()<.2 else 0;u[95]=r.randint(0,20);before=join(us).hex()
    sp=r.choice([n for n in range(26) if n!=20]);t=r.choice([v for v in us[:10]]);j=r.choice([j for j in range(8) if rm.live(t,j)])
    x,y=t[8*j+4:8*j+6];T=tiles();seed=r.randrange(65536);rand=Rng(seed);player=r.random()<.5;H2=bytearray(40*20)
    rm.cast(us,i,k,sp,x,y,T,ATTR,W,H,rand,player,H2)
    return dict(units=before,unit=i,member=k,spell=sp,x=x,y=y,seed=seed,player=player,out=join(us).hex(),tiles=bytes(T[4*c] for c in range(W*H)).hex(),rng=rand.v,heroes=bytes(H2).hex())
def start(r):
    us=units(r,states=True);before=join(us).hex();seed=r.randrange(65536);rand=Rng(seed);sides=r.choice([3,12]);tm.turn_start(us,sides,lambda:rand()%100)
    return dict(units=before,sides=sides,seed=seed,out=join(us).hex(),rng=rand.v)
def cells(r):
    us=units(r);i,j=r.randrange(10),r.randrange(10);T=tiles();k=r.choice([k for k in range(8) if rm.live(us[i],k)])
    o={(w[8*m+4],w[8*m+5]) for w in us if rm.onmap(w) for m in range(8) if rm.live(w,m)}
    return dict(units=join(us).hex(),unit=i,member=k,sent=j,teleport=sorted(map(list,rm.teleport_cells(us,i,us[j],T,W,H))),attack=sorted(list(c) for c in rm.attack_cells(us,i,k,W,H)&o))
def main():
    n=int(sys.argv[2]) if len(sys.argv)>2 else 2500;out={'width':W,'height':H,'tile':bytes(TILE).hex()}
    for name,make,count in(('ai',turn,n),('choose',choose,n//10),('heal',heal,n//5),('cast',cast,2*n),('start',start,n//2),('cells',cells,n//4)):
        r=random.Random(name);out[name]=[c for c in(make(r) for _ in range(count)) if c]
        print(name,len(out[name]),'cases')
    os.makedirs(os.path.dirname(sys.argv[1]),exist_ok=True)
    with gzip.open(sys.argv[1],'wt',compresslevel=5) as f:json.dump(out,f)
if __name__=='__main__':main()
