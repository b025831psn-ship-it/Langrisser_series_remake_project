"""Event conditions, script commands and whole scenario scripts against event_model.
Arguments: seed seconds [scenarios] [-v]; -v lists the conditions that never came true. 60 seconds reach every command.
Five parts: the condition checkers alone on made-up tables; the same on the real tables of every scenario; each command alone
with random arguments; the real scripts run from beginning to end on random battlefields; and the real openings on the real
line-up, followed by the events of turns 1 to 30.
Drawing, sound and waiting are switched off in the memory copy; the player's answers and the damage of fights are random and
given to both sides. The event buffer (0x25E7F000, video memory) is moved to work RAM because the runner has no video memory."""
import os,sys,random,struct,time,collections
import world
from world import *
import event_model as M
import events as ev
import lgdata as lg

EV,SC,PL,OWN,FLG,TIL,ATT=0x06007000,0x20299000,0x20292800,0x06097150,0x06091DB0,0x0609A950,0x06093F00
FIGHT,YESNO,THREE,DISCARD,CLASS,WAIT,SCRIPT=0x060381D0,0x0603CFB0,0x0603CFF0,0x0603FC08,0x06042C64,0x0601E874,0x060280F4
QUIET=(0x0601D794,0x0602070C,0x0601DED0,0x06012D58,0x06012D70,0x06014DDC,0x06014E10,0x0606F3B0,0x06011818,0x060125BC,
    0x06014BC0,0x06014B9C,0x06017064,0x0601C420,0x0601C718,0x0601731C,0x06012F38,0x06017988,0x0603CFD0,0x060134EC,0x06013504,0x06013880,0x060236F8,
    0x06023758,0x0601FB30,0x0602BD54,0x0602BD88,0x0603E1F4,0x0603E7AC,0x0603E26C,0x0603E2E0,0x06015E6C,0x060277A0,0x06031A50,0x06031A14,0x06043F94,
    0x06043E2C,0x0601E728,0x06017150,0x0601DA90,0x06017438,0x06020760,0x06016FF0,0x06042150,0x0601D840,0x06011840,0x0601518C,0x06016208,0x06017F9C,0x06046C10,0x06043EF4,0x06044278)
# the scene of command 26 empties and fills the cells and moves the unit, so it runs; the cursor is where it is sent at once
MOVE_CURSOR,SCENE=0x0601D90C,0x06046CB0;SCENES={0x1B:0x06046670,0x1C:0x0604669C,0x1D:0x060466F4}
def patch():
    """the switched-off copy of high RAM"""
    b=bytearray(HB);code=lambda a,*w:struct.pack_into(f'>{len(w)}H',b,a&0xFFFFF,*w)
    for a in range(0x10000,0x76000,4):
        v=int.from_bytes(b[a:a+4],'big')
        if v>>12==0x25E7F:b[a:a+4]=(EV+(v&0xFFF)).to_bytes(4,'big')
    for a in QUIET:code(a,0x000B,0x0009)
    code(0x0602BC34,0xD001,0x000B,0x0009,0x0009,EV>>16,(EV&0xFFFF)-16);b[(EV&0xFFFFF)-16]=0   # an empty text
    code(FIGHT,0xD001,0x402B,0x0009,0x0009,0x0602,0x1338)               # after the trap: 0x06021338
    code(DISCARD,0xD001,0x402B,0xE400,0x0009,0x0603,0xF568)             # after the trap: sort the bag
    return bytes(b)
world.HB=patch()
SCEN=lg.archive(M.g.file('SCEN.DAT'))
class Stop(Exception):pass
class Ask:
    """random answers, noted by the original and repeated by the model"""
    def __init__(s,rng):s.rng=rng;s.log=[]
    def new(s,v):s.log.append(v);return v
    def next(s):return s.log.pop(0)
    second_of_two=of_three=discard=lambda s:s.next()
    def change(s,a,b):return b if s.next() else a
    def fight(s,m):
        x,y=s.next()
        m.u[m.cur][3],m.u[m.target][3]=x,y
