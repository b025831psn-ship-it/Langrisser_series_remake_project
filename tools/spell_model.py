"""Effect of one spell on one member (0x0601911C), written from the code, on raw unit records (104 bytes)."""
from ai_model import eff,C
def dmg(P,res,corr,add,hp):
    if res>=100:return 0
    return min(hp,max(1,P*(100-res)//100+corr+add))
def resist(eq,base,member,cls,st):
    r=50 if st&4 else 0
    if member==0:r+=eff(eq,8)+base
    else:r+=C[cls][11]+(15 if eq[1]==29 else 0)
    if st&0x1000:r=max(0,r-15)
    return min(100,r)
def power(sp,L,T,ty,tb,tc):
    """tb: terrain of the cell, tc: number of its metatile. Thunder gets +1 on terrain 6 or METATILE 20 (0x06018490),
    not on terrain 20: the original compares the wrong byte of the map cell."""
    h=L//2
    return {0:((L&~1)+T,0),1:(h+T+18,0),2:(h+T+1,int(tb==6 or tc==20)),3:(h+T,0),4:(h+T+6,0),5:(2*(h+T),0),6:(2*(h+T),int(ty==5)),8:(2*(h+T),0)}[sp]
def apply(a,b,k,sp,tile,rand):
    """commander record a casts sp on member k of b (changed in place). T is always the class of a's COMMANDER, also when
    a summoned monster casts. tile: (metatile, terrain) of the target's cell. rand() gives the next 16-bit random number.
    Returns (experience gathered, 1 if the member fell)."""
    cl=b[8*k]<<8|b[8*k+1];ty=C[cl][2];st=b[68]<<8|b[69];rs=resist(b[72:74],b[74],k,cl,st);hp=b[8*k+3];L=a[89];x=8*k+3
    def land():
        if rs>=100:return False
        return rand()%101>=rs-4*(L-b[89])
    def setst(v):v|=b[68]<<8|b[69];b[68],b[69]=v>>8,v&255
    if sp in(0,1,2,3,4,5,6,8):
        if not(sp==8 and ty==5):
            P,c=power(sp,L,C[a[0]<<8|a[1]][3],ty,tile[1],tile[0]);b[x]=hp-dmg(P,rs,c,eff(b[72:74],7) if k==0 else 0,hp)
    elif sp==7:
        if k and ty in(13,14):b[x]=0
    elif sp in(9,11):b[x]=min(10,hp+3)
    elif sp in(10,12):b[x]=10
    elif sp==13:
        if ty!=14 and not b[x-1]&8 and land():b[x-1]|=8
    elif sp==14:
        if k in(0,7) and not b[x-1]&16 and land():b[x-1]|=16
    elif sp in(15,16):
        if not st&0x402:setst(2 if sp==15 else 0x400)
    elif sp in(17,18):
        if not st&0x201:setst(1 if sp==17 else 0x200)
    elif sp==19:
        if not st&8 and land():setst(8)
    elif sp==21:setst(4)
    elif sp==23:setst(0x800)
    elif sp==24:b[x-1]&=254
    elif sp==25:setst(0x1000)
    elif sp==22:
        if ty!=14 and land():charm(a,b)
    fell=int(hp>0 and b[x]==0)
    return C[cl][15] if fell else int(sp in(9,10,11,12) and hp!=10),fell
def charm(a,b):
    """0x06018C48: +94 keeps the side before the charm. A unit not born on side 1 never becomes side 1 but 3"""
    o=b[94] or b[77];n=a[77]
    if o!=1 and n==1:n=3
    b[77]=n;b[94]=0 if o==n else o
