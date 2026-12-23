"""One fight of Langrisser II (0x060381D0), rule for rule as the original program plays it. Basis of the PC version.

    f = Fight(Side(cls=119,troop=True,hp=10,hit=60,base=100), Side(...), distance=1, terrain=(0,0), rng=Rng(seed))
    f.play()  ->  (HP lost by the attacker, HP lost by the defender)

How it works: each side has up to ten soldiers on a stage 320 pixels wide (attacker left, soldiers 0-9; defender right,
soldiers 10-19). A fight is a series of steps (0x0603819C): first the soldiers move and strike, number 0 to 19, then the
effects (arrows, magic, explosions, 80 slots) are updated, slot 0 to 79. It ends when no effect is left and every living
soldier has finished. Nothing is decided in advance: who gets to strike follows from who reaches whom first.

Pictures matter in two ways, which is why this model holds them too (class comments say "picture only"):
 - they use random numbers from the same generator as the rules;
 - they take effect slots, and a new effect in a lower slot than its maker starts one step later.
Leaving them out changes the course of single fights but not the rules or the odds in any noticeable way.

animation=True is the normal case; False is the game's option "no fight scene" (0x0609C970 = 0), which runs the same
steps without drawing. Three differences: no marching in, no sprite list (matters for BEAM only), other waits.
Data tables are read at run time from the disc files (LANG_FILES), nothing is copied here. Checked by verify/check_fight.py."""
import os,struct
import lgdata as lg
GAME=lg.Game(os.environ.get('LANG_FILES','files'),2);FIGHT=GAME.file('FIGHT.DAT');CLASSES=lg.classes(GAME)
table=lambda address,n:GAME.exe_bytes(address,n)
u16=lambda o:struct.unpack_from('<H',FIGHT,o)[0]
s8=lambda v:v-256 if v>127 else v
s16=lambda v:(v+32768&65535)-32768
def div(a,b):
    """integer division that drops the fraction towards zero, as in C"""
    q=abs(a)//abs(b);return q if (a<0)==(b<0) else -q
half=lambda v:div(v,2)

# ---------------------------------------------------------------- tables of the original
PLACES=table(0x0607447C,48)                       # soldiers' places: x, depth, two unused bytes; row 10, 11 for huge ones
CELL_BACKGROUND=table(0x060744AC,29)              # terrain -> background, fights at a distance
PAIR_BACKGROUND=table(0x060744C9,29*29)           # attacker's terrain x 29 + defender's; 50 or more: less 50, mirrored
WALL=table(0x06074812,46)                         # [cannot climb] x 23 + background: 1 = keep away
SIN,COS=(struct.unpack('>271h',table(a,542)) for a in(0x0607488A,0x0607493E))    # steps of 2 degrees, 256 = 1
KNOCK_BACK=table(0x06073910,8)                    # pixels per step when struck; kind 49 starts three further on
SERPENT_RIDERS=table(0x06071DCC,7);DRAGON_RIDERS=table(0x06071DD4,10)            # classes drawn as mount and rider
PROJECTILE_STEPS=34                               # an arrow arrives after this many updates at the latest
def frames(n):
    """picture sequence n of FIGHT.DAT table 6: how many steps each picture is shown"""
    o=u16(u16(12)+2*n);return [FIGHT[u16(o+1+2*i)] for i in range(FIGHT[o])]
def picture(n,i):o=u16(u16(12)+2*n);p=u16(o+1+2*i);return FIGHT[p:p+8]
def motion_record(unit_id,cls,commander):
    """0x06037E80: 8 bytes: +2 width, +3 height, +4 kind of attack at close quarters, +5 from afar, +6 cannot climb walls.
    Heroes 1-21 have their own records for some classes (table 0), everyone else uses the row of the class (table 1)."""
    if unit_id>199:unit_id-=200
    if commander and 1<=unit_id<22:
        o=u16(u16(0)+2*(unit_id-1))
        while FIGHT[o]!=255:
            if FIGHT[o]==cls:return FIGHT[o+1:o+9]
            o+=8
    return FIGHT[u16(2)+8*cls:][:8]