def handler(ask,depth=None,fired=None):
    def h(a):
        if a==WAIT:
            if g_reg(4)==0:raise Stop
            w32(0x06099750,0);return 0
        if a==MOVE_CURSOR:w32(0x06099A44,r32(0x0609987C));w32(0x06099A48,r32(0x06099868));return 0
        if a==SCENE:
            for p,n in zip((0x060A7110,0x060A74F0,0x060A7584,0x060A714C),range(4,8)):w32(p,g_reg(n))
            if r32(0x060A7150)==0x1D:w32(0x060A715C,r32(0x0609CDA0))
            if r32(0x060A7150) in SCENES:U.in_dll(L,'PC').value=SCENES[r32(0x060A7150)];return
            return 0
        if a==SCRIPT:fired.append((g_reg(4)-EV,r32(0x0609FECC)));return 0
        if a==YESNO:w32(0x0609FEC8,ask.new(ask.rng.randrange(2)))
        elif a==THREE:w32(0x0609FEC8,ask.new(ask.rng.randrange(3)))
        elif a==CLASS:
            two=r8(0x060A70F2)!=255;wr(0x060A70F0,bytes([ask.new(ask.rng.randrange(2)) if two else ask.new(0)]))
        elif a==DISCARD:
            q=ask.new(ask.rng.choice([None,*range(40)]))
            if q is not None:wr(0x0609CCE8+4*q,bytes([r8(0x0609FC43),255]))
            return 'go'
        elif a==FIGHT:
            hp=[r8(r32(p)+3) for p in(0x0609CD94,0x0609CDA0)];new=ask.new(tuple(ask.rng.choice([0,x,ask.rng.randint(0,x)]) for x in hp))
            for p,v in zip((0x0609CD94,0x0609CDA0),new):wr(r32(p)+3,bytes([v]))
            return 'go'
        return 0
    return h
def g_reg(n):return (U*16).in_dll(L,'R')[n]
def layout(k):
    """map section k of the loaded scenario as the program unpacks it, and the terrain of its tiles"""
    call(0x0601158C,0x060C8000,SC+r32(SC+4*(5*k+3)));attr=rd(0x060C8000,512)[::2]
    call(0x0601158C,0x060C8000,SC+r32(SC+4*(5*k+5)));w,h=rd(0x060C8000,2);return attr,rd(0x060C8000,2+w*h)
def loader(n):
    """scenario n from the disc into memory with the original loading functions"""
    load(world.HB,LB);w32(0x0609C960,n);wr(SC,SCEN[n-1]);w32(0x0609433C,n);w32(0x0609EFE0,1)
    stubs([0x060159F4,0x06015B20]);traps([]);call(0x06016F18);call(0x06016DB8)
    return dict(n=n,hi=rd(0x06000000,1<<20),lo=rd(0x00200000,1<<20),event=rd(EV,4096),placed=rd(PL,2048))
def snapshot(ask):
    """the state in memory as a World"""
    t,o,f=rd(TIL,8192),rd(OWN,8192),rd(FLG,8192);w,h=r32(0x06094310),r32(0x060880F0);ptr=lambda a:(r32(a)-UN)//104 if r32(a) else None
    k=r32(0x06094300);attr=rd(ATT,1024)[::4]
    m=M.World([bytearray(rd(UN+104*i,104)) for i in range(20)],bytearray(rd(M.SAVE,M.SAVE_END-M.SAVE)),rd(EV,4096),rd(PL,2048),w,h,bytearray(t[::4]),bytearray(t[1::4]),
        bytearray(o[::4]),bytearray(o[1::4]),bytearray(x&15 for x in f[::4]),attr,layout_of(k)[1],ask,layout_of)
    m.trigger=ptr(0x0609FECC);m.cur,m.target=ptr(0x0609CD94),ptr(0x0609CDA0);m.cur_m,m.target_m=r32(0x0609CDA4),r32(0x0609CD9C);m.phase=r8(0x0609F190);m.rng=r16(0x06081158)
    m.view=(r32(0x060864A0),r32(0x06094318));m.first=[tuple(rd(0x0609FB60+4*i,2)) for i in range(20)];m.counter=r32(0x0609FBB8)
    if r32(0x0609FC44)==1:m.hidden=[(r8(0x0609FEC0+i)&253,rd(0x0609FC70+2*i,2)) for i in range(8)]
    m.kept=[(r16(0x0609FE84+8*i),r16(0x0609FE80+8*i)&255,r16(0x0609FE82+8*i)&255) for i in range(r32(0x0609FC60))]
    return m
