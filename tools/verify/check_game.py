"""Whole games of every scenario: the original's own turn loop (0x06020020) against pc/Rules, line by line.

    LANG_GAMES="FOLDER FIRST COUNT [SCENARIO [LAST SCENARIO]]" dotnet test pc/Rules.Tests --filter GamesForTheOriginal   plays games in C#
    check_game.py FOLDER/game*.txt [-v]            gives the same orders to the original and compares
    check_game.py FOLDER/game*.txt -o OUT.json.gz  also keeps what the original did, for WholeGameTests

What runs is the program itself: turn loop, menus' choices, events, the computer's thinking and orders, walks, fights with the
scene on, experience. The scenes of vanishing and appearing (0x06046670 to 0x060466F4) run as well, because they and not the
commands empty and fill the cells. Left out: drawing, sound, reading the disc, and the random number each frame of waiting uses
up outside fights (it depends on how long the player thinks); a fight starts and goes on with the same numbers on both sides.
Needs SH2_RAM (see sh2.py) and LANG_FILES (see lgdata.py)."""
import ctypes,gzip,json,multiprocessing,os,struct,sys
from sh2 import *
import lgdata as lg
VR=(ctypes.c_uint8*(1<<24)).in_dll(L,'VR');ROM=(ctypes.c_uint8*(1<<19)).in_dll(L,'ROM');AT=(ctypes.c_uint8*(1<<20)).in_dll(L,'at')
HB,LB=open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read()
REG=(U*16).in_dll(L,'R');NAMES=('PC','PR','GBR','MACH','MACL','T','S','Q','M');REST=[g(n) for n in NAMES];END=0x0FFFFFF0
HELD,AI_RESULT=0x0602BBFC,0x060A0050;HOLY_ROD=0x060264B4;TELEPORT,PLACE_MENU,CAST_TELEPORT=20,0x06022488,0x060465E4;MOVES_UNITS={0x1B:0x06046670,0x1C:0x0604669C,0x1D:0x060466F4};DEBUG='LANG_DEBUG' in os.environ;MARKS='LANG_MARKS' in os.environ;GROUND='LANG_GROUND' in os.environ;MAP_W,MAP_H=0x06094310,0x060880F0
HIDE_CURSOR,SHOW_CURSOR=0x0602070C,0x06020760
UNITS,SAVE,SAVE_SIZE,EVENTS,TEXT=0x0609CDB0,0x0609C960,0x42C,0xE7F000,0x20299000
SCENARIO,RNG,TURN,PHASE,RESULT,NEXT,START_MODE=0x0609C960,0x06081158,0x0609C968,0x0609FC4C,0x0609FBB4,0x0609EFE4,0x0609EFE0
CUR,MEMBER,TARGET,TARGET_MEMBER=0x0609CD94,0x0609CDA4,0x0609CDA0,0x0609CD9C
PAD,CX,CY,GX,GY,CURSOR_FRAMES,CURSOR_TASK,PAD_HELD=0x060811BC,0x06099A44,0x06099A48,0x0609987C,0x06099868,0x06094328,0x06099880,0x060790F2
WAIT,CREATE,FINISH_TASK,FIGHT,FIGHT_DONE,GO_HOME,AI_TASK=0x0601E874,0x0601E728,0x0601E7F0,0x060381D0,0x06021338,0x06037560,0x06029BD4
SAY,ASK,MOVE_CURSOR,WALK,LEVEL,ITEM,MENU,PAGED,HEAL,SPELL_SCENE,CURSOR_UPDATE=0x0603CFD0,0x0603CFB0,0x0601D90C,0x0601A3A4,0x06042150,0x06027FF4,0x0603EB94,0x0603EE80,0x06022914,0x06046CB0,0x06017928
TURN_BANNER,ENEMY_BANNER,CLASS=0x0603C864,0x0603C9A8,0x06042C64
THREE,DISCARD,DISCARD_LIST,SORT_BAG,LIST_SOURCE,LIST_COUNT=0x0603CFF0,0x0603FC08,0x0603FB6C,0x0603F568,0x060A7090,0x060A708C
OPS=sorted({struct.unpack_from('>I',HB,0x7370C+4*i)[0] for i in range(87)})
# drawing, sound, disc: never run
QUIET=(0x0601D794,0x0601AEE0,0x0601DED0,0x06012D58,0x06012D70,0x06014DDC,0x06014E10,0x06011818,0x060125BC,0x06014BC0,0x06014B9C,0x06017064,0x0601C420,
    0x0601C718,0x0601731C,0x06012F38,0x06017988,0x060134EC,0x06013504,0x06013880,0x060236F8,0x06023758,0x0601FB30,0x0602BD54,0x0602BD88,0x0603E1F4,
    0x0603E7AC,0x0603E26C,0x0603E2E0,0x06015E6C,0x060277A0,0x06043F94,0x06043E2C,0x06017150,0x06016FF0,0x0601D840,0x06011840,0x0601518C,
    0x06016208,0x06017F9C,0x060159F4,0x06015B20,0x060138D0,0x0601FB60,0x0603C728,0x06027F94,0x06011318,0x06038A98,0x06038AF4,0x0603E124,0x0603E18C,
    0x06038D04,0x06015358,0x060154BC,0x0603DBD4,0x0601EA44,0x060397C8,
    0x06011C8C,0x0601CA14,0x0601C154,0x06014EF4,0x06016AB0,0x0601C80C,0x060172EC,0x06011F8C,0x06036F28,0x060134D4,0x06036CE0,0x06015158,0x060373FC,
    0x06037454,0x06015F84,0x06012EE8,0x06012E88,0x06035F44,0x06012010,0x06036A00,0x06036AC4,0x06036BA0,0x060372B0,0x0604D7A0,0x06014C00,
    0x06043EF4,0x06044278,0x06046C10)
