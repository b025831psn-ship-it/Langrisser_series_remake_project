"""Rules of part II around fights and turns, as models on raw bytes: whole spell casts, teleport cells, the end of a fight,
vampires, loot, clear experience, the result screen, the unit menu, orders, shop, hiring, and loading the units of a scenario.

us: list of 20 unit records (bytearrays, 104 bytes). H: hero records, 40 bytes each, hero n at H[40*n] (0x0609C9C8).
bag: 40 x 4 bytes (0x0609CCE8), item number and owner (0xFF none). Addresses in the docstrings are functions of LANG2.BIN."""
from ai_model import C,COST,eff,g
from spell_choice import SP
from summon_model import SUMMON,choices
import spell_model as S
def s8(v):return (v&255)-256 if v&128 else v&255
def u16(b,a):return b[a]<<8|b[a+1]
def put(b,a,v):b[a],b[a+1]=v>>8&255,v&255
def cls(u,k):return u16(u,8*k)
def live(u,k):return cls(u,k)!=0xffff and not u[8*k+2]&128
def onmap(u):return live(u,0) and not u[69]&128
def home(u):
    """the side the unit belongs to: +94 while charmed or a vampire, else +77"""
    return u[94] or u[77]
def captive(us,u):
    """0x0602BB08. +81 is read with a sign: partners from 128 on do not exist"""
    if not u[76]&8 or u[81]>127:return False
    v=next((v for v in us if v[71]==u[81]),None)
    return v is not None and v is not u and onmap(v)

# --- spells
def area(us,i,k,sp,x,y,W,H):
    """[(unit, member)] hit by spell sp of member k of unit i at (x, y), in the order they are handled: from the last map cell
    to the first (0x06017D04, 0x06019214). The radius uses the class of the member that casts."""
    u=us[i];R=SP[4*sp+1];kind=SP[4*sp+3];L=[]
    if R<128:
        R+=s8(u[89])//4+C[cls(u,k)][3];q=lambda a,b:abs(a-x)+abs(b-y)<=R
    else:
        t=next(((v,j) for v in range(20) if onmap(us[v]) for j in range(8) if live(us[v],j) and (us[v][8*j+4],us[v][8*j+5])==(x,y)),None)
        if t is None:return []
        v,j=t
        if bool(us[v][77]&u[77])!=(R in(0x80,0x82)):return []
        if R in(0x80,0x81) and j or R==0x85 and j not in(0,7):return []
        all_=R in(0x82,0x83);q=lambda a,b:True
        L=[(v,m) for m in range(8) if all_ or m==j]
    if not L:L=[(v,m) for v in range(20) for m in range(8)]
    L=[(v,m) for v,m in L if onmap(us[v]) and live(us[v],m) and bool(us[v][77]&u[77])==(kind==0) and not(kind==1 and captive(us,us[v]))]
    L=[(v,m) for v,m in L if 0<us[v][8*m+4]<W-1 and 0<us[v][8*m+5]<H-1 and q(us[v][8*m+4],us[v][8*m+5])]
    return sorted(L,key=lambda t:-(us[t[0]][8*t[1]+5]*W+us[t[0]][8*t[1]+4]))
def smash(tiles,attr,c):
    """0x0601A328: tiles 4 bytes per cell (metatile, terrain), attr 4 bytes per metatile (terrain, metatile when broken)"""
    n=attr[4*tiles[4*c]+1];tiles[4*c]=n;tiles[4*c+1]=attr[4*n]
