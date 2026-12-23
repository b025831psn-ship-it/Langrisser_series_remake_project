"""Compare recorded computer turns (one JSON per turn) with ai_model.py. LANG_FILES = extracted disc files."""
import json,sys
import ai_model as ai
W,H,t,E=json.load(open(sys.argv[1]));t=bytes.fromhex(t);v='-v' in sys.argv
B=[i for i,e in enumerate(E) if e['k']=='order7' or e['k']=='start'];tot=eq=0
fol=lambda e:(lambda r:r[104*e['me']+76]&8 and any(r[104*u+71]==r[104*e['me']+81] and not r[104*u+2]&128 and r[104*u]!=255 for u in range(20)))(bytes.fromhex(e['raw']))
B=[i for i in B if E[i]['k']=='start' or not fol(E[i])]
for n,i in enumerate(B[1:],1):
    j=B[n+1] if n+1<len(B) else len(E);me=E[i]['me'];mv=[];p=bytes.fromhex(E[i]['raw'])
    for e in E[i+1:j]:
        r=bytes.fromhex(e['raw'])
        for u in range(20):
            for k in range(8):
                a,b=p[104*u+8*k:104*u+8*k+6],r[104*u+8*k:104*u+8*k+6]
                if a[4:6]!=b[4:6] and a[4]!=255:mv.append(('move',u,k,(b[4],b[5])))
                if b[3]<a[3]:mv.append(('hp',u,k,a[3],b[3]))
        if e['k']=='order2':
            ab=bytes.fromhex(e['ab']);o=bytes.fromhex(e['ord']);mv.append(('attack at',o[8],o[10],'on',o[12],o[14],'dmg',ab[35],ab[64+35] if len(ab)>99 else '?'))
        p=r
    G=ai.Game(bytes.fromhex(E[i]['raw']),W,H,t)
    r=bytes.fromhex(E[j-1]['raw']);G.real={(u,k):r[104*u+8*k+3] for u in range(20) for k in range(8)}
    q=bytes.fromhex(E[j-1]['raw']);aibits=1
    for u in G.u:
        if q[104*u.i+76]!=u.ai:print('  event changed ai of',u.i,hex(u.ai),hex(q[104*u.i+76]))
    G.light=True;G.late={u:q[104*u+76] for u in range(20)}
    G.rest=any(e['k']=='order4' and e['me']==me for e in E[i:j])
    try:G.act(G.u[me])
    except Exception as x:G.log.append(repr(x))
    a=[x for x in mv if x[0]=='move'];b=[x for x in G.log if x[0]=='move'];magic=any(e['k']=='order3' for e in E[i:j]);same='magic' if magic else a==b;tot+=1;eq+=bool(same)
    if not same or v:print('unit',me,'OK' if same else 'DIFF','\n   game',mv,'\n   ours',G.log)
print('decisions equal',eq,'of',tot)