def ground(background):
    """0x06037158: height of the ground at each of the 320 columns (112 = bottom)"""
    if background==5:return [104]*160+[104-i*70//160 for i in range(160)]
    if 8<=background<=11:return [112]*155+[112-3*((i*256*0x66666667>>32)>>7) for i in range(20)]+[64]*145
    return [112]*320

# ---------------------------------------------------------------- kinds of attack (what the 76 rows of 0x06074288 do)
INFANTRY={2,3,4,5,6};CAVALRY={1,7,53};FLYER={8,9,51,58};GHOST_FLYER={66,67};GHOST_CHARGE={11,12,60};VANISH={10}
ARROW={13:0,14:0,15:1,16:2,17:3,18:4,19:2,20:5,21:6,22:7,23:8,24:9,25:1,26:4,27:10,28:11,29:12,61:3}   # kind: weapon
BOLT={30:0,31:1,32:2,33:3,34:4,35:5,36:7,37:6,52:6,56:6,64:8,68:6,71:9,72:10}
HOMING={50,62,69};FIREBALL={49};SWARM={45,46};VOLLEY={70}
WAVE={38,73};LASER={39,55,63};SKY={40};LIGHTNING={41,59};COLUMN={42,57};BEAM={43,44,54};FLASH={47,48}
MELEE=INFANTRY|CAVALRY|FLYER|GHOST_FLYER|{0,10,11,12}           # 0x06074840: only these strike in body contact (not 60)
SHOOTER=set(ARROW)|set(BOLT)|HOMING|SWARM|VOLLEY                 # wait 8 steps per number and stay in place
ARROW_WIDTH=[2,1,1,2,2,1,2,2,2,2,1,2,1]                          # in 8 pixels
BOLT_WIDTH=[2,2,1,1,2,2,2,2,1,2,2];BOLT_STEPS=[26]*9+[12]*2
# how a soldier falls (state 5); all others are thrown back in an arc
EXPLODES={1,8,11,14,15,16,17,18,37,44,46};CRUMBLES={6,10,28,39,56,57,59,60,62,63,71};FOUR_PIECES={5,27,58,61,68}
BLINKS={4,29,35,36,48,49,52,53,54,55,69,70,72,73};MOUNT={65}

# ---------------------------------------------------------------- the pieces
WAIT,ATTACK,SECOND,DONE,STRUCK,FALLING,HOME,STILL=range(8)       # state of a soldier; SECOND = shooting or after a spell
class Rng:
    """0x06012F18, the only random generator of the game"""
    def __init__(s,seed=0):s.value=seed&65535
    def __call__(s):s.value=(s.value+1)*0x3D09&65535;return s.value
class Side:
    """What the preparation (0x06023460, 0x06021670) hands over: 0x0609F1A0 attacker, 0x0609F1E0 defender."""
    def __init__(s,cls,troop,hp,hit,base,can_strike=True,strikes=None,expected=None,item1=0,unit_id=30):
        s.cls,s.troop,s.hp,s.hit,s.base,s.can_strike,s.item1,s.unit_id=cls,troop,hp,hit,base,can_strike,item1,unit_id
        s.strikes=(0 if not can_strike else hp if troop else hp//2+5) if strikes is None else strikes
        s.expected=(min(s.strikes*hit//base,s.strikes) if hit<base else s.strikes) if expected is None and can_strike else expected or 0
        s.flies=bool(CLASSES[cls][1]);s.men=CLASSES[cls][16];s.record=motion_record(unit_id,cls,not troop)
        s.has_bow=not troop and item1 in(16,17);s.damage=0       # damage = HP this side has lost
class Soldier:
    def __init__(s,index,side):
        s.index,s.side,s.number=index,side,index%10              # side 0 left, 1 right
        s.hp=s.strikes=s.kind=0;s.state=WAIT
        s.fresh=False                                            # state was just set, its start is still to be done
        s.cast=False                                             # spell already begun
        s.x=s.y=s.z=s.goal_x=s.goal_y=s.goal_z=s.home_x=s.home_y=s.home_z=0      # y grows downwards, z = depth
        s.faces_left=s.home_left=bool(side);s.flies=s.mirrored=False;s.width=s.height=0
        s.speed,s.speed_count=8,0;s.motion=s.saved_motion=0      # motion 5 = pushing against each other
        s.step=0                                                 # steps within the state
        s.clash=0                                                # steps of pushing, 21 before blows fall
        s.charging=False                                         # cannot be knocked back, strikes without pushing
        s.incoming=0                                             # hits already decided but still in the air
        s.target=None
class Effect:
    """One of the 80 slots. update is the function called once a step."""
    def __init__(s,update,**values):s.update=update;s.__dict__.update(values)

class Fight:
    def __init__(f,attacker,defender,distance=1,terrain=(0,0),rng=None,animation=True):
        f.sides=(attacker,defender);f.rng=rng or Rng();f.animation=animation;f.far=distance!=1
        f.time=0;f.effects=[None]*80;f.sprites=0;f.moved=False;f.laser_length=0
        f._stage(terrain);f.soldiers=[Soldier(i,i//10) for i in range(20)]
        stance=f._stance()
        for side in(0,1):f._place(side,stance[side])

    # ------------------------------------------------------------ preparation
    def _stage(f,terrain):
        if f.far:                                                # 0x06037174: two halves, the left one always mirrored
            a,b=(CELL_BACKGROUND[t]&127 for t in terrain);f.background=(a,b);f.mirrored=(True,False)
            f.ground=ground(a)[:160][::-1]+ground(b)[160:]
        else:                                                    # 0x060372E4
            v=PAIR_BACKGROUND[terrain[0]*29+terrain[1]];m=v>=50;v-=50*m
            f.background=(v,v);f.mirrored=(m,m);f.ground=ground(v)[::-1] if m else ground(v)
    def _stance(f):
        """0x060376A4: use the attack for close quarters (0) or from afar (1)?"""
        if f.far:return 1,1
        a,d=f.sides
        # ORIGINAL BUG: the attacker's wall is looked up with the right background of the last fight at a distance
        # (0x060A5374), which is never a wall, instead of the background of this fight. So it never counts.
        wall_a=False;wall_d=bool(WALL[d.record[6]*23+f.background[0]])
        if d.can_strike:return int(wall_a or a.has_bow or d.flies or wall_d),int(wall_d or d.has_bow or a.flies or wall_a)
        # ORIGINAL BUG: against a target that cannot strike the attacker looks whether HE flies, not the target. Infantry
        # then runs under a sleeping flyer without ever touching it and the fight never ends (play returns None).
        return int(wall_a or a.has_bow or a.flies),0
    def _place(f,side,stance):
        """0x060378A4: the soldiers of one side"""
        s=f.sides[side];men=f.soldiers[10*side:10*side+10]
        if s.troop:                                              # HP dealt round one by one, one strike with each
            for i in range(s.hp):m=men[i%s.men];m.hp+=1;m.strikes+=int(s.can_strike)
        else:men[0].hp,men[0].strikes=s.hp,s.strikes
        row=0
        if s.cls in(43,94,95,193,199,200,225,227):row=10 if f.ground[319 if side else 0]==112 else 11
        elif s.cls in(91,194):row=10
        for m in men:
            if not m.hp:break
            x,z=PLACES[4*(row+m.number)],PLACES[4*(row+m.number)+1]
            m.mirrored=f.mirrored[side]
            if side:x=(0x158 if m.mirrored else 0x160)-x
            elif m.mirrored:x-=16
            y=f.height_at(x)
            if s.flies:y=min(y,72)
            m.x=m.goal_x=m.home_x=x;m.y=m.goal_y=m.home_y=y;m.z=m.goal_z=m.home_z=z;m.flies=s.flies
            m.width,m.height,m.kind=s.record[2],s.record[3],s.record[4+stance]
            if side==0 and not f.far and f.animation:m.x-=0xB8   # comes marching in
        rider=4 if s.cls in SERPENT_RIDERS else 5 if s.cls in DRAGON_RIDERS else 0
        if rider:                                                # soldier 0 fights, soldier 1 is only a second picture
            r=FIGHT[u16(2*rider):][:8];a,b=men[0],men[1]
            b.kind=a.kind;b.hp=b.strikes=0;b.state=FALLING;b.x,b.y,b.z=a.x,a.y,a.z;b.width,b.height=a.width,a.height
            b.flies,b.mirrored=a.flies,a.mirrored
            a.width,a.height,a.kind=r[2],r[3],r[4+stance]

    # ------------------------------------------------------------ the course of the fight
    def play(f,limit=20000):
        """The whole fight; returns the HP lost by attacker and defender, or None if it does not end."""
        f.march_in()
        while f.time<limit:
            f.step()
            if f.over():return tuple(min(s.hp,s.damage) for s in f.sides)
    def march_in(f):
        """0x06037838: everybody walks to his place (picture only, but each step waits and so uses a random number)"""
        if f.animation:f.wait()                                  # one while the scene is being set up
        while f.animation:
            f.moved=False
            for m in f.soldiers:
                if m.hp:f.move(m)
            f.wait()
            if not f.moved:break
    def step(f):
        for m in f.soldiers:
            if m.hp or m.state==FALLING:f.act(m)
        f.sprites=0
        for i in range(80):
            if f.effects[i]:f.effects[i].update(f.effects[i])
        if f.animation:f.wait()
        f.time+=1
    def wait(f):f.rng()                                          # 0x0601E874 turns the generator once each call
    def over(f):return not any(f.effects) and all(m.state in(DONE,FALLING,STILL) for m in f.soldiers if m.hp)
    def height_at(f,x):return f.ground[min(319,max(0,x))]
    def enemies(f,m):return f.soldiers[:10] if m.side else f.soldiers[10:]
    def first_enemy(f,m):return next((e for e in f.enemies(m) if e.hp),None)

    # ------------------------------------------------------------ one blow
    def roll(f,m):
        """0x0602E4AC: does this blow hit? 1/36 surely, 1/36 surely not. Once the expected number of hits has been
        used up a blow must pass the test twice."""
        s=f.sides[m.side]
        if f.rng()%36:
            for again in(False,True):
                if f.rng()%s.base>s.hit:return False
                if not again and s.expected:s.expected-=1;break
        return f.rng()%36!=1
    def lose_hp(f,m):
        m.hp=m.hp-1&255;f.sides[m.side].damage+=1
        if m.hp==0:f.set_state(m,FALLING)
        elif not m.charging:f.set_state(m,STRUCK)
    def strike(f,m,enemy):
        """0x0602E78C: in body contact. Does not ask whether m himself still stands."""
        if m.strikes and m.kind in MELEE:
            hit=f.roll(m);m.strikes-=1
            if hit:f.lose_hp(enemy)
    def exchange(f,m,enemy):
        """0x0602E838: m has reached enemy. Unless one of them is charging they push for 21 steps; then m strikes once and
        enemy strikes back once, even if m's blow has just felled him."""
        if not enemy.hp:return
        for a in(m,enemy):
            if not a.charging:a.speed=a.speed_count=0
        if not m.charging and not enemy.charging:
            pushed=m.clash
            if pushed==0:
                for a in(m,enemy):
                    if a.motion!=5:a.saved_motion=a.motion
                    f.start_motion(a,5)
                enemy.target=m
            if pushed<21:
                dx=f.rng()%2+1
                if pushed&8:dx=-dx
                if m.y!=enemy.y:dx=half(dx)
                for a in(m,enemy):
                    f.push(a,dx);a.clash+=1
                    if not a.flies:a.y=f.height_at(a.x)
                return
        for a in(m,enemy):
            if a.motion==5:f.start_motion(a,a.saved_motion)
        m.clash=enemy.clash=0
        f.strike(m,enemy);f.strike(enemy,m)
    def spell_blow(f,m,enemy):
        """0x0602EA44: one blow of an area spell; m may already have fallen"""
        if enemy.hp and m.strikes:
            hit=f.roll(m);m.strikes-=1
            if not enemy.charging:enemy.speed=enemy.speed_count=0
            if hit:f.lose_hp(enemy)
    def spell_blow_first(f,m):
        """one blow on the living enemy with the lowest number; False if there is nothing to do"""
        e=f.first_enemy(m) if m.strikes else None
        if e:f.spell_blow(m,e)
        return e is not None

    # ------------------------------------------------------------ moving and aiming
    def set_state(f,m,state):m.state=state;m.fresh=True
    def start_motion(f,m,motion):m.motion=motion;m.fresh=False;m.step=m.speed=m.speed_count=0
    def enter(f,m,state,motion):m.state=state;f.start_motion(m,motion)
    def go_home(f,m):m.goal_x,m.goal_y,m.goal_z=m.home_x,m.home_y,m.home_z
    def at_home(f,m):return m.x==m.home_x
    def push(f,m,dx):
        """0x0602E2D0: sideways, unless that would leave the screen"""
        x=m.x+dx
        if 0<=x+(-m.width if dx<0 else m.width)+(m.z if m.mirrored else -m.z)-8<=304:m.x=x
    def move(f,m):
        """0x0602EC24: speed pixels towards the goal"""
        n=m.speed
        for _ in range(n):
            if m.x!=m.goal_x:
                f.moved=True;y=f.height_at(m.x)
                if not m.flies and m.y!=y:m.y+=1 if m.y<y else -1        # a step up or down costs a pixel
                elif m.x<m.goal_x:m.x+=1;m.faces_left=False
                else:m.x-=1;m.faces_left=True
            dz=m.goal_z-m.z
            if dz:
                f.moved=True
                if abs(m.goal_x-m.x)>>3<abs(dz):m.z+=1 if dz>0 else -1
        if m.flies and n and m.y!=m.goal_y:
            f.moved=True;dy=m.goal_y-m.y;v=n if dy>=0 else -n
            if abs(dy)<=abs(m.goal_x-m.x):v=half(v)
            if abs(dy)<v:v=dy
            m.y=min(m.y+v,f.height_at(m.x))
        if (m.x,m.y,m.z)==(m.goal_x,m.goal_y,m.goal_z):m.faces_left=m.home_left
    def touching(f,m,e):return abs(m.y-e.y)<=e.height and 2*abs(m.x-e.x)-m.width-e.width<1       # depth is ignored
    def touched_enemy(f,m):return next((e for e in f.enemies(m) if e.hp and f.touching(m,e)),None)
    def choose(f,m,shooting=False):
        """0x0602E6A8, shooting 0x0602E5B8: the first enemy in the same row, else a near one. A shooter passes over
        enemies who will fall anyway from what is already in the air."""
        best=None
        for e in f.enemies(m):
            if not e.hp or shooting and e.incoming>=e.hp:continue
            d=abs(m.x-e.x)+abs(m.y-e.y)+abs(m.z-e.z)
            if best is None or not(best.z==e.z and d>best_d) and best.z!=m.z and (e.z==m.z or d<=best_d):best,best_d=e,d
        m.target=best;return best
    def turn_to(f,m,e):m.faces_left=m.x>=e.x

    # ------------------------------------------------------------ soldiers: one step, by state and kind (0x06031870)
    def act(f,m):
        k=m.kind
        if m.state==WAIT:f.wait_turn(m)
        elif m.state==STRUCK:f.knocked_back(m)
        elif m.state==FALLING:f.fall(m)
        elif m.state>FALLING:pass
        elif k in(0,65) or m.state==DONE and k in FLASH or k==10 and m.state!=ATTACK:m.cast=True;f.start_motion(m,1)
        elif m.state==DONE or m.state==ATTACK and k in SHOOTER:f.return_home(m)
        elif k in INFANTRY:f.infantry(m) if m.state==ATTACK else f.return_home(m)
        elif k in CAVALRY:f.cavalry(m) if m.state==ATTACK else f.return_home(m)
        elif k in FLYER:f.flyer(m,DONE)
        elif k in GHOST_FLYER:f.flyer(m,SECOND) if m.state==ATTACK else f.ghost_rest(m)
        elif k in GHOST_CHARGE:f.ghost_charge(m) if m.state==ATTACK else f.ghost_rest(m)
        elif k in VANISH:f.vanish(m)
        elif k in ARROW:(f.troop_archer if f.sides[m.side].troop or k<15 else f.commander_archer)(m,ARROW[k])
        elif k in BOLT:f.bolt_thrower(m,BOLT[k])
        elif k in HOMING:f.homing_caster(m)
        elif k in FIREBALL:f.fireball_caster(m) if m.state==SECOND else f.rest(m)
        elif k in SWARM or k in VOLLEY:f.swarm_caster(m)
        elif k in BEAM:f.beam_caster(m) if m.state==ATTACK else f.return_home(m)
        elif m.state==ATTACK:f.cast_spell(m)
        elif k in WAVE:f.wave_caster(m)
        elif k in LIGHTNING:f.rest(m,28)
        else:
            if k==48:m.charging=True
            f.rest(m)
    def wait_turn(f,m):
        """state 0: soldiers start one after the other, by number"""
        k=m.kind
        if k==3:f.set_state(m,ATTACK);return f.act(m)
        if k in(48,49):m.charging=True
        if not m.strikes:return f.set_state(m,ATTACK if k==49 else DONE)
        if f.time<m.number*(4 if k==49 else 8 if k in SHOOTER else 2):return
        f.set_state(m,SECOND if k==49 or k in SHOOTER else ATTACK);f.act(m)
    def knocked_back(f,m):
        """state 4: pushed back for four steps, then in turn again"""
        plain=m.kind in(47,49)
        if m.fresh:
            if plain:m.fresh=False;m.step=0
            else:f.enter(m,STRUCK,3)
        if m.step<4:
            dx=KNOCK_BACK[m.step+3*(m.kind==49)];f.push(m,dx if m.faces_left else -dx)
            y=f.height_at(m.x);m.step+=1
            if not m.flies or y<m.y:m.y=y
        elif plain:f.set_state(m,WAIT)
        elif m.kind==10:f.set_state(m,ATTACK)
        else:f.enter(m,WAIT,0)
    RETURN_SPEED={k:s for kinds,s in((INFANTRY|WAVE|LASER|SKY|LIGHTNING|COLUMN,2),(CAVALRY|GHOST_CHARGE,3),(FLYER|GHOST_FLYER|BEAM,4)) for k in kinds}
    def return_home(f,m):
        if m.fresh:f.enter(m,DONE,0);m.cast=True;f.go_home(m)
        speed=f.RETURN_SPEED.get(m.kind,0)                       # shooters stay where they are
        if speed and m.x==m.goal_x:m.faces_left=m.home_left
        if m.clash==0:
            f.start_motion(m,int(m.x!=m.goal_x or m.z!=m.goal_z));m.speed=speed;f.move(m)
            if not speed:m.faces_left=m.home_left
    def rest(f,m,steps=16):
        m.step+=1
        if m.step>steps:f.set_state(m,DONE)
    def infantry(f,m):
        """0x0602F9E0: run after one enemy until he falls"""
        if m.fresh:f.enter(m,ATTACK,1)
        if not m.strikes:
            m.step+=1
            if m.step>20:f.set_state(m,DONE);f.return_home(m)
            return
        if m.speed<3:
            m.speed_count+=1
            if m.speed_count==4:m.speed+=1;m.speed_count=0
        e=m.target if m.target and m.target.hp else f.choose(m)
        if not e:return f.set_state(m,DONE)
        if f.touching(m,e):return f.exchange(m,e)
        m.goal_x=e.x+(-(e.width>>1) if m.x<=e.x else e.width>>1);m.goal_y,m.goal_z=e.y,e.z;f.move(m)
    def vanish(f,m):
        """0x06030100: like infantry, invisible and at speed 6"""
        if m.fresh:f.enter(m,ATTACK,1)
        e=None
        if m.strikes:m.speed=6;e=m.target if m.target and m.target.hp else f.choose(m)
        if not e:m.state=DONE;return f.start_motion(m,1)
        if f.touching(m,e):return f.exchange(m,e)
        m.goal_x=e.x+(-e.width if m.x<=e.x else e.width);m.goal_y,m.goal_z=e.y,e.z;f.move(m)
    def start_charge(f,m):
        f.enter(m,ATTACK,1);m.speed=1;m.charging=True;m.goal_x=8 if m.side else 312;m.goal_y=f.ground[m.goal_x];m.goal_z=m.z
    def accelerate(f,m):
        if m.speed==0:m.speed=1
        elif m.speed<4:
            m.speed_count+=1
            if m.speed_count==2:m.speed_count=0;m.speed+=1
    def cavalry(f,m):
        """0x0602F69C: through to the far end and back, one exchange a step with the first enemy touched"""
        if m.fresh:f.start_charge(m)
        f.accelerate(m);m.step=m.step+1&255;f.dust(m);f.moved=False;f.move(m)
        if not f.moved:                                          # reached the far end, or home again
            if f.at_home(m):m.faces_left=m.home_left;m.charging=False;return f.set_state(m,DONE)
            f.go_home(m)
        e=f.touched_enemy(m) if m.strikes else None
        if e:f.exchange(m,e)
    def ghost_charge(f,m):
        """0x06030264: a commander's charge leaving after-images; strikes only on the way out"""
        if m.number:return
        if m.fresh:f.start_charge(m)
        if m.speed<5:m.speed+=1
        m.step=m.step+1&255;f.dust(m);f.moved=False;f.move(m)
        if not f.moved:
            if f.at_home(m):return f.set_state(m,SECOND)
            f.go_home(m);m.strikes=0
        e=f.touched_enemy(m) if m.strikes else None
        if e:f.exchange(m,e)
    def ghost_rest(f,m):
        if m.number:return
        if m.fresh:return f.start_motion(m,1)
        m.step+=1
        if m.step>10:m.faces_left=m.home_left;m.charging=False;f.set_state(m,DONE)
    def flyer(f,m,then):
        """0x0602FB08: out and back at the height of the lowest enemy; stays on an enemy until he falls"""
        if then==SECOND and m.number:return
        if then==SECOND:m.step=(m.step+1)%3
        if m.fresh:
            f.enter(m,ATTACK,1);m.speed=1;m.charging=True;m.goal_x=8 if m.side else 312;m.goal_z=m.z
            m.goal_y=max([e.y for e in f.enemies(m) if e.hp],default=m.y)
        f.accelerate(m)
        if m.clash==0 or not m.target or not m.target.hp:
            f.moved=False;f.move(m)
            if not f.moved:
                if f.at_home(m):return f.set_state(m,then)
                f.go_home(m)
            e=f.touched_enemy(m) if m.strikes else None
            if not e:return
            m.target=e
        f.exchange(m,m.target)

    # shooters: the blow is decided when the weapon leaves, HP are lost when it arrives
    def stand(f,m):m.faces_left=m.home_left;f.go_home(m);m.speed=2;f.move(m)
    def aim_and_roll(f,m,e):
        hit=int(f.roll(m)) if e.hp and m.strikes else 0          # 0x0602E9F8
        e.incoming+=hit;return hit
    def troop_archer(f,m,weapon):
        """0x06030588: shoots at step 8 of 24"""
        if m.fresh:f.enter(m,SECOND,2)
        m.step+=1
        if m.step<8:return f.stand(m)
        if m.step>8:
            f.go_home(m);m.speed=2;f.move(m)
            if m.step>=24:m.state=WAIT
            return
        if not m.strikes:return f.set_state(m,DONE)
        e=f.choose(m,True)
        if e:f.arrow(m,weapon,e,f.aim_and_roll(m,e))
        else:
            m.faces_left=m.home_left
            if f.first_enemy(m):f.arrow(m,weapon,None,0)
        m.strikes-=1
    def commander_archer(f,m,weapon):
        """0x06030724: shoots at step 3 of 16; stops when nobody is left to aim at"""
        f.go_home(m);m.speed=2;f.move(m)
        if m.fresh:f.start_motion(m,2)
        if m.strikes:
            m.step+=1
            if m.step!=3:
                if m.step>=16:m.state=WAIT
                return
            e=f.choose(m,True)
            if e:f.turn_to(m,e);f.arrow(m,weapon,e,f.aim_and_roll(m,e));m.strikes-=1;return
        f.set_state(m,DONE)
    def bolt_thrower(f,m,weapon):
        """0x06030A38: troops at step 8 of 24, commanders and summoned creatures at step 3 of 15"""
        if m.fresh:f.enter(m,SECOND,2)
        if not m.strikes:return f.set_state(m,DONE)
        m.step+=1;s=f.sides[m.side];shoot,end=(8,24) if s.troop and not 191<=s.cls<=200 else (3,15)
        if m.step<shoot:return f.stand(m)
        if m.step>shoot:
            if m.step>=end:m.state=WAIT
            return
        e=f.choose(m,True)
        if e:f.turn_to(m,e);f.bolt(m,weapon,e,f.aim_and_roll(m,e));m.motion=0
        else:
            if f.first_enemy(m):f.bolt(m,weapon,None,0)
            m.faces_left=m.home_left
        m.strikes-=1
    def homing_caster(f,m):
        """0x0603167C: every second step until the strikes are used up"""
        if m.fresh:f.enter(m,SECOND,2)
        if not m.strikes:return f.set_state(m,DONE)
        m.step+=1
        if m.step!=2:return f.stand(m)
        m.step=0;e=f.choose(m,True)
        if e:f.turn_to(m,e);f.homing_bolt(m,e,f.aim_and_roll(m,e))
        else:
            if f.first_enemy(m):f.homing_bolt(m,None,0)
            m.faces_left=m.home_left
        m.strikes-=1
    def fireball_caster(f,m):
        """0x0603149C: every ninth step"""
        if m.fresh:f.enter(m,SECOND,2)
        if not m.strikes:return f.set_state(m,DONE)
        m.step+=1
        if m.step<8:return f.stand(m)
        if m.step>8:m.state=WAIT;return
        e=f.choose(m,True)
        if e:f.turn_to(m,e);f.fireballs(m,e,f.aim_and_roll(m,e))
        else:
            if f.first_enemy(m):f.fireballs(m,None,0)
            m.faces_left=m.home_left
        m.strikes-=1

    # casters: only the start of the spell; its blows come from the effects below and go on if the caster falls
    def cast_spell(f,m):
        if m.fresh:f.start_motion(m,0)
        k=m.kind
        if not m.strikes:return f.set_state(m,DONE)
        if m.cast:return f.wave_caster(m) if k in WAVE else f.rest(m,28 if k in LIGHTNING else 16)
        if k in LIGHTNING:
            for i in range(20):
                x=f.rng()%48*4+32;z=f.rng()%47+1
                f.add(f.lightning,by=m,x=x,y=f.height_at(x),z=z,delay=6+5*i,count=0,strikes=i&1)
            m.cast=True;return f.enter(m,SECOND,2)
        if m.step==0 and k in LASER:
            f.add(f.laser_glow,by=m,count=0,last=24,becomes_laser=False);f.add(f.laser_glow,by=m,count=0,last=16,becomes_laser=True)
        if m.step==0 and k in COLUMN:f.add(f.column,by=m,count=0,shown=0,left=0)
        m.step+=1
        if k in WAVE:
            if m.step==4:f.enter(m,SECOND,2)
            return
        if m.step<(3 if k in LASER else 5 if k in SKY else 9 if k in COLUMN else 7):return
        if k in SKY:
            w=-m.width if m.side else m.width
            f.add(f.sky_blast,by=m,x=m.x+w,y=m.y-(m.height>>1)-8,z=m.z,goal_x=0x90 if m.side else 0x70,count=0);m.cast=True
        if k in FLASH:m.charging=True;f.add(f.flash,by=m,delay=10)
        f.enter(m,SECOND,2)
    def wave_caster(f,m):
        m.step+=1
        if m.step==8 and m.strikes:m.cast=True;f.wave(m,m.x+(-m.width-12 if m.side else m.width+12),3)
        elif m.step>16:f.set_state(m,DONE)
    def beam_caster(f,m):
        if m.fresh:f.enter(m,ATTACK,1)
        if m.strikes and not m.cast:m.cast=True;f.add(f.beam,by=m,count=0,shown=0,left=0,blasted=False)
        f.set_state(m,DONE)
    def swarm_caster(f,m):
        if m.fresh:f.enter(m,SECOND,2)
        if m.strikes:
            if not m.cast:f.add(f.swarm,by=m,count=0,pause=0);m.cast=True;return f.set_state(m,SECOND)
            m.step+=1
            if m.step<17:return
        f.set_state(m,DONE)

    # falling (state 5): pictures only, but a fallen soldier is still the goal of weapons in the air
    def fall(f,m):
        k=m.kind
        if k in MOUNT:
            if f.soldiers[m.index-1].hp:return                   # rider sits on his mount until it falls
            f.thrown_back(m)
        elif k in GHOST_FLYER|GHOST_CHARGE and m.number:pass
        elif k in EXPLODES:
            if m.fresh:f.enter(m,FALLING,4);f.blast(m.flies)
            else:f.thrown_back(m,8)
        elif k in CRUMBLES:
            f.enter(m,FALLING,4);n=m.width>>1
            for up,count in((0,n),(6,max(1,n-4)),(12,max(1,n-8))):
                for i in range(count):f.debris(m.y-up)
            f.enter(m,STILL,0)
        elif k in FOUR_PIECES:
            f.enter(m,FALLING,4)
            for up in(0,0,8,8):f.debris(m.y-up)
            f.enter(m,STILL,0)
        elif k in BLINKS:
            if m.fresh:f.enter(m,FALLING,4)
            m.step+=2
            if m.step<90:
                if m.step&31==0:
                    f.rng();f.rng();f.blast(True)                # somewhere on his body
            elif m.step>=120:f.enter(m,STILL,0)
        else:f.thrown_back(m)
    def thrown_back(f,m,up=0):
        if m.fresh:f.enter(m,FALLING,4)
        if m.step==0:
            vx,m.fall_vy=f.arc(5,60);m.fall_vx=vx if m.home_left else -vx
            m.fall_x,m.fall_y=m.x*16,(m.y-up)*16;m.on_ground=0
        m.step=m.step+1&255
        if m.on_ground:
            m.on_ground+=1
            if m.on_ground>42:f.enter(m,STILL,0)
            return
        f.push(m,div(m.fall_vx,16));m.fall_x+=m.fall_vx;m.fall_y+=m.fall_vy;m.fall_vy+=3
        g=f.height_at(m.x);m.y=div(m.fall_y,16)
        if g<m.y:
            m.y=g
            if m.fall_vy>=0:m.on_ground=1

    # ------------------------------------------------------------ effects
    def add(f,update,**values):
        """0x06031A14: into the first free slot. The original does not check for "none free" (slot lost, effect dropped)."""
        for i in range(80):
            if f.effects[i] is None:f.effects[i]=e=Effect(update,slot=i,**values);return e
    def remove(f,e):f.effects[e.slot]=None
    def sprite(f):
        """0x060319D0: room for one more picture this step? 40, none at all without animation"""
        if not f.animation or f.sprites>=40:return False
        f.sprites+=1;return True
    # -- picture only
    @staticmethod
    def arc(power,angle):return s16(div(power*COS[angle],16)),s16(div(-power*SIN[angle],16))       # 0x0602E238
    def film(f,e):
        """0x06031BF8: shows a picture sequence once"""
        if e.left==0:
            e.shown+=1
            if e.shown==len(e.frames):return f.remove(e)
            e.left=e.frames[e.shown]
        f.sprite();e.left-=1
    def blast(f,in_air):f.add(f.film,frames=frames(1 if in_air else 0),shown=-1,left=0)
    def dust(f,m):
        """0x0602F5AC: under the hooves of commanders and summoned creatures, not on background 6"""
        s=f.sides[m.side]
        if (191<=s.cls<=200 or not s.troop) and f.background[0]!=6 and not m.step&1 and f.rng()%10>5:
            f.rng();f.add(f.film,frames=frames(2),shown=-1,left=0)
    def debris(f,y):
        """0x06035E5C: a piece of a crumbling soldier; only its height decides how long it lasts"""
        if None not in f.effects:return
        f.rng();a=f.rng();p=f.rng();vx,vy=f.arc(p%3+2,60+a%60)
        f.add(f.debris_flies,y=y*16,vy=vy)
    def debris_flies(f,e):
        e.y+=e.vy;e.vy+=3
        f.sprite() if e.y>>4<=0xB0 else f.remove(e)
    def fragment(f,e):
        """0x060341F8: burning piece of the sky blast"""
        e.count+=1
        if e.count==31:f.remove(e);return f.blast(True)
        old=e.fx;e.fx=s16(e.fx+e.vx);e.fy=s16(e.fy+e.vy);e.vy+=3;e.x+=e.fx-old>>4
        if e.fy>>4<=f.height_at(e.x):return f.sprite()
        f.remove(e);f.blast(False)
    def muzzle_light(f,e):
        f.sprite();e.count+=1
        if e.count==8:f.remove(e)

    # -- arrows and bolts
    def launch(f,m,update,e,hit,width,steps,delay):
        x=m.x+(-(m.width>>1) if m.home_left else m.width>>1);goal=0 if m.side else 320
        f.add(update,x=x,y=m.y-(m.height>>1),z=m.z,at=e,goal_x=goal,hit=hit,left=(e.x if e else goal)<x,mirrored=m.mirrored,
              width=width,steps=steps,delay=delay,count=0,pause=0,phase='flying')
    def arrow(f,m,weapon,e,hit):f.launch(m,f.arrow_flies,e,hit,ARROW_WIDTH[weapon],PROJECTILE_STEPS,0)
    def bolt(f,m,weapon,e,hit):
        f.add(f.muzzle_light,count=0);f.launch(m,f.bolt_flies,e,hit,BOLT_WIDTH[weapon],BOLT_STEPS[weapon],4)
    def arrow_flies(f,p):f.fly(p,bolt=False)
    def bolt_flies(f,p):
        if p.delay:p.delay-=1
        else:f.fly(p,bolt=True)
    def fly(f,p,bolt):
        """0x06032260 arrows, 0x06032AF4 bolts; without a target 0x06032664, 0x06032E74"""
        e=p.at
        if p.phase=='stuck':                                     # an arrow stays in the body for a while
            p.count+=1
            if bolt or p.count>15:return f.remove(p)
            p.x=e.x+(4+p.width*8 if p.left else -4-p.width*8);p.y=e.y-(e.height>>1);p.z=e.z
            return f.draw_weapon(p)
        if p.phase=='deflected':
            p.count+=1
            if p.count>39:return f.remove(p)
            if p.count<(10 if bolt else 11):p.y-=half(10-p.count)
            else:p.y+=1+div(p.count-10,8)
            p.x+=1 if p.left else -1
            return f.draw_weapon(p) if p.y<=f.height_at(p.x)-8 else f.remove(p)
        if p.pause and p.pause<75:p.pause+=1;return              # behind the middle of a split screen
        p.count+=1
        if p.count==1:return f.draw_weapon(p)
        k=p.steps-p.count;w=p.width*8
        if e:
            if bolt:d=p.x-w-((e.width>>1)+e.x+1) if p.left else p.x+w-(e.x-(e.width>>1))
            else:d=p.x-(w-8)-((e.width>>1)+e.x) if p.left else p.x+w-8-(e.x-(e.width>>1))
        else:d=p.x-p.goal_x if p.left else p.x+w-8-p.goal_x
        if not(d>0 if p.left else d<0):return f.arrive(p) if e else f.remove(p)
        if not e and not k:return f.remove(p)
        if k:                                                    # what is left, spread over the steps left, at least 5
            v=div(d,k)
            if abs(v)<5:v=5 if v>0 or v==0 and p.left else -5
        else:v=d
        p.x-=v
        if not f.far or p.pause:
            dy=(e.y-(e.height>>1) if e else f.height_at(p.goal_x))-p.y
            if k:
                q=k-(0 if dy>=0 else (3 if bolt else 2) if e else 5 if bolt else 3);dy=div(dy,q or 1)
            p.y+=dy
        if not bolt:                                             # arrows rise at first
            rise=(12 if e else 22)-p.count
            if rise>0 and abs(p.x-(e.x if e else 0))>63:p.y-=(rise>>2)+(0 if e.flies else rise>>3) if e else rise*3>>3
        if e:
            dz=e.z-p.z;p.z+=div(dz,4) if k else dz
            if not k:return f.arrive(p)
        f.draw_weapon(p)
    def arrive(f,p):
        f.draw_weapon(p);p.pause=30;p.count=0;p.phase='stuck' if p.hit else 'deflected'
        if p.hit:p.at.incoming-=1;f.lose_hp(p.at)
    def draw_weapon(f,p):
        """0x060320D0, 0x06032554, 0x0603294C, 0x06032D44: on a split screen a weapon that passes the middle disappears
        for 74 steps and then comes in on the other half"""
        w=p.width*8;x=p.x+(half(p.z) if p.mirrored else -half(p.z))-(w if p.left else 0)
        if f.far:
            if p.pause:
                right=p.at.side if p.at else p.goal_x!=0
                if x<0x98 if right else x+w>0xA7:return
            elif x<0x98 if p.left else x+w>0xA7:
                if p.at and p.steps!=PROJECTILE_STEPS and p.count==1:p.mirrored=False
                    # ORIGINAL BUG (0x06032B2A): the first update of a bolt hands over its width as if it were the target and
                    # reads the boot ROM there. Matters only if the shooter's target has flown over into his half.
                elif p.at:p.y=min(p.y,p.at.y-(p.at.height>>1));p.mirrored=p.at.mirrored
                else:
                    if f.height_at(p.goal_x)<=p.y:p.y=f.height_at(x if p.steps==PROJECTILE_STEPS else p.goal_x)
                    p.mirrored=f.soldiers[10 if p.goal_x else 0].mirrored
                p.pause=1;return
        f.sprite()

    # -- fireballs (kind 49) and homing bolts (50, 62, 69)
    def fireballs(f,m,e,hit):
        """0x06033570, 0x06033658: two at a time, only the first counts"""
        x=m.x+(-m.width if m.home_left else m.width);y=m.y-(m.height*7>>3)+8
        a=f.add(f.fireball,delay=12,hit=hit,second=0);b=f.add(f.fireball,delay=0 if e else 15,hit=0,second=1 if e else 0)
        for p in(a,b):
            if not p:p=Effect(None)
            p.x,p.y,p.z,p.at,p.count=x,y,m.z,e,0;p.left=e.x<m.x if e else bool(m.side)
            if not e:p.goal_x=x+(-128 if m.side else 128)+f.rng()%100-50
    def fireball(f,p):
        """0x06033388: arrives 13 updates after its delay"""
        if p.delay:p.delay-=1;return
        p.count+=1;e=p.at;k=13-p.count
        gx,gy,gz,h=(e.x,e.y,e.z,e.height) if e else (p.goal_x,f.height_at(p.goal_x),p.z,0)
        d=p.x-gx;there=d<=0 if p.left else d>=0
        p.x-=div(d,k) if k else (7 if p.left else -7)
        dy=gy-((3*h if p.second else h)>>2)-p.y
        if not there and dy:dy=div(dy,(k-5 if dy<0 else k) or 1)
        p.y+=dy
        if not there and k:return f.sprite()
        f.blast(True)
        if p.hit:e.incoming-=1;f.lose_hp(e)
        f.remove(p)
    def homing_bolt(f,m,e,hit):
        """0x06033A80, 0x06033B64"""
        goal=e.x if e else m.x+(-256 if m.side else 256)+f.rng()%100-50
        a=f.rng();b=f.rng()
        f.add(f.homing_flies,x=m.x,y=m.y-2*m.height,z=m.z,at=e,goal_x=goal,hit=hit,count=0,vx=3-(div(goal-m.x,13)+a%6),vy=-(b%6+4))
    def homing_flies(f,p):
        """0x06033888: curves in and arrives after 26 updates at the latest"""
        p.count+=1;e=p.at;k=26-p.count;flying=False
        if p.count%2==0:
            p.vx-=(p.vx>0)-(p.vx<0);p.vy-=(p.vy>0)-(p.vy<0)
        dx=p.x-(e.x if e else p.goal_x);dy=p.y-(e.y-(e.height>>1) if e else f.height_at(p.goal_x))
        if k and abs(dx)>5:dx=div(dx,k);flying=True
        if k and abs(dy)>3:dy=div(dy,k);flying=True
        p.x-=dx;p.y-=dy
        if flying:
            p.x+=p.vx;p.y+=p.vy
            for _ in range(3):f.sprite()
            return
        f.blast(True)
        if p.hit:e.incoming-=1;f.lose_hp(e)
        f.remove(p)

    # -- spells of commanders and monsters: the blows fall at fixed steps
    def wave(f,m,x,next_in):
        """0x06033E74 (kinds 38, 73), 0x06035404 (43, 44, 54): an explosion on the ground"""
        f.add(f.wave_burns,by=m,x=x,next_in=next_in,shown=-1,left=0,edge=31 if next_in==3 else 32)
    def wave_burns(f,p):
        """0x06033CA4, 0x06035218: each step one blow on every enemy up to 8 pixels in front of it; the next explosion 16
        pixels further on starts after next_in steps"""
        m=p.by;low,high=(p.x-8,0x150) if m.side else (-0x50,p.x+8)
        for e in f.enemies(m):
            if not m.strikes:break
            if e.hp and e.x-e.width<=high and low<=e.x+e.width:f.spell_blow(m,e)
        if p.left==0:
            p.shown+=1;pictures=frames(0x1D)
            if p.shown==len(pictures):return f.remove(p)
            p.left=pictures[p.shown]
        f.sprite()
        if p.next_in==0:
            x=p.x+(-16 if m.side else 16)
            if -p.edge<=x<352:
                if p.edge==31:m.cast=True
                f.wave(m,x,3 if p.edge==31 else 1);p.next_in=-1
        elif p.next_in>0:p.next_in-=1
        p.left-=1
    def beam(f,p):
        """0x06035138: slanting ray; where it meets the ground a row of explosions starts"""
        p.count+=1
        if p.count<12:return
        if p.left==0:
            p.shown+=1;pictures=frames(0x1F)
            if p.shown>=len(pictures):return f.remove(p)
            p.left=pictures[p.shown]
        p.left-=1;x=f.draw_beam(p)
        if not p.blasted:p.blasted=True;f.wave(p.by,x,1)
    def draw_beam(f,p):
        """0x06034F60: pieces are laid end to end until the ground or the edge. ORIGINAL QUIRK: the end is found by drawing;
        without animation, or when the 40 sprites are used up, the ray "ends" at the caster or on the way."""
        m=p.by;b=picture(0x1F,p.shown);dx,dy=s8(b[1]),s8(b[2])
        x=m.x+(half(m.z) if m.mirrored else -half(m.z))+(half(-m.width) if m.side else m.width>>1)+1
        y=m.y-(m.height>>1)-m.z-b[7]
        if m.side:x-=b[6];dx=-dx
        while f.sprite():
            n=x+dx
            if (n<0 if m.side else n>319) or f.height_at(n)-dy-m.z<y:f.sprites-=1;break
            x=n;y+=dy
        return x
    def laser_glow(f,p):
        p.count+=1;f.sprite()
        if p.count<p.last:return
        if p.becomes_laser:p.update=f.laser;f.laser_length=0;p.by.cast=True
        else:f.remove(p)
    def laser(f,p):
        """0x06033FDC: 31 steps, each with as many blows on every enemy as he has HP. ORIGINAL BUG: the length is one
        variable (0x060A11A0) for both sides; if both fire at once one laser misses the end mark and the fight hangs."""
        f.laser_length+=8
        if f.laser_length==0x100:return f.remove(p)
        f.strike_all(p.by)
    def strike_all(f,m):
        """0x06031A7C"""
        m.charging=False
        for e in f.enemies(m):
            if e.hp:
                f.blast(e.flies)
                for _ in range(e.hp):f.spell_blow(m,e)
    def flash(f,p):
        """0x06031B70"""
        if p.delay:p.delay-=1
        else:f.strike_all(p.by);f.remove(p)
    def sky_blast(f,p):
        """0x06034464: climbs, bursts at 28, from 44 on a blow every second step"""
        p.count+=1;n=p.count;m=p.by
        if n>=43:
            if n%2==0 and not f.spell_blow_first(m):f.remove(p)
        elif n==33:
            for power,first,by in((1,65,10),(3,260,6)):
                for i in range(6):
                    a=first+by*i-3+f.rng()%6;b=power+f.rng()%2;vx,vy=f.arc(b,a-180 if a>180 else a)
                    f.add(f.fragment,by=m,x=p.x-8,fx=p.x-8<<4,fy=p.y<<4,vx=vx*4,vy=-vy if a>180 else vy,count=0)
        elif n==28:f.blast(True)
        elif n<29:
            if n<10:p.x=m.x+(-m.width if m.side else m.width);p.y=m.y-8-(m.height>>1)
            else:
                k=20-n or 1;p.x+=div(p.goal_x-p.x,k);p.y+=div(0x18-p.y,k)
            f.sprite()
    def lightning(f,p):
        """0x060349AC: shown for 14 steps, then every second bolt strikes"""
        if p.delay:p.delay-=1;return
        p.count+=1
        if p.count<15:
            h=p.y-p.z
            while f.sprite() and h>=0:h-=16
            if p.count==5:f.blast(False)
            return
        if p.strikes:f.spell_blow_first(p.by)
        f.remove(p)
    def column(f,p):
        """0x06034B88: from the 17th step on a blow every step"""
        m=p.by;p.count+=1;f.sprite();h=f.ground[0 if m.side else 319];last=9+(m.y<h)-(m.y>h)
        if p.count<9:return f.draw_column(p)
        if p.left==0:
            p.shown+=1
            if p.shown<last:p.left=frames(0x1E)[p.shown]
        if p.left:
            p.left-=1;f.draw_column(p)
            if p.shown<5:return
        if not f.spell_blow_first(m) and p.shown>last:f.remove(p)
    def draw_column(f,p):
        m=p.by;b=picture(0x1E,p.shown);dx,dy=s8(b[1]),s8(b[2])
        x=m.x+(half(m.z) if m.mirrored else -half(m.z))+(half(-m.width)-4 if m.side else m.width>>1)
        if m.side:dx=-dx
        y=m.y-(m.height>>1)-m.z-(b[7]>>1)+half(dy);x+=half(dx)-6
        while dy<y and f.sprite():
            if (x+dx<0 if m.side else x+dx>319):break
            x+=dx;y+=dy
    def swarm(f,p):
        """0x0603570C (kinds 45, 46), 0x06035AC8 (70): first blow at step 17, then every ninth, while the caster stands"""
        m=p.by
        if not m.hp or not m.strikes:return f.remove(p)
        p.count+=1;near=m.kind in VOLLEY
        if not near and f.rng()%15==0:
            f.rng();f.rng();f.add(f.film,frames=frames(2),shown=-1,left=0)
        if p.pause==0:
            p.pause=3;fall=f.rng()%3+2;x,goal=(319,0) if m.side else (0,319)
            if near:
                x=m.x+(-32 if m.side else 16)
                if f.soldiers[0 if m.side else 10].flies:fall=2-fall
            f.add(f.swarm_piece,x=x,y=m.y-(m.height>>1),goal_x=goal,fall=fall,speed=8+f.rng()%3,wings=0,pictures=FIGHT[u16(u16(12)+2*(4 if near else 3))])
        p.pause-=1
        if p.count>16:
            if f.spell_blow_first(m):p.count=8
            else:f.remove(p)
    def swarm_piece(f,p):
        """0x0603547C, picture only; wings = picture number + 256 x steps left"""
        d=p.goal_x-p.x
        if abs(d)<=p.speed:return f.remove(p)
        v=p.speed if d>=0 else -p.speed
        p.x+=half(v) if p.wings&255 else v
        y=p.fall-f.rng()%4+p.y
        if y>f.height_at(p.x):return f.remove(p)
        p.y=y
        if not p.wings&255:
            if f.rng()%15==0:p.wings=0x301
        else:
            p.wings-=256
            if not p.wings&0xFF00:
                p.wings+=1;p.wings=p.wings&0xFF00 if p.wings&255==p.pictures else p.wings|0x300
        f.sprite()
