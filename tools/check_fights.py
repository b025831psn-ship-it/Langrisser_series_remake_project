"""Compare the numbers of recorded fights with the combat formula: check_fights.py RECORDING..."""
import json,struct,sys
import ai_model as ai
ok=n=0;tot=[0,0,0.0,0.0]
for f in sys.argv[1:]:
    W,H,t,E=json.load(open(f));t=bytes.fromhex(t)
    for i,e in enumerate(E):
        if e['k']!='order2':continue
        o=bytes.fromhex(e['ord']);hh=lambda r:[r[104*u+8*k+3] for u in range(20) for k in range(8)]
        r0=hh(bytes.fromhex(e['raw']));ab=bytes.fromhex(e['ab'])
        for h in E[i+1:i+30]:
            if h['k']!='state':break
            ab=bytes.fromhex(h['ab'])
            if hh(bytes.fromhex(h['raw']))!=r0:break
        A=ab[:44];B=ab[64:]
        G=ai.Game(bytes.fromhex(e['raw']),W,H,t);occ=G.occ()
        a=occ.get((o[8],o[10]));b=occ.get((o[12],o[14]))
        if not a or not b:print(f,i,'units not found');continue
        x=G.prep(a[0],a[1],(o[8],o[10]));y=G.prep(b[0],b[1],(o[12],o[14]))
        def hd(x,y):
            p=max(1,(x['at']+(x['at']+x['A'])*ai.MT[36*x['ty']+2*y['ty']]//100+x['A'])-(y['df']+(y['df']+y['D'])*ai.MT[36*y['ty']+2*x['ty']+1]//100+y['D']))
            return (x['hp'] if x['k'] else x['hp']//2+5,p*(100-y['t'])//10,100-2*(x['lv']-y['lv']))
        g=[(s[9],struct.unpack_from('>h',s,10)[0],s[12]) if s[8] else None for s in(A,B)]
        q=[hd(x,y),hd(y,x)];same=all(u is None or u==v for u,v in zip(g,q));n+=1;ok+=same
        hp=lambda r,z:r[104*z[0].i+8*z[1]+3]
        r1=bytes.fromhex(e['raw']);r2=r1
        for h in E[i+1:i+30]:
            if h['k']!='state':break
            r2=bytes.fromhex(h['raw'])
        da,db=hp(r1,a)-hp(r2,a),hp(r1,b)-hp(r2,b)
        ex=[min(z[0]*z[1]/z[2],z[0]) if z else 0 for z in g]
        print(f[3:-5],i,(a[0].i,a[1]),'on',(b[0].i,b[1]),'OK ' if same else 'DIFF',g,q if not same else '','expected %.1f %.1f'%tuple(ex),'hp',x['hp'],y['hp'],'real',db,da)
print('fights with equal numbers',ok,'of',n)
