"""Events of Langrisser II as a model: the five condition tables (0x060238BC to 0x060243D0, called by 0x060244CC) and
every script command that changes the state of the game or jumps (handlers in the table at 0x0607370C).
Checked against the original code by verify/check_events.py. Only drawing, sound, voice, movies and waiting are left out:
see VISUAL. Numbers of units, flags and addresses are those of the scripts; events.py prints the same scripts as text."""
import struct
import events as ev
import lgdata as lg
import spell_model
from ai_model import C,COST,eff,g
from level_model import level_up,s8
from summon_model import cells
from turn_model import gain
CURRENT,SP=ev.CURRENT,lg.spells(g)
VISUAL={0x00,0x01,0x23,0x30,0x32,0x33,0x38,0x3B,0x3C,0x3D,0x41,0x42,0x46,0x48,0x4D,0x52}
SAVE,SAVE_END=0x0609C960,0x0609CD88         # scenario, map, turn, flags, money, records of the heroes, bag
SCENARIO,MAP,TURN,MUSIC,STORY,TURNS,TOTAL,MONEY,FLAGS,HEROES,BAG=(x-SAVE for x in
    (0x0609C960,0x0609C964,0x0609C968,0x0609C984,0x0609C988,0x0609C99A,0x0609C9CC,0x0609C9CE,0x0609C9D0,0x0609C9F0,0x0609CCE8))
CHAPTER,CLEAR_EXP=g.exe_bytes(0x06073033,110),g.exe_bytes(0x060730FB,110)
BRIDGE,BONUS=g.exe_bytes(0x06073620,231),[b'\0'*4]+[g.exe_bytes(0x06070F90+4*i,4) for i in range(19)]
LEVELS=dict(cls=C,growth=g.exe_bytes(0x060752CB,2600),spell_level=g.exe_bytes(0x06075378,40),hero=dict(enumerate(BONUS)),
    spell_bit=struct.unpack('>32I',g.exe_bytes(0x06074C00,128)),change=lg.class_changes(g))
OPENING,LOOT,ACT,BEFORE,AFTER,PLACE,TURNS_BIT,FALLEN=0x80,0x40,1,2,4,8,0x10,0x20      # requests in 0x0609FC4C
class End(Exception):
    """command 14 (kind 2) or 15 (kind -1): the script never continues, not even the flag of its condition is set"""
class Undefined(Exception):
    """the original would read or run something outside its data"""
