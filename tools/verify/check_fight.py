"""Whole fights: the original code (0x060381D0) against fight_model.py, step by step with the same random numbers.

    check_fight.py [FIGHTS [FIRST]] [on|off] [near|far] [kinds]    random fights, FIRST = number of the first one (default 2000 0 on)
    check_fight.py show NUMBER [the same words]                    one of them, with the first step that differs
    kinds = every class gets random kinds of attack, also those no class has

"on" is the normal case with the fight scene. The original runs with everything but drawing of the frame, sound and loading
of pictures; the frame wait 0x0601E874 is real except that no other task gets its turn. Compared after the last step: number of
steps, HP lost, HP, strikes left and place of all 20 soldiers and the random generator."""
import collections,random,struct,sys
from sh2 import *
import ctypes
import fight_model as fm
VR=(ctypes.c_uint8*(1<<24)).in_dll(L,'VR');ROM=(ctypes.c_uint8*(1<<19)).in_dll(L,'ROM');BOOT=bytes([6]*32+[0]*(len(ROM)-32))      # boot ROM starts with addresses 06......: see draw_weapon
HB,LB=open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read()
UNITS,SOLDIERS,EFFECTS=0x0609CDB0,0x060A4C70,0x060A0130;WIDTH=0x06094310;PLACE=(5,5)
load(HB,LB);ALL=[c for c in range(1,255) if fm.motion_record(30,c,False)[4]]       # 190 and 210 have no attack: only as targets
TROOPS=[c for c in ALL if 119<=c<190];COMMANDERS=[c for c in ALL if not 119<=c<190];DISC=fm.FIGHT
#            pictures, sounds, palettes, map redraw, experience; preparation is written directly instead of 0x06023460
QUIET=[0x06023460,0x06011C8C,0x0601CA14,0x0601C154,0x06014EF4,0x06013880,0x06017A4C,0x06016AB0,0x06021338,0x0601C80C,
       0x06012D70,0x060172EC,0x06011F8C,0x06036F28,0x060134D4,0x06036CE0,0x06015158,0x06012D58,0x060373FC,0x06037454,0x06015F84,
       0x06012EE8,0x06012E88,0x0601518C,0x06035F44,0x060154BC,0x06012010,0x06036A00,0x06036AC4,0x06036BA0,0x06015358,0x060372B0,0x06011378,0x0601158C,0x0604D7A0,0x06014C00]
def random_fight(n,near=None,kinds=False):
    r=random.Random(n);s=[]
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
        for x in s:
            if x['cls'] in fm.SERPENT_RIDERS+fm.DRAGON_RIDERS:continue    # their kind sits elsewhere
            row=struct.unpack_from('<H',b,2)[0]+8*x['cls'];x['unit_id']=30
            for i in(4,5):b[row+i]=r.choice([k for k in range(1,74) if k!=65 and not(x['troop'] and k in fm.GHOST_FLYER|fm.GHOST_CHARGE)])
        fm.FIGHT=bytes(b)
    return s,d,(r.randrange(28),r.randrange(28)),r.randrange(65536)
def snapshot():
    q=[]
    for i in range(20):
        b=rd(SOLDIERS+56*i,56);q.append((b[0],0 if i%10 and b[3] in fm.GHOST_FLYER|fm.GHOST_CHARGE else b[2])+(struct.unpack_from('>3h',b,8) if b[0] else ()))       # after-images hold copies
    lost=[struct.unpack('>h',rd(a+0x24,2))[0] for a in(0x0609F1A0,0x0609F1E0)]
    return r32(0x060A50D4),lost,q,r16(0x06081158)
def model_snapshot(f):
    return f.time,[s.damage for s in f.sides],[(m.hp,m.strikes)+((m.x,m.y,m.z) if m.hp else ()) for m in f.soldiers],f.rng.value
