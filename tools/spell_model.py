"""Effect of one spell on one member, written from the code (0x0601911C)."""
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
    h=L//2
    return {0:((L&~1)+T,0),1:(h+T+18,0),2:(h+T+1,int(tb==6 or tc==20)),3:(h+T,0),4:(h+T+6,0),5:(2*(h+T),0),6:(2*(h+T),int(ty==5)),8:(2*(h+T),0)}[sp]