class World:
    """units: 20 bytearrays of 104 bytes. save: the bytes SAVE to SAVE_END. Grids of W x H cells: tile, terrain, owner and
    member (255 = empty), side (low half of 0x06091DB0). attr: terrain of the 256 tiles. e: event section,
    placed: unit section, layout: the untouched map section. ask: answers of the player and the fights."""
    def __init__(s,units,save,e,placed,W,H,tile,terrain,owner,member,side,attr,layout,ask,change_map=None):
        s.u,s.save,s.e,s.placed,s.W,s.H,s.tile,s.ter,s.owner,s.member,s.side,s.attr,s.layout,s.ask,s.change_map=units,save,e,placed,W,H,tile,terrain,owner,member,side,attr,layout,ask,change_map
        s.trigger=s.cur=s.target=None;s.cur_m=s.target_m=0;s.phase=1;s.start=False;s.hidden=None;s.end=s.next=0;s.rng=0
        s.first=[(0,0)]*20;s.kept=[];s.stack=[];s.counter=0;s.view=(0,0);s.seen=set();s.turned=set();s.fired=[];s.follows=True
        s.table=ev.conditions(e)
        for z in(owner,member,side,tile,terrain):z.append(0)      # one spare cell for places outside the map, see cell()
    # --- access
    def get(s,a,n=1):return int.from_bytes(s.save[a:a+n],'big')
    def put(s,a,v,n=1):s.save[a:a+n]=(v&(1<<8*n)-1).to_bytes(n,'big')
    def flag(s,base,n):return s.save[base+(n>>3)]>>(n&7)&1
    def set_flag(s,base,n,on=True):
        b=1<<(n&7);s.save[base+(n>>3)]=s.save[base+(n>>3)]|b if on else s.save[base+(n>>3)]&~b
    def find(s,n):
        """the first of the 20 units with this number, on the map or not"""
        return next((i for i,u in enumerate(s.u) if u[71]==n),None)
    def on_map(s,i):u=s.u[i];return u[0]!=255 and not u[2]&128 and not u[69]&128
    def real_side(s,i):return s.u[i][94] or s.u[i][77]
    def cell(s,x,y):
        """a unit can stand outside the map (255,255 = -1,-1); the original then writes outside its tables, harmlessly"""
        c=y*s.W+x;return c if 0<=c<2048 else 2048
    def pos(s,i,k=0):return s8(s.u[i][8*k+4]),s8(s.u[i][8*k+5])
    def alive(s,i,k):u=s.u[i];return u[8*k]!=255 and not u[8*k+2]&128
    def who(s,n):return s.trigger if n==CURRENT else s.find(n)
    def many(s,n):
        """units meant by commands 10 to 12: one, the one that set off the event, or F3 = all enemies on the map"""
        if n==0xF3:return [i for i in range(20) if s.on_map(i) and s.real_side(i)&12]
        i=s.who(n);return [] if i is None else [i]
    # --- conditions
    def fits(s,n,mode,i,k=None):
        """tables 1 and 2: 255 = anyone; mode 255 = anyone BUT n; otherwise exactly n. EF = a member of class 8F, table 2 only"""
        if n==255:return True
        if i is None:raise Undefined('an earlier command named a missing unit as the acting one')
        if mode==255:return n!=s.u[i][71]
        return n==s.u[i][71] or k is not None and n==0xEF and s.u[i][8*k:8*k+2]==b'\0\x8f'
    def fallen(s,ids):
        """true when all are defeated. Units that never came or that left alive do not count as defeated"""
        n=0
        for q in ids:
            if not q:continue
            i=s.find(q)
            if i is None or s.u[i][69]&128:return False
            if not s.u[i][2]&128:
                if s.u[i][3]:return False
                s.trigger=i     # only while the unit is not yet taken off the map
            n+=1
        return n>0
    def holder(s,c):
        i,k=s.owner[c],s.member[c]
        if i<20 and not s.u[i][69]&128 and not s.u[i][2]&128 and s.u[i][3] and not s.u[i][8*k+2]&128:return i
    def matches(s,t,r):
        if t==0:
            if r[1]!=255 and s.cur is None:raise Undefined('an earlier command named a missing unit as the acting one')
            if r[1]!=255 and not(r[1]==s.u[s.cur][71] and r[2] in(0,s.turn)):return False
            s.trigger=s.cur;return True
        if t==1:return s.fits(r[1],r[2],s.cur) and s.fits(r[3],r[4],s.target)
        if t==2:
            if r[1]==255:return s.fits(r[2],r[3],s.cur,s.cur_m) and s.fits(r[4],r[5],s.target,s.target_m)
            return s.fallen(r[2:])
        if t==4:return r[1]==s.phase and ev.u16(r,2) in(0,s.turn)
        x1,y1,x2,y2=r[4:8]
        if 0xF0<=r[1]<=0xF3:
            for y in range(y1,y2+1):
                for x in range(x1,x2+1):
                    c=s.cell(x,y);z=s.side[c]
                    if (z==1 if r[1]<0xF2 else z&12) and (r[1]&1 or s.member[c]==0):
                        i=s.holder(c)
                        if i is not None:s.trigger=i;return True
            return False
        i=s.find(r[1])
        if i is None:return False
        x,y=s.pos(i)
        if r[2]:                # the first unit itself may be gone: only its old place counts
            j=s.find(r[2])
            if j is None or not s.on_map(j):return False
            a,b=s.pos(j);ok=abs(a-x)+abs(b-y)<=r[3]
        else:ok=s.on_map(i) and x1<=x<=x2 and y1<=y<=y2
        if ok:s.trigger=i
        return ok
    def check(s,bits):
        """0x060244CC: one request after the other, in this order"""
        s.stack=[]
        for b,t in((OPENING,None),(LOOT,None),(ACT,0),(BEFORE,1),(AFTER,2),(FALLEN,2),(PLACE,3),(TURNS_BIT,4)):
            if not bits&b:continue
            s.trigger=None;s.start=b==OPENING or s.start and bool(bits&OPENING)
            if b==OPENING:s.first=[tuple(u[4:6]) for u in s.u];s.run(ev.opening(s.e));s.start=False
            elif b==LOOT:s.loot()
            else:
                for q,r,p in s.table:
                    if q!=t or s.flag(FLAGS,r[0]) or b==FALLEN and r[1]==255:continue
                    if s.matches(t,r):s.fired.append((t,r[0]));s.run(p);s.set_flag(FLAGS,r[0])
    # --- scripts
    turn=property(lambda s:s.get(TURN,4))
    def run(s,p):
        while s.e[p]!=ev.END:
            op=s.e[p]
            if op not in ev.LENGTH and op!=0x27:raise Undefined(f'command {op:02X}')
            n=5+s.e[p+2] if op==0x27 else ev.LENGTH[op];a=s.e[p+1:p+n];s.seen.add(p);s.pc=p
            q=None if op in VISUAL else getattr(s,f'op_{op:02x}')(a)
            p=p+n if q is None else q
    def op_02(s,a):s.speak(a)
    def op_03(s,a):s.give(a[0])
    def op_04(s,a):
        i=s.find(a[0])
        if i is None or not s.on_map(i):return ev.u16(a,1)
    def op_05(s,a):
        i=s.find(a[0])
        if i is not None and s.on_map(i):return ev.u16(a,1)
    def op_06(s,a):return None if s.flag(FLAGS,a[0]) else ev.u16(a,1)
    def op_07(s,a):return ev.u16(a,1) if s.flag(FLAGS,a[0]) else None
    def op_08(s,a):s.set_flag(FLAGS,a[1],not a[0])
    def op_09(s,a):return None if s.flag(STORY,a[0]) else ev.u16(a,1)
    def op_0a(s,a):return ev.u16(a,1) if s.flag(STORY,a[0]) else None
    def op_0b(s,a):s.set_flag(STORY,a[1],not a[0])
    def op_0c(s,a):s.put(MUSIC+2*(a[0]!=1),a[1],2)
    def op_0d(s,a):
        i=s.find(a[0])
        if i is None or not s.u[i][69]&128:return
        u=s.u[i]
        if a[1]!=255:u[4:6]=a[1:3]
        s.refresh();u[2]&=127;x,y=s.pos(i);s.settle(i,x,y,0);s.arrive(i)
    def op_0e(s,a):
        i=s.find(a[0])
        if i is None or not s.on_map(i):return
        u=s.u[i];dead=not u[3] and s.hidden is None
        if not dead:u[69]|=128
        for k in range(8):
            if not s.alive(i,k):continue
            c=s.cell(*s.pos(i,k));mine=(s.owner[c],s.member[c])==(i,k);s.owner[c]=s.member[c]=255;s.side[c]=0
            if mine and dead:u[8*k+2]|=128
    def op_10(s,a):
        for i in s.many(a[0]):
            if a[1]==56 and a[0]!=0xF3 and s.u[i][71]<20:   # meant for the equipment (72), never used
                b,old=s.save,s.u[i][72]
                q=next((q for q in range(BAG,BAG+160,4) if old and b[q]==old and b[q+1]==s.u[i][71]),None)
                if q is not None:b[q+1]=255
                s.give(a[2]);q=next((q for q in range(BAG,BAG+160,4) if b[q]==a[2]),None)
                if q is not None:b[q+1]=s.u[i][71]
            s.u[i][a[1]]=a[2]
            if a[1] in(100,101):s.turned.discard(i)
    def op_11(s,a):
        for i in s.many(a[0]):s.u[i][76]|=a[1]
    def op_12(s,a):
        for i in s.many(a[0]):s.u[i][76]&=~a[1]
    def op_13(s,a):s.clean()
    def op_14(s,a):
        b=s.save;q=next((q for q in range(BAG,BAG+160,4) if b[q]==14),None);s.end,s.next=2,a[0]
        if q is not None:
            b[q]=13;i=None if b[q+1]==255 else s.find(b[q+1])
            if i is not None:s.u[i][72]=13
        s.put(TURNS+2*s8(CHAPTER[s.get(SCENARIO,4)]),s.turn,2);t=int.from_bytes(s.save[TOTAL:TOTAL+2],'big',signed=True)+s.turn;s.put(TOTAL,t if t<65537 else 65535,2)
        raise End
    def op_15(s,a):s.end,s.next=-1,s.get(SCENARIO,4);raise End
    def op_16(s,a):return ev.u16(a,0)
    def op_17(s,a):s.stack.append(s.pc+3);return ev.u16(a,0)
    def op_18(s,a):return s.stack.pop()
    def op_19(s,a):return None if s.counter==a[0] else ev.u16(a,1)
    def op_1a(s,a):return ev.u16(a,1) if s.counter==a[0] else None
    def op_1b(s,a):s.counter=0
    def op_1c(s,a):s.counter+=a[0]
    def op_1d(s,a):
        s.speak(a);return ev.u16(a,5) if s.ask.second_of_two() else None
    def op_1e(s,a):
        i=s.find(a[0])
        if i is None:return
        for k in range(1,8):s.u[i][8*k+2]&=127
        s.settle(i,*s.pos(i),1);s.arrive(i)
    def op_1f(s,a):
        for y in range(a[1],a[3]+1):
            for x in range(a[0],a[2]+1):
                if s.tile[s.cell(x,y)]==255:s.set_tile(x,y,s.layout[2+s.cell(x,y)])
    def op_20(s,a):s.rng=(s.rng+1)*0x3D09&65535;s.set_flag(FLAGS,a[s.rng&3])
    def op_21(s,a):s.set_tile(*a)
    def op_22(s,a):
        n=2*s.turn-(s.phase==1)
        if s.turn>=a[2] or n>=s.H-1:return
        y=max(1,n-1)
        for x in range(1,s.W-1):
            c=s.cell(x,y)
            if s.ter[c] in(6,9,10,13,20) or y!=1 and s.tile[c-s.W]!=0x80:continue
            s.set_tile(x,y,0x80)
            if s.owner[c]!=255:s.u[s.owner[c]][8*s.member[c]+3]=0
        s.clean()
    def op_24(s,a):
        i=s.find(a[0])
        if i is None:return
        s.cur,s.cur_m=i,0;left=ev.u16(a,1)+s.u[i][90]
        while left:s.u[i][90]=min(left,255);left-=s.u[i][90];s.level()     # what a level-up left over is overwritten
    def op_25(s,a):s.cast(3,a[0],a[1],a[2])
    def op_26(s,a):
        i=s.find(a[0]);s.cur=i
        if i is None:return
        j=s.find(a[1]);j=i if j is None else j;s.target=j;s.cur_m=s.target_m=0;u,v=s.u[i],s.u[j]
        if a[2]==0:
            if u[2]&128:return
            s.vanish(j)
            if v[3] or s.hidden is not None:v[69]|=128
            else:
                for k in range(8):
                    if v[8*k]!=255:v[8*k+2]|=128
            return
        if a[2]==2:v[69]&=127;v[2]&=127;s.put_down(j,0,a[3],a[4]);s.side[s.cell(*s.pos(j))]=0
        if a[2]<3:s.appear(j,a[3],a[4],j if a[2]==2 else s.vanish(j))
        if u[71]!=22:
            u[86]=max(0,s8(u[86])-s8(SP[20][2]))
            if not s.start:u[2]|=1
    def op_27(s,a):
        for n in a[2:2+a[1]]:
            if n==255:return
            i=s.find(n)
            if i is None or not s.on_map(i):return ev.u16(a,2+a[1])
    def op_28(s,a):s.refresh()
    def op_29(s,a):return ev.u16(a,1) if s.trigger is None or s.u[s.trigger][68]&1!=a[0] else None
    def op_2a(s,a):
        for i in range(20):
            x,y=s.pos(i)
            if s.u[i][72]==a[0] and s.on_map(i) and s8(s.real_side(i))==a[1] and a[2]<=x<=a[4] and a[3]<=y<=a[5]:s.trigger=i;return
        return ev.u16(a,6)
    def op_2b(s,a):return ev.u16(a,2) if s.trigger is not None and (s.u[s.trigger][71]==a[1])==bool(a[0]) else None
    def op_2c(s,a):
        i=s.who(a[0])
        if i is None:return s.pc+1      # original bug: goes on reading at its own arguments
        return None if s.u[i][a[1]]==a[2] else ev.u16(a,3)
    def op_2d(s,a):
        i=next((i for i in range(20) if s.u[i][72]==14),None)
        if i is None:return
        j=s.cur if s.cur!=i else s.target
        if not s.u[j][3]:
            j=s.find(1)
            if j is None:return
        b,u,v=s.save,s.u[i],s.u[j]
        if u[77]==1:
            q=next((q for q in range(BAG,BAG+160,4) if b[q]==14),None)
            if q is not None:b[q]=0
        u[72]=0
        if v[77]==1:
            q=next((q for q in range(BAG,BAG+160,4) if v[72] and b[q]==v[72]),None)
            if q is not None:b[q+1]=255;v[72]=0
            s.give(14);q=next((q for q in range(BAG,BAG+160,4) if b[q]==14),None)
            if q is None:return
            b[q+1]=v[71]
            for z in s.u:
                if z[77]&12:z[76],z[78]=0x22,v[71]
        else:v[76],v[79],v[80]=1,23,1
        v[72]=14
    def op_2e(s,a):
        i,j=s.find(a[0]),s.find(a[1])
        if i is None:return
        if j is not None:s.u[j][71]=0;s.u[j][0:2]=b'\xff\xff'
        r=next((r for r in lg.placements(s.placed) if r[25]==a[1]),None)
        if r is None:return
        u=s.u[i];(s.load_hero if a[1]<20 else load)(u,r);u[68:70]=bytes([u[68],u[69]|128]);u[96:98]=b'\0\0';s.turned.discard(i)
        for k in range(8):u[8*k+2:8*k+4]=b'\0\x0a'
    def op_2f(s,a):
        for x in range(31,10,-1):
            for y in range(10,21):s.set_tile(x,y,BRIDGE[(y-10)*21+x-11]);s.ter[s.cell(x,y)]=15
            for i in range(20):
                if not s.on_map(i):continue
                u=s.u[i]
                for k in range(8):
                    if s.alive(i,k) and s.ter[s.cell(*s.pos(i,k))]==15 and COST[C[u[8*k]<<8|u[8*k+1]][2]][15]<0:u[8*k+3]=0
            s.clean()
        for c in range(s.W*s.H):
            if s.ter[c]==14:s.ter[c]=15
    def op_31(s,a):
        b=s.save
        for q in range(BAG,BAG+160,4):
            if b[q]==8:
                b[q]=9;i=None if b[q+1]==255 else s.find(b[q+1])
                if i is None:return
                s.u[i][72]=9
    def op_34(s,a):
        i=s.find(a[0])
        if i is not None:s.kept.append((a[0],*s.u[i][4:6]))     # the original has room for 6 and does not check
    def op_35(s,a):
        for n,x,y in reversed(s.kept):
            i=s.find(n)
            if i is not None:s.u[i][4:6]=bytes([x,y])
    def op_36(s,a):
        i=s.find(a[0])
        if i is None:return
        u=s.u[i]
        if a[1]!=255:u[4:6]=a[1:3]
        u[69]&=127;u[2]&=127;c=s.cell(*s.pos(i));s.owner[c],s.member[c],s.side[c]=i,0,u[77]
        if s.start:
            for k in range(1,8):u[8*k+2]|=128
    def op_37(s,a):
        for u in s.u:
            if u[71]!=a[0]:continue
            if a[1]:
                for k in range(1,7):u[8*k+2]|=128
            else:u[69]|=128
    def op_39(s,a):s.owner[:2048]=s.member[:2048]=b'\xff'*2048;s.side[:2048]=bytes(2048)
    def op_3a(s,a):
        i=s.find(a[0])
        if i is None:return
        u=s.u[i]
        if a[1]:u[94]=u[94] or u[77];u[77]=a[1];u[2]|=32
        else:
            if u[94]:u[77],u[94]=u[94],0
            u[2]&=~32
    def op_3e(s,a):
        i=s.find(a[0])
        if i is not None:s.face(i,a[1])
    def op_3d(s,a):s.follows=bool(a[0])
    def op_3f(s,a):
        i=s.find(a[0])
        if i is None:return
        u=s.u[i];x,y=a[1],a[2]
        if x==255:
            if u[77]==1:x,y=s.first[i]
            else:
                r=next((r for r in lg.placements(s.placed) if r[25]==u[71]),None)
                if r is None:return
                x,y=r[23],r[24]
        old=s.cell(*s.pos(i));s.put_down(i,0,x,y);new=s.cell(*s.pos(i));b=s.side[old];s.side[old]=0;s.side[new]|=b
        for z in(s.owner,s.member):z[old],z[new]=z[new],z[old]
        s.turned.add(i)
    def op_40(s,a):
        if s.trigger is None:return
        u=s.u[s.trigger];u[a[0]]=u[a[0]]+a[1]&255
        if a[0]==70:u[71]=u[71]+a[1]&255
    def op_43(s,a):
        s.speak(a);n=s.ask.of_three();return ev.u16(a,5+2*n) if n else None
    def op_44(s,a):
        i,j=s.find(a[0]),s.find(a[1])
        if i is not None and j is not None:s.cast(1,a[0],*s.pos(j))
    def op_45(s,a):
        i=s.find(a[0])
        if i is None:return
        u=s.u[i];u[68:70]=b'\0\x80'
        for k in range(8):
            if u[8*k:8*k+2]!=b'\xff\xff':u[8*k+2:8*k+5]=b'\0\x0a\xff'
    def op_47(s,a):
        s.put(MAP,a[0],4);s.attr,s.layout=s.change_map(a[1]);s.W,s.H=s.layout[0],s.layout[1];n=s.W*s.H
        s.tile[:n]=s.layout[2:2+n];s.ter[:n]=bytes(s.attr[t] for t in s.layout[2:2+n]);s.side[:n]=bytes(n)
    def op_49(s,a):s.save[HEROES+a[0]]=a[1]
    def op_4a(s,a):s.save[HEROES+a[0]]=s.save[HEROES+a[0]]+a[1]&255
    def op_4b(s,a):s.set_flag(HEROES+20,a[0]-0x77)
    def op_4c(s,a):s.put(HEROES+12,s.get(HEROES+12,4)|1<<a[0],4)
    def op_4e(s,a):s.put(MONEY,s.get(MONEY,2)+ev.u16(a,0),2)
    def op_4f(s,a):
        if CHAPTER[s.get(SCENARIO,4)]==21:return
        for i,u in enumerate(s.u):
            if not u[69]&32 and u[71]<20 and s.on_map(i):u[90]=min(255,u[90]+s8(CLEAR_EXP[s.get(SCENARIO,4)]))
        s.level()
        for u in s.u:
            for k in range(8):u[8*k+2]&=254
    def op_50(s,a):s.put(MAP,a[0],4)
    def op_51(s,a):
        s.cur,s.target=s.find(a[0]),s.find(a[1]);s.cur_m=s.target_m=0
        if None in(s.cur,s.target):raise Undefined('command 51 without one of its units')
        s.ask.fight(s);s.finish()
    def op_53(s,a):s.cast(4,a[0],a[1],a[2])
    def op_54(s,a):
        j=s.find(a[1])
        if j is not None:s.cast(2,a[0],*s.pos(j))
    def op_56(s,a):
        s.hidden=[(u[2],bytes(u[68:70])) for u in s.u[:8]]
        for u in s.u[:8]:u[2]&=127;u[69]|=128
    # --- parts
    def speak(s,a):
        """02, 1D, 43: only the direction of the speaker changes"""
        n=a[0]
        if n==CURRENT:n=0 if s.trigger is None else s.u[s.trigger][71]
        i=s.find(n) if n and s.get(SCENARIO,4)<99 else None
        if i is None or s.u[i][69]&128 or s.u[i][2]&128:return
        x,y=s.pos(i)
        if 0<x<s.W and 0<y<s.H and (a[3] or 0<=x-s.view[0]<11 and 0<=y-s.view[1]<9):s.face(i,a[1])
    def face(s,i,d):
        """F4 up, F5 down, F6 left, F7 right, or towards a unit (the original reads address 0, the boot ROM, when it does not exist; here 0,0)"""
        if d<0xF4:
            j=s.find(d);x,y=s.pos(i);a,b=(0,0) if j is None else s.pos(j);x-=a;y-=b
            d=(0xF4 if y>=0 else 0xF5) if abs(x)<abs(y) else 0xF6 if x>=0 else 0xF7
        s.u[i][100:102]=(0x1000<<d-0xF4).to_bytes(2,'big');s.turned.discard(i)
    def set_tile(s,x,y,t):c=s.cell(x,y);s.tile[c],s.ter[c]=t,s.attr[t]
    def refresh(s):
        """0x0601CA90, 0x0601CB2C. Never empties a cell"""
        for i in range(20):
            if s.on_map(i):
                for k in range(8):
                    if s.alive(i,k):c=s.cell(*s.pos(i,k));s.owner[c],s.member[c]=i,k
        for c in range(2048):
            if s.owner[c]!=255:s.side[c]=s.u[s.owner[c]][77]&15
    def put_down(s,i,k,x,y):
        """0x0601BDB4: nearest cell without a side the COMMANDER could stand on; it is marked F"""
        u=s.u[i];T=COST[C[u[0]<<8|u[1]][2]]
        for a,b in cells(x,y):
            if 0<a<s.W and 0<b<s.H and T[s.ter[s.cell(a,b)]]!=-1 and not s.side[s.cell(a,b)]:break
        else:raise Undefined('no place left on the map: the original never stops looking')
        s.side[s.cell(a,b)]=15;u[8*k+4],u[8*k+5]=a,b
    def settle(s,i,x,y,first):
        for k in range(first,8):
            if k==0 or s.alive(i,k):s.put_down(i,k,x,y)
        for k in range(8):
            if s.alive(i,k):s.side[s.cell(*s.pos(i,k))]=0
    def vanish(s,j):
        """0x060463AC, part of the scene: empties the cells of whoever the tables have on the cell of j"""
        i=s.owner[s.cell(*s.pos(j))]
        if i==255:raise Undefined('nobody on the cell: the original empties the cells of whatever lies behind the units')
        for k in range(1 if s.hidden is not None else 8):
            if s.alive(i,k):
                c=s.cell(*s.pos(i,k))
                if s.owner[c]!=255:s.u[s.owner[c]][8*s.member[c]+2]&=253;s.owner[c]=s.member[c]=255;s.side[c]=0
        return i
    def appear(s,j,x,y,shown):
        """0x06027DEC and 0x060464E8, part of the scene: the commander near x,y, everybody around the cursor, which is on him.
        shown: the unit whose picture appears, the one that vanished before"""
        if not s.follows:raise Undefined('the cursor does not follow (command 3D)')
        s.put_down(j,0,x,y);s.side[s.cell(*s.pos(j))]=0
        s.settle(j,*s.pos(j),0);s.refresh()
        for k in range(8 if shown is not None else 0):
            if s.alive(shown,k):c=s.cell(*s.pos(shown,k));s.owner[c],s.member[c],s.side[c]=shown,k,s.u[shown][77]&15;s.u[shown][8*k+2]|=2
    def arrive(s,i):
        s.u[i][69]&=127
        for k in range(8):
            if s.alive(i,k):c=s.cell(*s.pos(i,k));s.owner[c],s.member[c],s.side[c]=i,k,s.u[i][77]&15
    def clean(s):
        """0x0601D328: takes the defeated off the map, or turns them into vampires"""
        for i,u in enumerate(s.u):
            if not s.on_map(i):continue
            gone=range(1,8)
            if not u[3]:
                if not u[69]&16:gone=range(8)
                else:
                    u[69]=u[69]&0xEF|0x20;u[94]=u[94] or u[77];c=C[5];u[0:2]=b'\0\5';u[3]=10;u[75],u[76]=1,0
                    u[85],u[91],u[92],u[93],u[86],u[87],u[74],u[77]=c[6],c[7],c[8],c[9],c[10],c[10],c[11],u[97];s.sides()
            for k in gone:
                if u[8*k+2]&128 or (u[8*k:8*k+2]==b'\xff\xff' if len(gone)==8 else u[8*k+3]):continue
                u[8*k+2]|=128;c=s.cell(*s.pos(i,k));s.owner[c]=s.member[c]=255;s.side[c]=0
    def sides(s):
        for c in range(2048):
            if s.owner[c]!=255:s.side[c]=s.u[s.owner[c]][77]&15
    def level(s):
        for i,u in enumerate(s.u):
            if not s.on_map(i):continue
            n=u[71];h=bytearray(s.save[HEROES-40+40*n:HEROES+40*n]) if 0<n<20 else bytearray(40);b=bytearray(s.save[BAG:BAG+160])
            level_up(u,h,LEVELS,s.ask.change,bag=b);s.save[BAG:BAG+160]=b
            if 0<n<20:s.save[HEROES-40+40*n:HEROES+40*n]=h
    def give(s,n):
        b=s.save;q=next((q for q in range(BAG,BAG+160,4) if not b[q]),None)
        if q is not None:b[q],b[q+1]=n,255;s.sort(255);return
        q=s.ask.discard()
        if q is not None:b[BAG+4*q],b[BAG+4*q+1]=n,255
        s.sort(0)
    def sort(s,own):
        """0x0603F568"""
        b=s.save;L=[(b[q],b[q+1]) for q in range(BAG,BAG+160,4)]
        for _ in range(40):
            same=True
            for q in range(39):
                (n,o),(m,p)=L[q],L[q+1]
                if o!=own and (not n or m and (p==own or n>m or n==m and p!=255 and o<=p)):
                    same=same and L[q]==L[q+1];L[q],L[q+1]=L[q+1],L[q]
            if same:break
        for q,(n,o) in enumerate(L):b[BAG+4*q],b[BAG+4*q+1]=n,o
    def cast(s,n,by,x,y):
        """0x06025CDC: spells 1 to 4 with their real effect. Nobody gains experience"""
        i=s.find(by);s.cur=i
        if i is None:return
        s.cur_m=s.target_m=0;u=s.u[i];kind=SP[n][1];c=s.cell(x,y)
        if kind<128:r=C[u[0]<<8|u[1]][3]+int(s8(u[89])/4)+1+kind;hit={(a,b) for a in range(1,s.W-1) for b in range(1,s.H-1) if abs(a-x)+abs(b-y)<r}
        elif s.owner[c]==255 or not s.foe(i,s.owner[c]):hit=set()
        else:j,k=s.owner[c],s.member[c];hit={s.pos(j,q) for q in(range(8) if kind==0x83 else [k]) if s.alive(j,q)}
        for a,b in hit:
            c=s.cell(a,b);j,k=s.owner[c],s.member[c]
            if j==255 or not s.foe(i,j):continue
            v=s.u[j];cl=v[8*k]<<8|v[8*k+1];P,z=spell_model.power(n,s8(u[89]),C[u[0]<<8|u[1]][3],C[cl][2],s.ter[c],s.tile[c])
            rs=spell_model.resist(v[72:74],v[74],k,cl,v[68]<<8|v[69]);v[8*k+3]-=spell_model.dmg(P,rs,z,0 if k else eff(v[72:74],7),v[8*k+3])
        if not s.start:u[86]=max(0,s8(u[86])-s8(SP[n][2]));u[2]|=1
    def foe(s,i,j):
        """not on the same side and not led along by somebody (AI bit 8)"""
        v=s.u[j]
        if v[77]&s.u[i][77]:return False
        q=s.find(v[81]) if v[76]&8 and v[81]<128 else None
        return q is None or q==j or not s.on_map(q)
    def finish(s):
        """0x06021338, after a fight between s.cur and s.target"""
        for (i,k),(j,l) in(((s.cur,s.cur_m),(s.target,s.target_m)),((s.target,s.target_m),(s.cur,s.cur_m))):
            u,v=s.u[i],s.u[j]
            if u[8*k+3]:continue
            gain(v,C[u[8*k]<<8|u[8*k+1]][15])
            if not u[69]&32 and not s.real_side(i)&1:
                n=v[96]<<8|v[97]
                if v[77]&1 and n!=255:v[96:98]=(n+1&65535).to_bytes(2,'big')
                if not k:u[96:98]=(v[71]+1).to_bytes(2,'big')
        a,b=s.u[s.cur],s.u[s.target];lord=lambda u,k:not k and u[0:2]==b'\0\x5d';gone=False
        if lord(a,s.cur_m):
            gone=not a[3]
            if not gone and not s.target_m and not b[3]:s.bite(b,a)
        if not gone and lord(b,s.target_m):
            gone=not b[3]
            if not gone and not s.cur_m and not a[3]:s.bite(a,b)
        if gone:
            for u in s.u:
                if u[69]&32:u[3]=0
    def bite(s,u,by):
        """0x06021268: a hero (2 to 19) beaten by a vampire lord will rise again on his side"""
        n=u[71]
        if 1<n<20:
            h=HEROES-40+40*n;b=s.save;b[h:h+2]=u[0:2];b[h+10],b[h+3],b[h+4],b[h+5]=u[89],u[90],u[83],u[84];b[h+12:h+16]=u[64:68]
            b[h+31],b[h+32]=u[72],u[73];s.put(h+34,s.get(h+34,2)+(u[96]<<8|u[97]),2);b[h+11]=u[75];u[69]|=16
            if s.get(h+38,2)==255:s.put(h+38,256,2)     # original bug: counts the defeat only here
        u[96:98]=(s8(by[94]) or by[77]).to_bytes(2,'big',signed=True)
    def loot(s):
        """0x060243F0: who defeated the enemy does not matter, only that +96 is not 0"""
        for i,u in enumerate(s.u):
            if s8(s.real_side(i))&1 or not(u[96] or u[97]) or CHAPTER[s.get(SCENARIO,4)]==21:continue
            for a,keep in((72,(13,14,15,18,19)),(73,(25,))):
                n=u[a]
                if n and n not in keep:u[a]=0;s.give(n)
    def load_hero(s,u,r):
        """0x0601B884: a hero's own record counts, only place, side, AI and troops come from the placement record r"""
        n=r[25];h=s.save[HEROES-40+40*n:HEROES+40*n];u[71],u[77],u[88],u[98:100]=n,r[11],r[8],bytes([0,r[28]])
        u[68:70]=bytes([r[4]|h[16],r[5]|h[17]]);u[75],u[76]=r[9],r[10];u[78:83]=r[12:17];u[4],u[5]=r[23],r[24];u[0:2]=h[0:2]
        u[89],u[90],u[83],u[84]=h[10],h[3],h[4],h[5];u[64:68]=h[12:16];u[72],u[73]=h[31],h[32]
        u[86]=u[87]=(min(99,2*s8(h[2])) if h[31]==12 else h[2])&255;c=C[u[0]<<8|u[1]];e=BONUS[n]
        u[85],u[91],u[92],u[93],u[74]=c[6]+h[9]+e[2]&255,c[7],c[8]+h[7]+e[0]&255,c[9]+h[8]+e[1]&255,c[11];troops(u,r)
def load(u,r):
    """0x0601BAC0: every other unit is filled from its placement record alone"""
    if r[23]!=255:u[4],u[5]=r[23],r[24]
    u[72],u[73],u[88],u[68:70],u[75],u[76],u[77]=r[6],r[7],r[8],r[4:6],r[9],r[10],r[11];u[78:83]=r[12:17]
    u[89],u[90],u[86],u[87],u[83],u[84]=r[17:23];u[64:68]=r[0:4];u[71]=r[25];u[98:100]=bytes([0,r[28]]);u[0:2]=r[26:28]
    c=C[u[0]<<8|u[1]];u[85],u[91],u[92],u[93],u[74]=c[6],c[7],c[8],c[9],c[11]
    if u[72]==12:u[86]=u[87]=min(99,2*s8(u[87]))&255
    troops(u,r)
def troops(u,r):
    for k in range(1,7):u[8*k:8*k+2]=r[28+2*k:30+2*k]
    u[100:102]=b'\x40\0' if u[77]&1 else b'\x80\0'
