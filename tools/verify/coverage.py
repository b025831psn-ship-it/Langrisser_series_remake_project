"""Which commands of the scripts no compared game has reached yet, scenario by scenario, as readable text.

    coverage.py GAMES... [-n]     GAMES: game files of GamesForTheOriginal or what check_game.py -o wrote; -n: only the numbers
Needs LANG_FILES (see lgdata.py). The output holds text of the game: never put it into the repository."""
import gzip,json,os,sys
sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import events as ev,lgdata as lg
def games(names):
    for n in names:
        if n.endswith('.gz'):yield from json.load(gzip.open(n,'rt')).values()
        else:yield open(n).read().split('\n')
def main():
    a=sys.argv[1:];short='-n' in a;game=lg.Game(os.environ['LANG_FILES'],2);entries=lg.archive(game.file('SCEN.DAT'));seen={};count={};ends={}
    for lines in games([x for x in a if x[0]!='-']):
        start=next((l for l in lines if l.startswith('start ')),None)
        if not start:continue
        n=int(start.split()[2][:8],16);count[n]=count.get(n,0)+1
        for l in lines:
            if l.startswith('command '):seen.setdefault(n,set()).add(int(l.split()[1],16))
            elif l.startswith('end '):ends.setdefault(n,{}).setdefault(l[4:],0);ends[n][l[4:]]+=1
    for n in sorted(count):
        sc=lg.Scenario(entries[n-1]);e=sc.unpack(0);pr=ev.Printer(game,sc.text());all_=ev.disassemble(e)
        entry={ev.opening(e):['opening']}
        for t,r,to in ev.conditions(e):entry.setdefault(to,[]).append(pr.condition(t,r))
        missing=[p for p in sorted(all_) if all_[p][0]!=ev.END and p not in seen.get(n,())]
        total=sum(c[0]!=ev.END for c in all_.values())
        print(f'== scenario {n}: {count[n]} games, {total-len(missing)} of {total} commands, ends {ends.get(n)}')
        if short:continue
        for p in sorted(all_):
            if p in entry and p in missing:print('  --',' | '.join(entry[p]))
            if p in missing:print(f'     {p:04X}',pr.command(all_[p])[:110])
if __name__=='__main__':main()