def original(sides,distance,terrain,seed,animation=True,history=None,steps=25000000):
    """returns snapshot, or None if the fight does not end"""
    load(HB,LB);ctypes.memmove(ROM,BOOT,len(BOOT));ctypes.memmove(ctypes.addressof(VR)+0xE7C000,fm.FIGHT,len(fm.FIGHT));wr(0x06081158,struct.pack('>H',seed))
    x,y=PLACE;w=r32(WIDTH)
    for i,s in enumerate(sides):
        k=int(s.troop);u=UNITS+104*i;wr(u+8*k,struct.pack('>HBBBB',s.cls,0,s.hp,x+distance*i,y));wr(u+71,bytes([s.unit_id,s.item1]))
        w32((0x0609CD94,0x0609CDA0)[i],u);w32((0x0609CDA4,0x0609CD9C)[i],k);wr(0x0609A951+(y*w+x+distance*i)*4,bytes([terrain[i]]))
        b=bytearray(44);struct.pack_into('>h',b,0,s.cls);b[4]=s.hp;b[5]=fm.CLASSES[s.cls][2];b[6]=k;b[8]=int(s.can_strike);b[9]=s.strikes
        struct.pack_into('>h',b,10,s.hit);b[12]=s.base;struct.pack_into('>h',b,34,s.expected);wr((0x0609F1A0,0x0609F1E0)[i],b)
    w32(0x0609C970,int(animation));w32(0x0609C950,0);w32(0x060A7154,0);w32(0x06099CF4,0);w32(0x060828E4,0);end=[]
    def handler(a):
        a&=0xFFFFFFF
        if a==0x06037560 and g('R').value is not None:           # everybody goes home: only the second time it is the end
            if (U*16).in_dll(L,'R')[4]==0xFFFFFFFF:end.append(snapshot())
        elif a==0x06031870 and history is not None:
            if not end:history.append(snapshot()+([(i,r32(EFFECTS+52*i+48),struct.unpack('>13i',rd(EFFECTS+52*i,52))[:10]) for i in range(80) if r32(EFFECTS+52*i+48)],))
        return 'go'
    for a in QUIET+[0x0601E874]*(not animation):wr(a,b'\0\x0b\0\x09')      # rts, nop. Without the scene the waits depend on sounds: none on either side
    stubs([]);traps([0x06037560]+[0x06031870]*(history is not None))
    try:run(0x060381D0,handler=handler,steps=steps)
    except RuntimeError:
        if g('bad').value!=1:raise
        if end:print('never comes home',sides[0].cls,sides[1].cls)
        return end[0] if end else None
    return end[0] if end else snapshot()
def model(sides,distance,terrain,seed,animation=True):return fm.Fight(*sides,distance,terrain,fm.Rng(seed),animation)
def both(n,animation,near,kinds,history=None):
    s,d,t,seed=random_fight(n,near,kinds);make=lambda:[fm.Side(**x) for x in s]
    f=model(make(),d,t,seed,animation);f.play(5000);a=original(make(),d,t,seed,animation,history)
    return s,d,t,seed,make,f,a,model_snapshot(f) if f.over() else None
def main():
    a=sys.argv[1:];show=a[:1]==['show'];a=a[show:];num=[int(x) for x in a if x.isdigit()];animation='off' not in a;near=True if 'near' in a else False if 'far' in a else None;free='kinds' in a
    if show:
        h=[];s,d,t,seed,make,f,o,m=both(num[0],animation,near,free,h);print(s,d,t,seed);print('original',o);print('model   ',m)
        f=model(make(),d,t,seed,animation);f.march_in()
        for q in h:
            if f.time and (q[:4]!=model_snapshot(f) or [e[0] for e in q[4]]!=[i for i in range(80) if f.effects[i]]):
                print('step',f.time);print(q);print(model_snapshot(f),[(e.slot,e.update.__name__,{k:v for k,v in e.__dict__.items() if k not in('slot','update','by','at')}) for e in f.effects if e]);break
            f.step()
        return
    count,first=(num+[2000,0][len(num):])[:2];bad=hp=endless=0;seen=collections.Counter();wrong=collections.Counter()
    for n in range(first,first+count):
        s,d,t,seed,make,f,o,m=both(n,animation,near,free);kinds=(f.soldiers[0].kind,f.soldiers[10].kind);seen.update(kinds);endless+=o is None and m is None
        if o!=m:
            bad+=1;wrong[kinds]+=1;hp+=(o and [min(x['hp'],y) for x,y in zip(s,o[1])])!=(m and [min(x['hp'],y) for x,y in zip(s,m[1])])
            if bad<9:print(n,kinds,'distance',d,'original',o and o[:2],'model',m and m[:2])
    print('fights',count,'scene',animation,'different',bad,'different in HP lost',hp,'endless in both',endless);print('kinds seen',sorted(seen.items()))
    if bad:print('kinds that differ',wrong.most_common(20))
if __name__=='__main__':main()