LAY={}
def layout_of(k):
    n=r32(0x0609C960)
    if (n,k) not in LAY:
        keep=rd(0x060C8000,8192);LAY[n,k]=layout(k);wr(0x060C8000,keep)
    return LAY[n,k]
def differences(m,ask):
    """what the memory holds and the model does not. Not compared: the 'drawn' bit 2 of the members, the direction after a walk"""
    a=snapshot(ask);d=[]
    for i in range(20):
        x,y=a.u[i],bytearray(m.u[i])
        for k in range(8):x[8*k+2]&=253;y[8*k+2]&=253
        if i in m.turned:x[100:102]=y[100:102]
        d+=[('unit',i,z,x[z],y[z]) for z in range(104) if x[z]!=y[z]]
    d+=[('save',hex(M.SAVE+z),a.save[z],m.save[z]) for z in range(len(a.save)) if a.save[z]!=m.save[z]]
    for f in('tile','ter','owner','member','side'):
        p,q=getattr(a,f),getattr(m,f);d+=[(f,z%a.W,z//a.W,p[z],q[z]) for z in range(2048) if p[z]!=q[z]]
    for f in('W','H','cur','target','cur_m','target_m','trigger','hidden','kept','counter'):
        if f=='hidden' and m.hidden:m.hidden=[(x&253,y) for x,y in m.hidden]
        if getattr(a,f)!=getattr(m,f):d.append((f,getattr(a,f),getattr(m,f)))
    e=struct.unpack('>i',rd(0x0609FBB4,4))[0]
    if e!=m.end or e and r32(0x0609EFE4)!=m.next:d.append(('end',e,m.end,r32(0x0609EFE4),m.next))
    return d
def scatter(rng,s,row=None):
    """a random battlefield on the map of scenario s"""
    wr(0x06000000,s['hi']);wr(0x00200000,s['lo']);w,h=r32(0x06094310),r32(0x060880F0);t=rd(TIL,4*w*h)[1::4]
    e=s['event'];recs=lg.placements(s['placed']);rows=ev.conditions(e);want=set(range(1,12))|{r[25] for r in recs}
    for q in rows:want|=set(named(q))
    want=sorted(x for x in want if 0<x<0xF0);own=bytearray(b'\xff'*8192);flg=bytearray(8192)
    boxes=[r[4:8] for q,r,_ in rows if q==3]+[(1,1,w-2,h-2)]*3;taken=set()
    chosen=rng.sample(want,min(len(want),20));need=[x for x in named(row) if x in want] if row else [];chosen=(need+[x for x in chosen if x not in need])[:20];first=rng.random()<.6 and 1 in want
    if first and 1 not in chosen:chosen[-1]=1
    hero=bytearray(rd(0x0609C9F0,760))
    for i in range(19):
        o=40*i;hero[o:o+2]=bytes([0,rng.choice([x for x,_,_ in M.LEVELS['change'][i+1]])]);hero[o+2],hero[o+3],hero[o+4],hero[o+5]=rng.randint(0,99),rng.randint(0,200),rng.randint(10,60),rng.randint(10,60)
        hero[o+6],hero[o+7],hero[o+8],hero[o+9]=rng.randint(0,6),rng.randint(0,5),rng.randint(0,5),rng.randint(0,2);hero[o+10],hero[o+11]=rng.randint(1,10),rng.randint(0,3)
        hero[o+12:o+18]=rng.randbytes(4)+bytes([0,rng.choice([0,0,1])]);hero[o+31],hero[o+32]=rng.choice([0,12,14,rng.randint(1,30)]),rng.randint(0,36);struct.pack_into('>H',hero,o+38,rng.choice([0,3,255]))
    wr(0x0609C9F0,hero)
    for i in range(20):
        u=bytearray(104);u[70]=i
        for k in range(8):u[8*k:8*k+4]=b'\xff\xff\0\x0a'
        if i<len(chosen):
            n=chosen[i];r=next((r for r in recs if r[25]==n),None);u[71]=n
            cl=(r[26]<<8|r[27]) if r else hero[40*n-40]<<8|hero[40*n-39] if n<20 else rng.choice(OK)
            if rng.random()<.04:cl=0x5D
            x1,y1,x2,y2=rng.choice(boxes);x,y=rng.randint(x1,max(x1,x2)),rng.randint(y1,max(y1,y2));there=rng.random()<.8
            for k in range(8):
                if k and rng.random()<.4:continue
                c=cl if not k else rng.choice(SOL) if rng.random()<.95 else 0x8F
                near=[(a,b) for a in range(max(1,x-3),min(w-1,x+4)) for b in range(max(1,y-3),min(h-1,y+4)) if (a,b) not in taken and (k or abs(a-x)+abs(b-y)<2)]
                if not near and k:continue
                p=(x,y) if not k and((x,y) in near or not near) else rng.choice(near);dead=rng.random()<(.12 if not k else .15);u[8*k:8*k+6]=bytes([c>>8,c&255,rng.choice([0,0,1,8,16])|(128 if dead else 0),rng.choice([0,10,10,rng.randint(1,10)]),*p])
                if k==0:gone=dead
                if there and not gone and not dead:taken.add(p);z=4*(p[1]*w+p[0]);own[z],own[z+1]=i,k
            u[77]=rng.choice([1,1,3,4,4,8]) if n<20 or rng.random()<.2 else r[11] if r and r[11] else 4
            u[68:70]=bytes([rng.choice([0,0,1,2,4,8,0x10]),(0 if there else 128)|rng.choice([0]*6+[4,8,0x10,0x20])]);u[94]=rng.choice([0]*6+[1,4,8,3]);u[72],u[73]=rng.choice([0,11,12,14,14,rng.randint(1,36)]),rng.choice([0,rng.randint(1,36)])
            u[74],u[75]=rng.choice([0,20,50]),rng.randint(0,3);u[76]=rng.choice([0,1,2,8,0x10,0x20]);u[78],u[81],u[82]=rng.choice(chosen),rng.choice(chosen),rng.randint(0,3)
            u[83],u[84],u[85],u[87]=rng.randint(10,99),rng.randint(10,99),rng.randint(3,9),rng.randint(0,99);u[86]=rng.randint(0,u[87]);u[88],u[89],u[90]=rng.randint(0,99),rng.randint(1,9),rng.randint(0,255)
            u[64:68]=rng.randbytes(4);u[91],u[92],u[93]=rng.randint(0,5),rng.randint(0,9),rng.randint(0,9);u[96],u[97]=0,rng.choice([0,0,3,255]);u[100]=rng.choice([0x10,0x20,0x40,0x80])
        wr(UN+104*i,u)
    U_=[rd(UN+104*i,104) for i in range(20)]
    for z in range(w*h):
        if own[4*z]!=255:flg[4*z]=U_[own[4*z]][77]
    wr(OWN,own);wr(FLG,flg)
    wr(0x0609C9D0,bytes(rng.choice([0,0,rng.randrange(256)]) for _ in range(30)));wr(0x0609C988,rng.randbytes(18))
    turns=[ev.u16(r,2) for q,r,_ in rows if q==4]+[r[2] for q,r,_ in rows if q==0];w32(0x0609C968,rng.choice([rng.randint(1,30)]+[x for x in turns if x]))
    wr(0x0609F190,bytes([rng.choice([1,4])]));n=len(chosen);w32(0x0609CD94,UN+104*rng.randrange(n));w32(0x0609CDA0,UN+104*rng.randrange(n))
    for a in(0x0609CDA4,0x0609CD9C):w32(a,rng.choice([0,0,rng.randrange(8)]))
    fill=rng.choice([5,20,38,40]);bag=b''.join(bytes([rng.choice([8,9,13,14,35,rng.randint(1,36)]),rng.choice([255,255,*chosen]),0,0]) if q<fill else b'\0\xff\0\0' for q in range(40));wr(0x0609CCE8,bag)
    wr(0x0609C9CC,struct.pack('>HH',rng.choice([5,65530,rng.randrange(65536)]),rng.randrange(65536)));wr(0x06081158,rng.randbytes(2));w32(0x060864A0,rng.randint(0,max(0,w-11)));w32(0x06094318,rng.randint(0,max(0,h-9)))
    w32(0x0609FECC,rng.choice([0,UN+104*rng.randrange(n)]));w32(0x0609FC44,0);w32(0x0609FBB4,0);w32(0x0609FBB8,rng.randrange(3));w32(0x0609FC60,rng.randrange(4));w32(0x06099750,0);w32(0x0609C970,rng.randrange(2));wr(0x0609FC4C,b'\0')
    for i in range(4):wr(0x0609FE80+8*i,struct.pack('>HHH',rng.randint(1,w-2),rng.randint(1,h-2),rng.choice(chosen)))
    for i in range(20):wr(0x0609FB60+4*i,bytes([rng.randint(1,w-2),rng.randint(1,h-2)]))
    if row:aim(rng,row,w,own)
    return chosen
def named(row):
    q,r,_=row;return {0:r[1:2],1:r[1:2]+r[3:4],2:r[2:3]+r[4:5] if r[1]==255 else r[2:],3:r[1:3] if r[1]<0xF0 else b''}.get(q,b'')
def aim(rng,row,w,own):
    """changes the field so that one condition is likely to come true"""
    q,r,_=row;find=lambda n:next((i for i in range(20) if r8(UN+104*i+71)==n),None);f=0x0609C9D0+(r[0]>>3);wr(f,bytes([r8(f)&~(1<<(r[0]&7))]))
    def there(i,x=None,y=None):
        a=UN+104*i;wr(a+69,bytes([r8(a+69)&127]));wr(a+2,bytes([r8(a+2)&127]))
        if x is not None:wr(a+4,bytes([x,y]));z=4*(y*w+x);wr(OWN+z,bytes([i,0]));wr(FLG+z,bytes([r8(a+77)]))
    if q==0 and r[1]!=255 and find(r[1]) is not None:
        w32(0x0609CD94,UN+104*find(r[1]))
        if r[2]:w32(0x0609C968,r[2])
    elif q==1 or q==2 and r[1]==255:
        for n,mode,a in((r[1],r[2],0x0609CD94),(r[3],r[4],0x0609CDA0)) if q==1 else((r[2],r[3],0x0609CD94),(r[4],r[5],0x0609CDA0)):
            if n!=255 and mode!=255 and find(n) is not None:w32(a,UN+104*find(n))
    elif q==2:
        for n in r[2:]:
            i=find(n)
            if n and i is not None:
                there(i);wr(UN+104*i+3,b'\0')
                if rng.random()<.3:wr(UN+104*i+2,b'\x80')
    elif q==3:
        x,y=rng.randint(r[4],max(r[4],r[6])),rng.randint(r[5],max(r[5],r[7]));i=find(r[1]) if r[1]<0xF0 else rng.randrange(6)
        if i is None:return
        if r[1]>=0xF0:wr(UN+104*i+77,bytes([1 if r[1]<0xF2 else rng.choice([4,8])]));wr(UN+104*i+3,b'\5')
        if r[1]<0xF0 and r[2]:
            j=find(r[2])
            if j is not None:there(j);x,y=rd(UN+104*j+4,2);x=min(w-2,x+rng.randint(0,r[3]))
        there(i,x,y)
    elif q==4:
        wr(0x0609F190,r[1:2])
        if ev.u16(r,2):w32(0x0609C968,ev.u16(r,2))
def both(m,f,model,ask,log=None):
    """runs the original f and the model; returns the differences"""
    try:run(*f,handler=handler(ask,fired=log),steps=20000000);left=False
    except Stop:left=True
    except RuntimeError as x:return ['endless' if 'bad 00000001' in str(x) else str(x)]
    try:model();quit=False
    except M.End:quit=True
    except M.Undefined as x:return [f'undefined: {x}']
    except(IndexError,ValueError,TypeError) as x:
        t=x.__traceback__
        while t.tb_next:t=t.tb_next
        return [(repr(x),t.tb_lineno,hex(m.e[m.pc]) if hasattr(m,'pc') else 0)]
    return ([] if left==quit else [('stopped',left,quit)])+([('answers left',ask.log)] if ask.log else [])+differences(m,ask)
class Tally:
    def __init__(s):s.n=collections.Counter();s.bad=collections.Counter()
    def add(s,name,d,info=None):
        if d==['endless'] or d and str(d[0]).startswith('undefined'):s.n[f'{name}: {d[0]}']+=1;return
        s.n[name]+=1
        if d:
            s.bad[name]+=1
            if s.bad[name]<3:print('DIFFERENT',name,info,d[:6],len(d))
def made_up(rng,ids,w,h,turn):
    """an event section with random conditions, aimed at the units on the field"""
    n=[0];who=lambda:rng.choice([x for x in ids if x]+[0xEE,255]);f=lambda:rng.randrange(240)
    def end():n[0]+=1;return struct.pack('<H',3000+2*n[0])
    def box():a,b=rng.randrange(w),rng.randrange(h);return bytes([a,b,rng.randint(a,w-1),rng.randint(b,h-1)])
    mode=lambda:rng.choice([0,0,255,5]);out=b'';at=[]
    for t in range(5):
        at.append(12+len(out))
        for _ in range(rng.randint(0,10)):
            if t==0:r=bytes([f(),who(),rng.choice([0,turn&255,3]),0])
            elif t==1:r=bytes([f(),who(),mode(),who(),mode(),0])
            elif t==2:
                q=rng.choice([255,1,1,2,3]);r=bytes([f(),255,rng.choice([who(),0xEF]),mode(),rng.choice([who(),0xEF]),mode()]) if q==255 else bytes([f(),q,*(rng.choice([0,who(),who()]) for _ in range(q))])
            elif t==3:r=bytes([f(),rng.choice([0xF0,0xF1,0xF2,0xF3,who(),who(),who()]),rng.choice([0,who()]),rng.randint(0,12)])+box()
            else:r=bytes([f(),rng.choice([1,4])])+struct.pack('<H',rng.choice([0,turn,turn+1]))
            out+=r+end()
        out+=b'\xff'
    return struct.pack('<6H',*at,3990)+out+b'\xff'*(3978-len(out))+struct.pack('<H',3998)+b'\xff'*104
def command(rng,ids,s,op):
    """random arguments for one command; the places it may jump to add different amounts of money"""
    w,h=r32(0x06094310),r32(0x060880F0);some=lambda:rng.choice([*ids]*2+[0xEE]);one=lambda:rng.choice([*ids]*2+[0xEE,0x79,0xF3]);trig=lambda:rng.choice([*ids]*2+[0x79]);b=lambda:rng.randrange(256)
    xy=lambda:[rng.randint(1,w-2),rng.randint(1,h-2)];xo=lambda:rng.choice([xy(),xy(),[255,255]]);field=lambda:rng.choice([3,56,72,73,74,75,76,78,79,80,81,82,83,84,86,87,88,89,100]);J=[28,12];K=[44,12]
    wr(EV+3100,bytes([0x4E,1,0,0x18 if op==0x17 else 0xFF]));wr(EV+3116,b'\x4E\x05\0\xFF');rec=[r[25] for r in lg.placements(s['placed'])]
    def box():a,c=xy();return [a,c,rng.randint(a,w-1),rng.randint(c,h-1)]
    talk=lambda:[trig(),rng.choice([0xF4,0xF5,0xF6,0xF7,some()]),b(),rng.randrange(2),1]
    if op==0x1F:
        for _ in range(60):x,y=xy();wr(TIL+4*(y*w+x),b'\xff')
    if op==0x14:q=rng.randrange(40);wr(0x0609CCE8+4*q,bytes([14,rng.choice([255,*ids])]))
    a={0x00:lambda:[rng.choice([254,255,253,some()]),*xy()],0x02:talk,0x03:lambda:[rng.randint(1,36)],0x04:lambda:[some(),*J],0x05:lambda:[some(),*J],0x0C:lambda:[rng.randrange(3),b()],0x0D:lambda:[some(),*xo()],
        0x10:lambda:[one(),field(),b()],0x14:lambda:[b()],0x16:lambda:J,0x17:lambda:J,0x1D:lambda:talk()+J,0x1F:box,0x21:lambda:[*xy(),b()],0x22:lambda:[5,1,rng.choice([255,b()])],
        0x24:lambda:[some(),b(),rng.choice([0,0,1])],0x25:lambda:[some(),*xy()],0x26:lambda:[some(),some(),rng.randrange(4),*xy()],0x27:lambda:(lambda n:[rng.randrange(2),n,*(rng.choice([*ids]*9+[0xEE,255]) for _ in range(n)),*J])(rng.randint(0,4)),
        0x29:lambda:[rng.randrange(2),*J],0x2A:lambda:[rng.choice([14,12,b()]),rng.choice([1,4]),*rng.choice([box(),[0,0,w,h]]),*J],0x2B:lambda:[rng.randrange(2),some(),*J],0x2C:lambda:[rng.choice([*ids]*2+[0x4E]),78,b(),*J],0x2E:lambda:[some(),rng.choice(rec or [1])],
        0x34:lambda:[some()],0x36:lambda:[some(),*xy()],0x37:lambda:[some(),rng.randrange(2)],0x3A:lambda:[some(),rng.choice([0,0,1,3,4])],0x3E:lambda:[some(),rng.choice([0xF4,0xF5,0xF6,0xF7,some()])],0x3F:lambda:[some(),*xo()],
        0x40:lambda:[rng.choice([70,74,83,84,85,86]),b()],0x43:lambda:talk()+[2,3]+J+K,0x47:lambda:list(rng.choice(changes(s) or [(1,0)])),0x49:lambda:[rng.randrange(40),b()],0x4A:lambda:[rng.randrange(40),b()],0x4B:lambda:[rng.randint(0x77,0xF0)],0x4C:lambda:[rng.randrange(32)],
        0x53:lambda:[some(),*xy()],0x51:lambda:rng.sample(ids,2)}
    if op in(0x06,0x07,0x09,0x0A,0x19,0x1A):v=[rng.randrange(3) if op>0x10 else rng.randrange(144),*J]
    elif op in(0x08,0x0B):v=[rng.randrange(3),rng.randrange(144)]
    elif op in(0x11,0x12):v=[one(),b()]
    elif op in(0x44,0x54):v=[some(),some()]
    elif op in(0x0E,0x1E,0x45):v=[some()]
    elif op==0x20:v=rng.sample(range(240),4)
    elif op in a:v=a[op]()
    else:v=[b() for _ in range(ev.LENGTH[op]-1)]
    return bytes([op,*v])
def changes(s):
    return sorted({(c[1],c[2]) for c in ev.disassemble(s['event']).values() if c[0]==0x47})
if __name__=='__main__':
    seed,seconds=int(sys.argv[1]),float(sys.argv[2]);rng=random.Random(seed);t0=time.time()
    nums=[int(x) for x in sys.argv[3:] if x!='-v'] or [*range(1,99),*range(102,107)];S={};lineup={};OPEN=0x80
    get=lambda n:S.get(n) or S.setdefault(n,loader(n));T=Tally();hit={};seen={}
    BITS={0:1,1:2,2:4,3:8,4:0x10};turn=collections.Counter()
    k=c=0;OPS=[x for x in ev.LENGTH if x not in(0x18,0x0F,0x55)]+[0x27]
    while time.time()-t0<seconds:
        n=nums[k%len(nums)];k+=1;s=get(n);ask=Ask(rng)
        # 1, 2: conditions only: every script is replaced by nothing, its address and the unit that set it off are noted
        for real in(1,1,0):
            rows=ev.conditions(s['event']);row=rows[turn[n,0]%len(rows)] if real and rows else None;turn[n,0]+=1;scatter(rng,s,row)
            if not real:wr(EV,made_up(rng,[r8(UN+104*i+71) for i in range(20)],r32(0x06094310),r32(0x060880F0),r32(0x0609C968)))
            for a in(0x0609FC48,0x0609FBB0):w32(a,0)
            m=snapshot(ask);log=[];bits=rng.choice([1,2,4,8,0x10,0x20,0x40,0x7F,rng.randrange(1,128)])|(BITS[row[0]] if row else 0);wr(0x0609FC4C,bytes([bits]))
            traps([SCRIPT,WAIT,DISCARD,MOVE_CURSOR,SCENE]);mine=[];m.run=lambda p:mine.append((p,0 if m.trigger is None else UN+104*m.trigger))
            d=both(m,(0x060244CC,),lambda:m.check(bits),ask,log)
            if log!=mine:d=[('scripts',log,mine)]+d
            T.add('tables of the scenarios' if real else 'made-up tables',d,(n,hex(bits)))
            if real:
                for f in m.fired:hit.setdefault(n,set()).add(f)
            else:T.n['made-up conditions that came true']+=len(mine)
        # 3: one command
        traps([WAIT,FIGHT,YESNO,THREE,DISCARD,CLASS,MOVE_CURSOR,SCENE])
        for _ in range(4):
            ids=scatter(rng,s);op=OPS[c%len(OPS)];c+=1
            if op==0x2F and(r32(0x06094310)<33 or r32(0x060880F0)<22):op=0x2D
            code=command(rng,ids,s,op);wr(EV+3000,code+b'\xff'*8);start=rng.random()<.3;wr(0x0609FC4C,bytes([128 if start else 0]))
            w32(0x0609FC48,0);m=snapshot(ask);m.start=start;ask.log=[];p=3000;d=both(m,(SCRIPT,EV+3000),lambda:m.run(3000),ask)
            T.add(f'command {op:02X}',d,(n,code.hex(' ')))
        # 4: the real scripts
        for _ in range(3):
            rows=ev.conditions(s['event']);p=turn[n,1]%(len(rows)+4);turn[n,1]+=1;row=rows[p] if p<len(rows) else None;scatter(rng,s,row);bits=BITS[row[0]] if row else 0x80;ask.log=[]
            if row and rng.random()<.6:wr(0x0609C9D0,bytes(30));wr(0x0609C988,bytes(rng.choice([0,255]) for _ in range(18)))
            w32(0x0609FC60,0);wr(0x0609FC4C,bytes([bits]));m=snapshot(ask);d=both(m,(0x060244CC,),lambda:m.check(bits),ask)
            T.add('whole scripts',d,(n,hex(bits),m.fired));seen.setdefault(n,set()).update(m.seen)
        # 5: the opening script on the real line-up, then the events of the first turns
        if turn[n,2]<3:
            turn[n,2]+=1;wr(0x06000000,s['hi']);wr(0x00200000,s['lo']);wr(M.SAVE+0x28,bytes(18));wr(M.SAVE+0x70,bytes(30));wr(0x06081158,rng.randbytes(2));traps([]);call(0x0601C8D8)
            if n<99:call(0x0601FD2C)
            call(0x0601B5F8);traps([WAIT,FIGHT,YESNO,THREE,DISCARD,CLASS,MOVE_CURSOR,SCENE]);wr(0x0609FC4C,b'\x80');w32(0x0609C968,1);wr(0x0609F190,b'\1')
            for a in(0x0609FC60,0x0609FC44,0x0609FBB4,0x0609FECC,0x0609C970):w32(a,0)
            ask.log=[];m=snapshot(ask);d=both(m,(0x060244CC,),lambda:m.check(OPEN),ask);T.add('real openings',d,n);lineup[n]=sum(m.on_map(i) for i in range(20))
            for t in range(1,31):
                for side in(1,4):
                    if d or m.end or n>98:break
                    for bit in(0x10,0x20):
                        if not d and not m.end:
                            w32(0x0609C968,t);wr(0x0609F190,bytes([side]));wr(0x0609FC4C,bytes([bit]));m.put(M.TURN,t,4);m.phase=side;d=both(m,(0x060244CC,),lambda:m.check(bit),ask);T.add('turns after it',d,(n,t,side,bit))
            seen.setdefault(n,set()).update(m.seen)
    if '-v' in sys.argv:print('never true',{n:[x for x in ev.conditions(S[n]['event']) if (x[0],x[1][0]) not in hit.get(n,())] for n in S})
    rows=sum(len(ev.conditions(S[n]['event'])) for n in S);cmds=sum(len(ev.disassemble(S[n]['event'])) for n in S)
    for name in sorted(T.n):print(f'{name}: {T.n[name]}'+('' if 'came true' in name or 'undef' in name or 'endless' in name else f' different {T.bad[name]}'))
    print(f'scenarios {len(S)}, conditions that came true {sum(map(len,hit.values()))} of {rows}, commands of the real scripts run {sum(map(len,seen.values()))} of {cmds}')
