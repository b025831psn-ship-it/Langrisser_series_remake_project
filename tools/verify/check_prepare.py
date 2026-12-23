"""Fight preparation (0x06021670) against ai_model.prep."""
import random,struct
from sh2 import *
import ai_model as ai
HB,LB=open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read()
UN=0x0609cdb0;W=27
def fresh():load(HB,LB)
fresh();random.seed(1);NC=len(ai.C);ok=[c for c in range(1,NC) if ai.C[c][2]<18 and ai.C[c][4]>0]
n=bad=0
for it in range(20000):
    un=[]
    for i in(0,1):
        b=bytearray(104)
        for k in range(8):struct.pack_into('>HBBBB',b,8*k,random.choice(ok),2,random.randint(1,10),random.randint(1,25),random.randint(1,40))
        b[70]=i;b[71]=1+i;b[72]=random.choice([0,random.randint(1,30)]);b[73]=random.choice([0,random.randint(1,30)])
        struct.pack_into('>H',b,68,random.choice([0,0,1,2,8,0x200,0x400,0x20b]))
        b[83],b[84],b[85],b[89],b[91],b[92],b[93]=random.randint(10,60),random.randint(5,50),5,random.randint(1,10),random.randint(0,9),random.randint(0,12),random.randint(0,12);un.append(b);wr(UN+104*i,b)
    k,j=random.randint(0,7),random.randint(0,7)
    w32(0x609cd94,UN);w32(0x609cda4,k);x,y=un[0][8*k+4],un[0][8*k+5];w32(0x609988c,x);w32(0x6099874,y)
    w32(0x609cda0,UN+104);w32(0x609cd9c,j);x2,y2=un[1][8*j+4],un[1][8*j+5];w32(0x6099890,x2);w32(0x6099990,y2)
    call(0x06021670)
    s=[rd(0x609f1a0,44),rd(0x609f1e0,44)]
    G=ai.Game(bytes(un[0]+un[1])+b''.join(b'\xff\xff'+bytes(102) for _ in range(18)),W,44,bytes(rd(0x609a950,4*W*44)[1::4]))
    a,b=G.prep(G.u[0],k,(x,y)),G.prep(G.u[1],j,(x2,y2))
    def hd(x,y):
        p=max(1,(x['at']+(x['at']+x['A'])*ai.MT[36*x['ty']+2*y['ty']]//100+x['A'])-(y['df']+(y['df']+y['D'])*ai.MT[36*y['ty']+2*x['ty']+1]//100+y['D']))
        return (x['hp'] if x['k'] else x['hp']//2+5,p*(100-y['t'])//10,100-2*(x['lv']-y['lv']))
    gm=[(z[9],struct.unpack_from('>h',z,10)[0],z[12]) for z in s];me=[hd(a,b),hd(b,a)]
    if n==0:print('steps',g('steps').value)
    n+=1
    if gm!=me:
        bad+=1
        if bad<6:print(gm,me,a,b,[hex(G.u[i].st) for i in(0,1)],G.u[0].eq.hex(),G.u[1].eq.hex(),[(z[13],z[14],z[15],z[16],z[17],z[18:22].hex()) for z in s])
print(n,'tested, different',bad)
