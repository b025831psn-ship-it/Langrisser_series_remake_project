"""Level-up (0x06042304) and class change (0x06041E38) of Langrisser II, as a model on raw bytes.
u: unit record (104 bytes). h: the hero's own record (40 bytes from 0x0609C9C8 + 40 x hero number), only for heroes 1-19.
T: dict with cls (28-byte class rows), growth, spell_level, change (pointer lists per hero), hero (A, D, MV corrections)."""
def s8(v):return (v&255)-256 if v&128 else v&255
def level_up(u,h,T,choose,limit=20,bag=None):
    """All pending level-ups. choose(a,b) returns the class picked at level 10. Returns the number of steps."""
    n=0
    while n<limit:
        if u[2]&128 or u[0]==255:break
        if u[89]==10:
            if not class_change(u,h,T,choose,bag):break
            n+=1;continue
        c=T['cls'][u[0]<<8|u[1]];need=c[16]*8
        if need>u[90]:break
        u[90]-=need;u[89]+=1;lv=u[89]
        for at,row in((83,c[4]),(84,c[5])):u[at]=min(99,s8(u[at])+T['growth'][row*10+lv])
        g=T['growth'][c[10]*10+lv];old=s8(u[87])
        if u[71]<=19:
            new=min(99,s8(h[2])+g);g=new-s8(h[2]);h[2]=new;top=min(99,old+g)
        else:top=min(99,old+g);g=top-old
        if u[72]==12:u[87]=(old+2*(top-old))&255;g*=2
        else:u[87]=top
        u[86]=(u[86]+g)&255
        m=int.from_bytes(u[64:68],'big')
        for s in c[24:28]:
            if s!=255 and lv>=T['spell_level'][s]:m|=T['spell_bit'][s]
        u[64:68]=m.to_bytes(4,'big');n+=1
    return n
def class_change(u,h,T,choose,bag=None):
    if u[69]&32 or u[71]>19 or not((15 if u[94] else u[77])&1):return False
    row=T['change'][u[71]];cl=u[1]
    if u[73]==35:
        u[73]=0;cl=row[0][0]
        if bag is not None:
            for i in range(40):
                if bag[4*i+1]==u[71] and bag[4*i]==35:bag[4*i:4*i+2]=b'\0\xff';break
    for a,x,y in row:
        if a==cl:break
    else:return False
    new=choose(x,y);c=T['cls'][new];u[0],u[1]=0,new
    u[89],u[85],u[91],u[92],u[93],u[74]=1,c[6],c[7],c[8],c[9],c[11]
    h[6]=max(0,s8(h[6])+s8(c[12]))&255
    e=T['hero'][u[71]]
    u[92]=(u[92]+h[7]+e[0])&255;u[93]=(u[93]+h[8]+e[1])&255;u[85]=(u[85]+e[2])&255
    for i in range(3):
        s=c[18+2*i]<<8|c[19+2*i]
        if s:h[20+(s-119)//8]|=T['spell_bit'][(s-119)%8]&255
    return True