def quake(tiles,attr,x,y,R,W,H,rand):
    """0x06021CF4, 0x060288A0: n/16+1 random cells of the area break; the same cell may come twice"""
    L=[b*W+a for b in range(1,H-1) for a in range(1,W-1) if abs(a-x)+abs(b-y)<=R]
    for _ in range(len(L)//16+1 if L else 0):smash(tiles,attr,L[rand()%len(L)])
def cast(us,i,k,sp,x,y,tiles,attr,W,H,rand,player,heroes):
    """a whole cast, without events. player: cast from the menu (0x06021CF4); else by the computer (0x060288A0),
    which gives no experience, kill count, loot mark or vampire"""
    u=us[i];T=area(us,i,k,sp,x,y,W,H)
    if sp==4:smash(tiles,attr,y*W+x)
    if sp==8:quake(tiles,attr,x,y,SP[33]+s8(u[89])//4+C[cls(u,k)][3],W,H,rand)
    xp=kills=0
    for v,m in T:
        c=us[v][8*m+5]*W+us[v][8*m+4];e,f=S.apply(u,us[v],m,sp,(tiles[4*c],tiles[4*c+1]),rand)
        xp=min(255,xp+e) if f else xp+e&255;kills+=f
    if sp==7 and not player:
        for v in us:
            for m in range(8):
                if v[8*m+3]==0:v[8*m+2]|=128
    pay(u,k,SP[4*sp+2]);u[8*k+2]|=1
    if player:spell_end(us,u,xp,kills,heroes)
def pay(u,k,mp):
    a=95 if k else 86;u[a]=max(0,s8(u[a])-mp)
def spell_end(us,u,xp,kills,heroes):
    """0x06021B74"""
    u[90]=min(255,u[90]+xp*(2 if u[72]==11 else 1))
    if home(u)&1:
        put(u,96,min(255,u16(u,96)+kills))
        for v in us:
            if onmap(v) and v[3]==0 and not home(v)&1:put(v,96,u[71]+1)
    for v in us:
        if not onmap(v):continue
        if cls(u,0)==0x5d and u[3] and not v[3] and not v[69]&32:bite(v,u,heroes)
        if cls(v,0)==0x5d and not v[3]:lord_falls(us)
def teleport_cells(us,i,v,tiles,W,H):
    """0x060193AC, 0x06022488: cells where unit v can be sent by unit i. Distance to the CASTER at most 16 + equipment effect 6"""
    x,y=us[i][4:6];R=SP[80]+eff(us[i][72:74],6);T=COST[C[cls(v,0)][2]]
    o={(w[8*m+4],w[8*m+5]) for w in us if onmap(w) for m in range(8) if live(w,m)}
    return {(a,b) for b in range(1,H-1) for a in range(1,W-1) if abs(a-x)+abs(b-y)<=R and T[tiles[4*(b*W+a)+1]]>=0 and (a,b) not in o}

def attack_cells(us,i,k,W,H):
    """0x0601A170: empty cells count too; friends and led units (AI bit 0x08 with a living partner) cannot be chosen, by nobody"""
    u=us[i];x,y=u[8*k+4:8*k+6];ty=C[cls(u,k)][2];R=3 if k==0 and u[72]==16 else 6 if k==0 and u[72]==17 else {15:3,16:6}.get(ty,1)
    o={(w[8*m+4],w[8*m+5]):w for w in us if onmap(w) for m in range(8) if live(w,m)}
    q=lambda c:c not in o or not(o[c][77]&u[77] or captive(us,o[c]))
    return {(a,b) for a in range(1,W-1) for b in range(1,H-1) if abs(a-x)+abs(b-y)<=R and q((a,b))}

# --- after a fight
def fight_end(us,a,ka,b,kb,heroes):
    """0x06021338: a attacked b, the new HP are already in the records"""
    for v,k,w in((a,ka,b),(b,kb,a)):
        if v[8*k+3]:continue
        e=C[cls(v,k)][15];w[90]=min(255,w[90]+min(255,e*(2 if w[72]==11 else 1)))
        if not v[69]&32 and not home(v)&1:
            if w[77]&1 and u16(w,96)!=255:put(w,96,u16(w,96)+1&0xffff)
            if k==0:put(v,96,w[71]+1)
    if ka==0 and cls(a,0)==0x5d:
        if a[3]==0:lord_falls(us);return
        if kb==0 and b[3]==0:bite(b,a,heroes)
    if kb==0 and cls(b,0)==0x5d:
        if b[3]==0:lord_falls(us)
        elif ka==0 and a[3]==0:bite(a,b,heroes)
def bite(v,lord,H):
    """0x06021268: a hero 2-19 who falls to a Vampire Lord is saved in his record and marked (status 0x10)"""
    n=v[71]
    if 1<n<20:
        h=40*n;H[h:h+2]=v[0:2];H[h+10],H[h+3],H[h+4],H[h+5]=v[89],v[90],v[83],v[84];H[h+12:h+16]=v[64:68];H[h+31],H[h+32],H[h+11]=v[72],v[73],v[75]
        put(H,h+34,u16(H,h+34)+u16(v,96))
        if u16(H,h+38)==255:put(H,h+38,256)   # the original tests for equal instead of not equal: his falls are not counted
        v[69]|=16
    put(v,96,home(lord))
def lord_falls(us):
    for v in us:
        if v[69]&32:v[3]=0
def clear_fallen(us):
    """0x0601D328. A marked hero rises as a Vampire (class 5) on the side of the lord, for good (status 0x20)"""
    shown=0
    def out(v,k):
        nonlocal shown
        v[8*k+2]|=128
        if shown<32:shown+=1
        else:v[8*k+2]&=0xfd   # from the 33rd on no fading picture, taken off the map at once
    for v in us:
        if not onmap(v):continue
        if v[3]==0 and not v[69]&16:
            for k in range(8):
                if cls(v,k)!=0xffff and not v[8*k+2]&128:out(v,k)
            continue
        if v[3]==0:
            c=C[5];v[69]=v[69]&0xef|32;v[94]=v[94] or v[77];v[3],v[75],v[76]=10,1,0;v[0],v[1]=0,5
            v[85],v[91],v[92],v[93],v[86],v[87],v[74],v[77]=c[6],c[7],c[8]&255,c[9]&255,c[10],c[10],c[11],v[97]
        for k in range(1,8):
            if v[8*k+3]==0 and not v[8*k+2]&128:out(v,k)
def add_item(bag,n):
    """0x06028078 with a free slot; then the bag is sorted"""
    for i in range(40):
        if not bag[4*i]:bag[4*i],bag[4*i+1]=n,255;break
    tidy(bag,255)
def tidy(bag,who):
    """0x0603F568: 40 rounds of swapping neighbours"""
    for _ in range(40):
        for i in range(39):
            a,p,b,q=bag[4*i],bag[4*i+1],bag[4*i+4],bag[4*i+5]
            if p!=who and(a==0 or b and(q==who or b<=a and(a!=b or q!=255 and p<=q))):bag[4*i:4*i+2],bag[4*i+4:4*i+6]=bytes([b,q]),bytes([a,p])
CHAPTER=g.exe_bytes(0x06073033,128)
def loot(us,bag,scenario):
    """0x060243F0. +96 of an enemy is set when he fell to a fight or a player's spell; whether he is dead is not looked at"""
    for v in us:
        if home(v)&1 or not u16(v,96) or CHAPTER[scenario]==21:continue
        for a,keep in((72,(13,14,15,18,19)),(73,(25,))):
            if v[a] and v[a] not in keep:n=v[a];v[a]=0;add_item(bag,n)

# --- end of a scenario
BONUS=g.exe_bytes(0x06073097,128);CLEAR=g.exe_bytes(0x060730FB,128)
def clear_exp(us,scenario):
    """0x0602036C, before the level-ups: every unit on the map with a number below 20 on ANY side, except vampires"""
    for v in us:
        if not v[69]&32 and v[71]<20 and onmap(v):v[90]=min(255,v[90]+s8(CLEAR[scenario]))
def result(us,H,money,scenario):
    """0x0604AC8C. Returns the new money (unit 10P). The original reads money with a sign, so its limit of 65535 never works"""
    money+=BONUS[scenario]
    for v in us:                               # 0x0604A7DC: soldiers brought home
        if cls(v,0)==0xffff or home(v)!=1 or v[2]&128:continue
        h=40*v[71]
        for _ in range(sum(live(v,k) for k in range(1,7))):
            n=u16(H,h+36)+1;s=H[h+33]
            if n>=16:n-=16;s+=s!=8
            put(H,h+36,n);H[h+7]=H[h+7]+s-H[h+33]&255;H[h+33]=s
    for v in us:                               # 0x0604A540: enemies fallen
        if cls(v,0)==0xffff or v[69]&32 or not home(v)&12:continue
        lead=not v[69]&128 and(v[3]==0 or v[2]&128)
        if lead:money+=C[cls(v,0)][14]
        for k in range(1,7):
            if cls(v,k)!=0xffff and(lead or v[8*k+3]==0 and v[8*k+2]&128):money+=C[cls(v,k)][14]
    return money&0xffff

def save_heroes(us,H):
    """0x0601CE20, after the scenario: units with a number below 20 of any side, fallen or not, but not vampires"""
    for v in us:
        if v[69]&32 or cls(v,0)==0xffff or v[71]>19:continue
        h=40*v[71];H[h:h+2]=v[0:2];H[h+10],H[h+3],H[h+4],H[h+5]=v[89],v[90],v[83],v[84];H[h+12:h+16]=v[64:68];H[h+31],H[h+32],H[h+11]=v[72],v[73],v[75]
        n=lambda b,a:u16(b,a)-(b[a]>>7<<16);s=n(H,h+34)+n(v,96);put(H,h+34,s if s<65536 else 65535)
        if (v[2]&128 or v[3]==0) and u16(H,h+38)!=0xffff:put(H,h+38,u16(H,h+38)+1)

# --- whose turn
def movers(us,side):
    """0x060281B4: units moved by the computer in the turn of a side, in order. A charmed unit moves in the turn of its first
    side, a vampire in that of its new one. Led units wait for their leader. Afterwards ALL units are ready again"""
    return [i for i,u in enumerate(us) if onmap(u) and (u[77] if u[69]&32 else home(u))==side and not captive(us,u)]

# --- menus
def menu(u,k):
    """0x06039190: 0 move, 1 attack, 2 magic, 3 summon, 4 treat, 5 order"""
    m=int.from_bytes(u[64:68],'big');L=[]
    if not u[8*k+2]&9:
        L=[0,1]
        if k==0 and m&0x3ffffff or k==7 and cls(u,7) not in(195,197):L.append(2)
        if k==0:L+=[3]*bool(m>>26)+[4]
    return L+[5]*(k==0)
def answer(u,k):
    """0x06039860: what a click opens. menu, ally or enemy (a line of text), idle"""
    if not menu(u,k):return 'idle'
    c,s=u[94],u[77]
    if u[69]&32:return 'ally' if not c and s==3 else 'enemy'
    if c==1:return 'menu' if s==1 else 'ally'
    return 'ally' if s==3 else 'enemy' if s in(4,8) else 'menu'
def spell_list(u,k):
    """0x06039C28"""
    if k==0:return [n for n in range(26) if int.from_bytes(u[64:68],'big')>>n&1]
    return sorted({n for n in C[cls(u,k)][24:28] if n<26})
def castable(u,k,sp):
    """the menu's own test: the mute (0x10) of the COMMANDER also stops his summoned monster"""
    return not u[2]&16 and SP[4*sp+2]<=s8(u[95 if k else 86])
def summon_list(us,u):
    """0x0603A084: None when four 8th places are filled, fallen monsters and the caster's own included"""
    return None if sum(cls(v,7)!=0xffff for v in us)>=4 else choices(u)
def summonable(u,n):return not u[2]&16 and SUMMON[n][1]<=s8(u[86])

# --- shop and hiring
USE=g.exe_bytes(0x06074FEE,36*2);WHO=g.exe_bytes(0x06074D28,18*2);PRICE=g.exe_bytes(0x06075034,36*2)
def can_equip(u,item):
    """0x0603FEAC, 0x0603FF50"""
    n=u[71]
    if item in(8,9) and n in(1,2,3,4,10,13) or item in(18,19) and n==1:return True
    return bool(u16(USE,2*item)&u16(WHO,2*C[cls(u,0)][2]))
def buy(money,bag,item):
    """0x06040C24. money is compared as a signed number. Returns (money, bought)"""
    i=next((i for i in range(40) if not bag[4*i]),None)
    if i is None or money-(money>>15<<16)<u16(PRICE,2*item):return money,False
    bag[4*i]=item;return money-u16(PRICE,2*item)&0xffff,True
def sell(money,bag,item):
    """0x06040ED4: three quarters, rounded down to 10P. The owner byte of the empty slot stays"""
    p=u16(PRICE,2*item)*3>>2;m=money-(money>>15<<16)+p
    i=next((i for i in range(40) if bag[4*i]==item and bag[4*i+1]==255),None)
    if i is not None:bag[4*i]=0
    return m&0xffff if m<0xffff else 0xffff
def hire_limit(h):return min(6,max(3,s8(h[6])))
def hire_list(h):return [119+i for i in range(69) if h[20+i//8]>>i%8&1]
def hire(money,u,c,limit):
    """0x0603B944. Returns (money, hired)"""
    n=next((n for n in range(6) if cls(u,n+1)==0xffff),6)
    if n==limit or money-(money>>15<<16)<C[c][13]:return money,False
    put(u,8*n+8,c);return money-C[c][13]&0xffff,True
def fire(money,u,c):
    """0x0603BA6C: the whole price comes back"""
    n=next((n for n in range(6) if cls(u,n+1)==0xffff),6);put(u,8*n,0xffff);u[8*n+2]&=0xfd;return money+C[c][13]&0xffff

# --- units of a scenario
HERO=g.exe_bytes(0x06070F90,20*4)
def hero_values(u,h,n):
    """what a unit with a number below 20 takes from its record"""
    e=HERO[4*n-4:4*n];u[0:2]=h[0:2];c=C[cls(u,0)]
    u[89],u[90],u[83],u[84]=h[10],h[3],h[4],h[5];u[64:68]=h[12:16];u[72],u[73]=h[31],h[32]
    u[86]=u[87]=min(99,2*s8(h[2]))&255 if h[31]==12 else h[2]
    u[85],u[91],u[92],u[93],u[74]=h[9]+c[6]+e[2]&255,c[7],c[8]+h[7]+e[0]&255,c[9]+h[8]+e[1]&255,c[11]
def load_units(p,H):
    """0x0601C8D8 without setting the troops down. p: section 1 of a scenario"""
    us=[bytearray(104) for _ in range(20)];w=lambda a:p[a]|p[a+1]<<8
    for i,u in enumerate(us):
        u[70]=i
        for k in range(8):put(u,8*k,0xffff);u[8*k+3]=10
    a,s=w(2),w(4);n=p[a]
    for i in range(n):
        u=us[i];q=p[a+1+i];h=H[40*q:40*q+40];u[71],u[77]=q,1;hero_values(u,h,q);u[75]=h[11];u[68:70]=h[16:18];u[98:100]=h[18:20];u[100]=0x40
        if p[s]:u[4],u[5]=p[s+1+2*i],p[s+2+2*i]
    a=w(6)
    for j in range(min(p[a],20-n)):
        r=p[a+1+44*j:a+45+44*j];u=us[n+j];q=u[71]=r[25];u[77],u[88],u[99]=r[11],r[8],r[28];u[68:70]=r[4:6];u[75],u[76],u[78],u[79],u[80],u[81],u[82]=r[9],r[10],*r[12:17];u[4],u[5]=r[23],r[24]
        if r[23]==255:u[2]=128
        if q<20:
            h=H[40*q:40*q+40];hero_values(u,h,q);u[68]|=h[16];u[69]|=h[17]
        else:
            if r[23]==255:u[5]=255
            u[0:2]=r[26:28];u[64:68]=r[0:4];u[72],u[73],u[89],u[90],u[86],u[87],u[83],u[84]=r[6],r[7],*r[17:23];c=C[cls(u,0)]
            u[85],u[91],u[92],u[93],u[74]=c[6],c[7],c[8]&255,c[9]&255,c[11]
            if r[6]==12:u[86]=u[87]=min(99,2*s8(r[20]))&255
        for k in range(6):u[8*k+8:8*k+10]=r[30+2*k:32+2*k]
        u[100]=0x40 if u[77]&1 else 0x80
    return us
