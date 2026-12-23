"""Writes pc/data/golden/fight.json.gz: what fight_model.py makes of random fights, for pc/Rules.Tests/FightTests.cs.

    LANG_FILES=<files of the disc> python3 tools/golden_fight.py [FIGHTS [TRACED]]     (default 3000 60)

The fights are drawn as in verify/check_fight.py, which compares the model with the original program. They take turns: scene
on/off, every kind of attack (also those no class has) or only the real ones, near/far/either. The first TRACED ones also
carry a digest of the whole stage for every step, to find the first step that differs. The file stays out of the repository."""
import gzip,hashlib,json,os,random,struct,sys
import fight_model as fm
LIMIT=2000                                                       # steps; some of the original's fights never end
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','pc','data','golden','fight.json.gz')
DISC=fm.FIGHT
ALL=[c for c in range(1,255) if fm.motion_record(30,c,False)[4]] # 190 and 210 have no attack: only as targets
TROOPS=[c for c in ALL if 119<=c<190];COMMANDERS=[c for c in ALL if not 119<=c<190]
def random_fight(n,near=None,kinds=False):
    """as in verify/check_fight.py (which needs the emulator library to be imported); also returns the changed kinds"""
    r=random.Random(n);s=[];changed=[None,None]
    for i in(0,1):
        troop=r.random()<.6
        s.append(dict(cls=r.choice(TROOPS if troop else COMMANDERS),troop=troop,hp=r.randint(1,10),hit=r.randint(1,110),base=r.randint(80,110),
                      item1=r.choice([0,0,0,16,17]),unit_id=r.choice([30,30,30,r.randint(1,21),r.randint(201,221)]) if not troop else 30))
    d=1 if near else r.choice([2,3]) if near is False else r.choice([1,1,1,2,3])
    s[1]['can_strike']=r.random()<(.85 if d==1 else .5)
    if r.random()<.02:s[1].update(cls=r.choice([190,210]),can_strike=False)
    fm.FIGHT=DISC
    if kinds:                                                    # also attacks no class uses, and pairs that never meet
        b=bytearray(DISC)
        for j,x in enumerate(s):
            if x['cls'] in fm.SERPENT_RIDERS+fm.DRAGON_RIDERS:continue    # their kind sits elsewhere
            row=struct.unpack_from('<H',b,2)[0]+8*x['cls'];x['unit_id']=30
            for i in(4,5):b[row+i]=r.choice([k for k in range(1,74) if k!=65 and not(x['troop'] and k in fm.GHOST_FLYER|fm.GHOST_CHARGE)])
            changed[j]=[b[row+4],b[row+5]]
        fm.FIGHT=bytes(b)
        changed=[c and [fm.FIGHT[struct.unpack_from('<H',b,2)[0]+8*x['cls']+i] for i in(4,5)] for c,x in zip(changed,s)]    # same class twice
    return s,d,(r.randrange(28),r.randrange(28)),r.randrange(65536),changed

# ---------------------------------------------------------------- the stage as text, the same as FightTests.Describe
NAMES=dict(muzzle_light='MuzzleLight',debris_flies='Debris',fragment='Fragment',swarm_piece='SwarmPiece',laser_glow='LaserGlow',arrow_flies='Arrow',
           bolt_flies='Bolt',fireball='Fireball',homing_flies='HomingBolt',wave_burns='Wave',beam='Beam',laser='Laser',flash='Flash',
           sky_blast='SkyBlast',lightning='Lightning',column='LightColumn',swarm='Swarm',film='Film')
VALUES=dict(Debris=lambda e:[e.y>>4],Fragment=lambda e:[e.x],SwarmPiece=lambda e:[e.x,e.y,e.wings&255],Wave=lambda e:[e.x,max(0,e.shown)],Beam=lambda e:[e.shown],
            SkyBlast=lambda e:[e.x,e.y],LightColumn=lambda e:[e.shown],Film=lambda e:[max(0,e.shown)])
for name in('Arrow','Bolt','Fireball','HomingBolt','Lightning'):VALUES[name]=lambda e:[e.x,e.y,e.z]
def is_rider(f,m):return m.number==1 and f.sides[m.side].cls in fm.SERPENT_RIDERS+fm.DRAGON_RIDERS
def describe(f):
    """riders (soldier 1 on a mount) only by HP: the model leaves them behind, the PC version lets them follow the mount"""
    t=[str(f.rng.value)]
    for m in f.soldiers:
        v=[m.index,m.hp,m.strikes]
        if not is_rider(f,m):
            v+=[m.state,m.fresh,m.cast,m.x,m.y,m.z,m.goal_x,m.goal_y,m.goal_z,m.faces_left,m.motion,m.step,m.speed,m.clash,m.charging,m.incoming,m.target.index if m.target else -1]
        t.append(','.join(str(int(x)) for x in v))
    for e in f.effects:
        if e:name=NAMES[e.update.__name__];t.append(','.join([str(e.slot),name]+[str(x) for x in VALUES.get(name,lambda e:[])(e)]))
    return ';'.join(t)
digest=lambda f:hashlib.md5(describe(f).encode()).hexdigest()[:8]
class Traced(fm.Fight):
    """keeps a digest after every step of the walk in and of the fight"""
    march=steps=None
    def march_in(f):f.march=[];super().march_in();f.march=f.march[1:];f.steps=[]                    # the first wait is before the walk
    def wait(f):
        super().wait()
        if f.steps is None:f.march.append(digest(f))
    def step(f):super().step();f.steps.append(digest(f))
def main():
    count,traced=([int(x) for x in sys.argv[1:]]+[3000,60][len(sys.argv)-1:])[:2];fights=[];endless=0
    for n in range(count):
        animation=n%2==0;kinds=n//2%2==1;near=(None,True,False)[n//4%3]
        s,d,t,seed,changed=random_fight(n,near,kinds)
        f=(Traced if n<traced else fm.Fight)(*[fm.Side(**x) for x in s],d,t,fm.Rng(seed),animation)
        ended=f.play(LIMIT) is not None;endless+=not ended
        fights.append(dict(n=n,sides=s,kinds=changed,distance=d,terrains=t,seed=seed,animation=animation,limit=LIMIT,ended=ended,steps=f.time,
                           lost=[min(x.hp,x.damage) for x in f.sides],used=[f.soldiers[0].kind,f.soldiers[10].kind],
                           soldiers=[[m.hp,m.strikes]+([] if is_rider(f,m) else [m.x,m.y,m.z]) for m in f.soldiers],rng=f.rng.value,
                           march=f.march if n<traced else None,trace=f.steps if n<traced else None))
    os.makedirs(os.path.dirname(OUT),exist_ok=True)
    with gzip.open(OUT,'wt') as o:json.dump(fights,o,separators=(',',':'))
    used={k for f in fights for k in f['used']};print('fights',count,'endless',endless,'steps',sum(f['steps'] for f in fights),'kinds not seen',sorted(set(range(74))-used))
if __name__=='__main__':main()
