"""Which order of blows explains the recorded fights? Reads the lines of check_fights.py from standard input.
modes: all = both sides use every strike; alt, rand = a fallen soldier strikes no more."""
import os,sys,re,subprocess,random,math,collections
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'verify'))
from check_blow import blow
R=lambda:random.randrange(65536)
def sim(a,b,ha,hb,mode):
    la=int(min(a[0]*a[1]/a[2],a[0])) if a else 0;lb=int(min(b[0]*b[1]/b[2],b[0])) if b else 0
    na,nb=(a[0] if a else 0),(b[0] if b else 0);k=0
    if mode=='all':
        x=y=0
        for _ in range(na):h,la=blow(R,a[1],a[2],la);x+=h
        for _ in range(nb):h,lb=blow(R,b[1],b[2],lb);y+=h
        return max(0,hb-x),max(0,ha-y)
    turns=['a']*na+['b']*nb
    if mode=='alt':turns=[s for i in range(max(na,nb)) for s in(['a'] if i<na else [])+(['b'] if i<nb else [])]
    if mode=='rand':random.shuffle(turns)
    ca,cb=ha,hb;ua=ub=0
    for s in turns:
        # a fallen soldier no longer strikes: strikes still allowed are limited by who is standing
        if s=='a':
            if cb<=0 or ca<=0 or ha-ca+ua>=na and a[0]==ha:continue
            ua+=1;h,la=blow(R,a[1],a[2],la);cb-=h
        else:
            if ca<=0 or cb<=0 or hb-cb+ub>=nb and b[0]==hb:continue
            ub+=1;h,lb=blow(R,b[1],b[2],lb);ca-=h
    return max(0,cb),max(0,ca)
if __name__=='__main__':
    T=collections.Counter();N=2000;sims=collections.defaultdict(lambda:[0.0]*400)
    for l in sys.stdin:
        m=re.search(r"\[(\(.*?\)|None), (\(.*?\)|None)\].*hp (\d+) (\d+) real (-?\d+) (-?\d+)",l)
        if not m:continue
        a,b=eval(m[1]),eval(m[2]);ha,hb,d,c=map(int,m.groups()[2:])
        for mode in('all','alt','rand'):
            S=[sim(a,b,ha,hb,mode) for _ in range(N)];q=collections.Counter(S);L=lambda z:math.log((q[z]+.5)/N);T[mode]+=L((hb-d,ha-c))
            for i in range(400):sims[mode][i]+=L(random.choice(S))
    for k,v in sims.items():print(k,'log likelihood %.1f'%T[k],'share of simulated games as unlikely %.3f'%(sum(x<=T[k] for x in v)/400))