IN_FIGHT=(0x06011378,0x0601158C)          # unpacking of pictures; the scenario needs these two before
STOPS=(WAIT,CREATE,FINISH_TASK,FIGHT,FIGHT_DONE,GO_HOME,SAY,ASK,WALK,LEVEL,ITEM,MENU,PAGED,HEAL,SPELL_SCENE,*((HELD,) if DEBUG or MARKS else ()),TURN_BANNER,ENEMY_BANNER,CLASS,THREE,DISCARD,*OPS)
DISC=lg.Game(os.environ['LANG_FILES'],2);SCEN=lg.archive(DISC.file('SCEN.DAT'));FIGHT_DATA=DISC.file('FIGHT.DAT')
half=lambda a:struct.unpack('>h',rd(a,2))[0]
class Finished(Exception):pass
class Stuck(Exception):pass
ENDLESS='a fight without end'                # Fixes 1 and 2: the original hangs here, and pc/Rules stops the fight
class Game:
    def __init__(s,lines):
        s.lines=[];s.orders=[l[2:].split() for l in lines if l.startswith('> ') and not l.startswith('> answer')];s.answers=[int(l.split()[2]) for l in lines if l.startswith('> answer')]
        s.raw=[l for l in lines if l.startswith('> ')];s.start=next(l for l in lines if l.startswith('start ')).split();s.before=next(l for l in lines if l.startswith('before ')).split();s.number=int(s.before[1][:8],16);s.order=None;s.step=None;s.other=None;s.inside=False;s.fight=None;s.idle=s.seen=0
    # ---- running
    def mark(s,l,k):
        for a in l:AT[a&0xFFFFF]=k
    def run(s,f,*a,stack=0x06003F00):
        for i in range(4):REG[4+i]=(a[i] if i<len(a) else 0)&0xFFFFFFFF
        REG[15]=stack;g('PR').value=END;g('PC').value=f;go=0
        while True:
            q=L.walk(U(40000000),go)&0xFFFFFFFF;go=0
            if g('bad').value:raise RuntimeError('bad %08x at %08x'%(g('bad').value,g('badpc').value))
            if not q:
                if s.other:raise RuntimeError('ended inside another task')
                return REG[0]
            r=s.stop(q)
            if r=='go':go=1
            elif r!='switched':REG[0]=(r or 0)&0xFFFFFFFF;g('PC').value=g('PR').value
    def sub(s,f,*a):
        keep=list(REG),[x.value for x in REST];other,s.other=s.other,None;s.run(f,*a,stack=keep[0][15]-64 if keep[0][15] else None);s.other=other
        REG[:]=keep[0]
        for x,v in zip(REST,keep[1]):x.value=v
    def cursor(s):
        """the cursor's own task (0x06017928), until it stands on a cell"""
        t=r32(0x06099CF8);w32(0x06099CF8,r32(CURSOR_TASK))
        for _ in range(40):
            s.sub(CURSOR_UPDATE)
            if not r32(CURSOR_FRAMES):break
        wr(PAD_HELD,b'\0\0');w32(0x06099CF8,t)
    def switch(s):
        """the thinking of a unit is a task of its own: the two take turns whenever one waits"""
        now=list(REG),[x.value for x in REST];REG[:],rest=s.other[0],s.other[1]
        for x,v in zip(REST,rest):x.value=v
        s.other=now;s.inside=not s.inside;w32(0x06099CF8,9 if s.inside else 0)
    # ---- writing down
    def say(s,*w):s.lines.append(' '.join(map(str,w)))
    def debug(s):
        if DEBUG:s.lines.append('# at %08X cursor %d,%d shown %d phase %d hidden %d lit %d chosen %d'%(g('PC').value,r32(CX),r32(CY),r32(0x0609432C),r32(PHASE)>>24,r32(0x0609F1CC),sum(r8(0x06091DB0+4*i)>>6&1 for i in range(2048)),r8(0x0609F20C)))
    def marks(s):
        """a unit of the computer begins: who is where by the tables, the command range that is shown, the marks of the last way"""
        w,h=r32(MAP_W),r32(MAP_H);o=rd(0x06097150,4*w*h);m=rd(0x06091DB0,4*w*h);at=lambda f:(f'{i%w},{i//w}' for i in range(w*h) if f(m[4*i]))
        s.say('marks',(r32(CUR)-UNITS)//104,'cursor',f'{r32(CX)},{r32(CY)}','view',f'{r32(0x060864A0)},{r32(0x06094318)}')
        s.say('sides',*(f'{i%w},{i//w}:{o[4*i]}.{o[4*i+1]}.{m[4*i]&15}' for i in range(w*h) if o[4*i]!=255 or m[4*i]&15))
        s.say('range',*at(lambda b:b&0x40));s.say('ways',*at(lambda b:b&0x20))
    def ground(s):
        if not GROUND:return
        w,h=r32(MAP_W),r32(MAP_H);n=0;t=rd(0x0609A950,4*w*h)
        for i in range(w*h):n=(n*31+t[4*i]*256+t[4*i+1])%1000003
        s.say('ground',w,h,n);o=rd(0x06097150,4*w*h);m=rd(0x06091DB0,4*w*h)
        s.say('cells',*(f'{i%w},{i//w}:{o[4*i]}.{o[4*i+1]}.{m[4*i]&15}' for i in range(w*h) if o[4*i]!=255 or m[4*i]&15))
    def state(s):return f'{rd(UNITS,2080).hex().upper()} {rd(SAVE,SAVE_SIZE).hex().upper()} {r16(RNG):04X}'
    def who(s,u,m):return f'{(r32(u)-UNITS)//104} {r32(m)}'
    def talk(s):
        at=r32(0x060A5484);voices=','.join(str(half(0x060A5530+2*i)) for i in range(6)) if at else '';w32(0x060A5484,0)
        return f'{r32(0x0609FED0)} face {r32(0x0609FEBC)} colour {r32(0x0609FC58)} text {VR[(r32(0x0609FEB0)&0xFFFFFF)+4]} voices {voices}'
    def answer(s):
        n=s.answers.pop(0);s.say(f'> answer {n}');return n
    def scene_begins(s):
        for a,v in zip((0x060A7110,0x060A74F0,0x060A7584,0x060A714C),REG[4:8]):w32(a,v)
        if r32(0x060A7150)==0x1D:w32(0x060A715C,r32(TARGET))
        w32(0x0609F1CC,0);s.sub(HIDE_CURSOR)
    # ---- the player
    def press(s,button,x,y):
        """the cursor goes there as it does by itself: what it passes on the way changes the command range on the screen"""
        w32(GX,x);w32(GY,y);follow=r32(0x06099870);w32(0x06099870,1);s.sub(MOVE_CURSOR);w32(0x06099870,follow)        # command 3D may have fixed the screen: the player's buttons do not care
        wr(PAD,struct.pack('>H',button))
    def sends(s):return s.order is not None and s.order[2:3]==['send']
    def play(s,at):
        """the main task waits at `at`: decide by the place in the program what the player does"""
        if at==0x06020466:                                              # nothing chosen yet
            if not s.orders:raise Finished                              # the player of the record stopped here (turn 40)
            s.ground();s.say('state',s.state())
            s.debug();s.order=s.orders.pop(0);s.say('>',*s.order);s.chosen=False
            if s.order[0]=='end':wr(PAD,b'\x08\0');return
            u=UNITS+104*int(s.order[0])+8*int(s.order[1]);s.press(0x200,r8(u+4),r8(u+5))
        elif at==0x0602096A:s.press(0x200,int(s.order[3]),int(s.order[4]))        # where to go
        elif at==0x06020AF8 and s.order[2]=='attack':                             # whom to attack
            t=UNITS+104*int(s.order[5])+8*int(s.order[6]);s.press(0x200,r8(t+4),r8(t+5))
        elif at in(0x06020AF8,0x06020C26):s.press(0x200,int(s.order[3]),int(s.order[4]))        # stay there
        elif at==0x06021F92:wr(PAD,b'\x02\0')                                     # call the monster
        elif s.sends() and at in(0x06021D4C,0x06021E42):                    # whom to send
            t=UNITS+104*int(s.order[3]);s.press(0x200,r8(t+4),r8(t+5))
        elif s.sends() and PLACE_MENU<=at<PLACE_MENU+0x240:s.press(0x200,int(s.order[4]),int(s.order[5]))
        elif at in(0x06021D4C,0x06021E42):s.press(0x200,int(s.order[4]),int(s.order[5]))        # where to cast, sure
    # ---- what stops
    def stop(s,q):
        arg=lambda n:REG[4+n]
        if q==WAIT:
            pr=g('PR').value
            if arg(0)==0 and r32(RESULT):raise Finished
            w32(0x06099750,0)
            if s.fight and os.environ.get('LANG_DEBUG')=='2':s.lines.append('# rng %04X '%r16(RNG)+rd(0x060A4C70,0x38).hex(' ',4)+' | '+rd(0x060A4C70+0x38*10,0x38).hex(' ',4))
            if s.fight:
                s.steps+=1;wr(RNG,struct.pack('>H',(r16(RNG)+1)*0x3D09&0xFFFF))
                if s.steps>20000:s.lines.append(ENDLESS);raise Stuck
                return
            if not s.inside:s.cursor()
            s.idle=s.idle+1 if len(s.lines)==s.seen else 0;s.seen=len(s.lines)
            if s.idle>3000:raise RuntimeError(f'waits for ever at {pr:08X} other {s.other[1][1] if s.other else 0:08X} cursor {r32(CX)},{r32(CY)} goal {r32(GX)},{r32(GY)} scroll {r32(0x06099A3C)} frames {r32(CURSOR_FRAMES)} task {[r32(0x0609A730+r32(CURSOR_TASK)*0x34+4*i) for i in range(4)]} ')
            if s.other:REG[0]=0;g('PC').value=pr;s.switch();return 'switched'
            s.play(pr);return
        if q==CREATE:
            if arg(0)!=AI_TASK:return 8
            w32(0x0609A730+9*0x34,0)
            s.other=([0]*15+[0x060FF000],[AI_TASK,END]+[0]*7);return 9
        if q==FINISH_TASK:s.switch();s.other=None;return 'switched'
        if q==HEAL:a=arg(0)+8*arg(1)+3;wr(a,bytes([min(10,r8(a)+3)]));return
        if q==FIGHT:
            if r32(0x060A7154):return 1
            s.say('fight',s.who(CUR,MEMBER),s.who(TARGET,TARGET_MEMBER),'hp',*(r8(r32(u)+8*r32(m)+3) for u,m in((CUR,MEMBER),(TARGET,TARGET_MEMBER))),'rng',f'{r16(RNG):04X}')
            s.fight=[g('PR').value,None];s.steps=0;s.mark(IN_FIGHT,2);s.mark([s.fight[0]],1);return 'go'
        if q==GO_HOME:
            if s.fight and arg(0)==0xFFFFFFFF:s.fight[1]=rd(RNG,2)
            return 'go'
        if q==FIGHT_DONE:
            if GROUND:s.say('odds',*(x for a in(0x0609F1A0,0x0609F1E0) for x in(struct.unpack('>h',rd(a+10,2))[0],r8(a+12),r8(a+8))))
            s.say('result hp',*(r8(r32(u)+8*r32(m)+3) for u,m in((CUR,MEMBER),(TARGET,TARGET_MEMBER))),'rng',s.fight[1].hex().upper());return 'go'
        if s.fight and q==s.fight[0]:wr(RNG,s.fight[1]);s.fight=None;s.mark([q],0);s.mark(IN_FIGHT,0);return 'go'
        if q==SPELL_SCENE:
            if r32(0x060A7150)==TELEPORT and s.sends() and g('PR').value>>8==0x06021E:
                s.scene_begins();g('PC').value=CAST_TELEPORT;return 'switched'
            s.scene_begins()
            if r32(0x060A7150) in MOVES_UNITS:s.sub(MOVES_UNITS[r32(0x060A7150)])
            if r32(0x060A7150)<0x1B:s.say('spell',r32(0x060A7150),s.who(CUR,MEMBER),arg(2),arg(3))
            for a,v in((0x0609988C,0),(0x06099874,1),(0x06099890,0),(0x06099990,1)):w32(a,arg(v))
            return
        if q==WALK:
            u,k=(arg(0)-UNITS)//104,arg(1);x,y=arg(2),arg(3);way=[];i=0
            while r16(0x06087EF0+2*i) and i<256:way.append(r16(0x06087EF0+2*i));i+=1
            cells=[(x,y)]
            for d in way[::-1]:x+=(d>>15&1)-(d>>14&1);y+=(d>>13&1)-(d>>12&1);cells.append((x,y))
            s.debug()
            if way:s.say('walk',u,k,*(f'{a},{b}' for a,b in cells))
            return 'go'
        if q==SAY and HOLY_ROD<=g('PR').value<HOLY_ROD+0x264:s.say('holy rod face',r32(0x0609FEBC));return
        if q in(SAY,ASK):
            s.say('say' if q==SAY else 'ask',s.talk())
            if q==ASK:
                l=s.lines.pop();w32(0x0609FEC8,s.answer());s.lines.append(l)
            return
        if q==LEVEL:s.say('level',(arg(0)-UNITS)//104,*(struct.unpack('b',rd(0x060A70F1+i,1))[0] for i in range(3)),','.join(str(x) for x in rd(0x060A70F4,4) if x!=255));s.sub(HIDE_CURSOR);s.sub(SHOW_CURSOR);return
        if q==ITEM:s.say('item',r32(0x0609FC40));s.sub(HIDE_CURSOR);return
        if q==CLASS:
            n=s.answer();a,b,c=rd(0x060A70F0,3);s.say('class',(arg(0)-UNITS)//104,*(x for x in(b,c) if x!=255));wr(0x060A70F0,bytes([n]));return
        if q==THREE:w32(0x0609FEC8,s.answer());s.say('choice');return
        if q==DISCARD:                                                  # as 0x0603FC08 without its windows
            n=s.answer();s.sub(DISCARD_LIST);new=r8(0x0609FC43);places=rd(LIST_SOURCE,r32(LIST_COUNT));s.say('discard',new,*(-1 if x==254 else x for x in places))
            if n:wr(0x0609CCE8+4*places[n],bytes([new,255]))
            s.sub(SORT_BAG,0);return
        if q==TURN_BANNER:s.say('phase 1',r32(TURN));return
        if q==HELD:
            if MARKS and r8(AI_RESULT)==7:s.marks()
            s.debug();return 'go'
        if q==ENEMY_BANNER:s.say('phase 4',r32(TURN));return
        if q in(MENU,PAGED):s.choose(q);return
        if g('PR').value==0x06028118:s.say(f'command {(r32(0x0609FEB0)&0xFFF)-1:04X}')
        return 'go'
    def choose(s,q):
        if s.order[0]=='end':w32(0x060A5584,4);return
        if q==PAGED:
            n=int(s.order[3]) if s.order[2]!='send' else TELEPORT;i=list(rd(0x060A5560,40)).index(n);w32(0x060A5594,i%5);w32(0x060A6EA0,i//5);w32(0x060A5584,i%5);return
        want={'move':0,'attack':0,'cast':2,'send':2,'summon':3,'rest':4}.get(s.order[2]);commands=list(rd(0x060A5450,r32(0x060A53E8)))
        w32(0x060A5584,0xFFFFFFFF if want is None or s.chosen else commands.index(want));s.chosen=True
    # ---- a game
    def play_game(s):
        load(HB,LB);ctypes.memset(VR,0,1<<24);ctypes.memmove(ROM,bytes([6]*32+[0]*(len(ROM)-32)),len(ROM));ctypes.memmove(ctypes.addressof(VR)+0xE7C000,FIGHT_DATA,len(FIGHT_DATA))
        ctypes.memset(AT,0,1<<20);s.mark(QUIET,2);s.mark(STOPS,1);w32(0x06099CF8,0);w32(0x0609F2F0,0);w32(0x0609A940,0)
        s.run(0x0601FC64);wr(SAVE,bytes.fromhex(s.before[1]));wr(RNG,bytes.fromhex(s.before[2]));wr(TEXT,SCEN[s.number-1]);w32(0x0609433C,s.number);w32(RESULT,0)
        s.run(0x06016F18);s.run(0x06016DB8);s.run(0x0601C8D8);s.run(0x060237FC);w32(TURN,0);s.lines+=[' '.join(s.before),'created '+s.state()]
        wr(UNITS,bytes.fromhex(s.start[1]));wr(SAVE,bytes.fromhex(s.start[2]));wr(RNG,bytes.fromhex(s.start[3]));s.lines.append(' '.join(s.start))
        w32(TURN,1);s.run(0x0601B5F8);s.run(0x0601FD2C);wr(PHASE,bytes([r8(PHASE)|0x80]))
        try:s.run(0x060244CC);s.run(0x06020020)
        except Finished:pass
        except Stuck:return s.lines
        s.ground();s.lines.append('state '+s.state());e=struct.unpack('>i',rd(RESULT,4))[0];s.say('end',e,r32(NEXT))
        return s.lines
def compare(name):
    """(name, what the original did, the first line that differs or None)"""
    ours=open(name).read().split('\n')[:-1];game=Game(ours)
    try:lines=game.play_game()
    except Exception as x:lines=game.lines+[f'stopped: {x!r} pc {g("PC").value:08X} pr {g("PR").value:08X}']
    if lines[-1]==ENDLESS:ours=ours[:len(lines)-1]+[ENDLESS]
    at=next((i for i,(a,b) in enumerate(zip(lines,ours)) if not same(a,b)),None if len(lines)==len(ours) else min(len(lines),len(ours)))
    return name,lines,ours,at
def same(a,b):
    if a==b:return True
    return a.split(' ')[0]==b.split(' ')[0] in('created','start','state') and not parts(a,b)
def parts(a,b):
    """which bytes of two states differ. Not compared: whether a figure is drawn (bit 2) and where it looks"""
    a,b=a.split(' '),b.split(' ');d=[]
    x,y=bytes.fromhex(a[1]),bytes.fromhex(b[1])
    for i,(p,q) in enumerate(zip(x,y)):
        u,k=divmod(i,104)
        if k<64 and k%8==2:p,q=p&253,q&253
        if p!=q and k not in(100,101):d.append(('unit',u,k,p,q))
    x,y=bytes.fromhex(a[2]),bytes.fromhex(b[2]);d+=[('save',hex(i),p,q) for i,(p,q) in enumerate(zip(x,y)) if p!=q]
    return d+([('rng',a[3],b[3])] if a[3]!=b[3] else [])
def main():
    a=sys.argv[1:];out=a.pop(a.index('-o')+1) if '-o' in a else None;verbose='-v' in a;names=sorted(x for x in a if x[0]!='-')
    keep={};ends={};bad=0
    with multiprocessing.Pool(maxtasksperchild=1) as pool:
        for name,lines,ours,at in pool.imap(compare,names):
            keep[os.path.basename(name)]=lines;ends[lines[-1]]=ends.get(lines[-1],0)+1
            if at is None:continue
            bad+=1
            if bad>5 and not verbose:continue
            print(name,'line',at+1,'of',len(ours))
            for l in lines[max(0,at-6):at]:print('   both    ',l[:150])
            for who,l in('original',lines),('ours',ours):
                for z in l[at:at+3]:print(f'   {who:9}',z[:150])
            if at<len(lines) and at<len(ours) and lines[at][:5]==ours[at][:5]=='state':print('   ',parts(lines[at],ours[at])[:12])
    print(f'games {len(names)}, different {bad}, ends of the original {ends}')
    if out:
        with gzip.open(out,'wt') as f:json.dump(keep,f)
if __name__=='__main__':main()
