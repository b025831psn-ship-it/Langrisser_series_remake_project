"""Records the scene that the original program shows before a spell (play_fight, 0x060381D0), picture by picture.

Usage: SH2_RAM=FOLDER python3 spell_scene.py FIGHT.DAT OUT.json SPELL [UNIT [SEED]]
Works like spell_show.py. Every picture also has "sol", the record of the caster on the stage, "tints", what is added to red, green
and blue of the layers (4 = behind the figures, 65340 = everything), and "fight", the pieces of the magic arrow's bolts,
"other" where the target stands, if it is on the stage, and "scroll" how far the background is moved."""
from spell_show import *

FIGHT,CASTER,LOAD_GRAPHICS,KILL_TASK,CLEAR=0x60381d0,0x60a4c70,0x6046c10,0x601ea44,0x6031a50
EFFECTS,PIECES=0x60a0130,0x60a4a80
# the screen, the disc and the panel below: display, tiles, portraits, texts, palettes, tasks
HARDWARE=[0x6014bc0,0x6014b9c,0x6014e10,0x6011840,0x601158c,0x6011378,0x6015358,0x60154bc,0x6036ac4,0x6036ba0,0x602bd54,0x602bdbc,0x6036ce0,
    0x6036f28,0x6011f8c,0x6012010,0x6017150,0x601d840,0x601ded0,0x6014ef4,0x6015158,0x601518c,0x60172ec,0x601c80c,0x6015090,0x6035f44,
    0x6016ab0,0x6015e84,0x6017988,0x6017a4c,0x601b4b0,0x601e728]
ZERO=[0x6081154,0x609c950,0x609fc5c,0x609fc4c,0x609c978,0x60a50d4]     # dark screen, demo, dim layer, events, no voices, step

class Scene(Show):
    def wait(self,n):
        saved=[g(k).value for k in STATE],bytes((U*16).in_dll(L,'R'))
        for _ in range(max(1,n-1)):
            if self.task:
                w32(0x60a43ec,0);w32(0x060a75a8,0);run(UPDATE,sp=0x6002f00,handler=self.handler)
            self.note()
        for k,v in zip(STATE,saved[0]):g(k).value=v
        ctypes.memmove((U*16).in_dll(L,'R'),saved[1],64)
    def note(self):
        b=rd(CASTER,56);f=rd(PIECES,40*12);x,y,z=struct.unpack('>3h',b[8:14])
        self.pictures[-1].update(scroll=[s32(0x6095104),s32(0x60868bc)],other=self.other(),sol=dict(hp=b[0],strikes=b[2],kind=b[3],state=b[6],xyz=(x,y,z),mirrored=b[0x33],motion=b[43]),
            tints=dict(self.tints),fight=[struct.unpack('>4h2H',f[12*i:12*i+12])[2:] for i in range(40) if f[12*i]])
        self.pictures.append(self.empty())
    def other(self):
        b=rd(CASTER+10*56,56)
        return dict(xyz=struct.unpack('>3h',b[8:14]),mirrored=b[0x33]) if b[0] else None
    def handler(self,at):
        a=at&0xfffffff;R=(U*16).in_dll(L,'R')
        if a==LOAD_GRAPHICS:self.task=True;wr(EFFECTS,bytes(80*52));return
        if a==KILL_TASK:self.task=False;return
        return super().handler(at)
    def scene(self,spell,unit=0,seed=0,target=None,member=0):
        """The commander of a unit casts; only his own cell and what he is matter, and for the teleport the target's commander, for the summoning the monster."""
        self.tints={ALL:(0,0,0),BEHIND:(0,0,0)};self.task=False;self.scroll=self.start=(0,0)
        u=0x609cdb0+104*unit;x,y=r8(u+4),r8(u+5)
        for a,v in((0x609cd94,u),(0x609cda4,0),(0x609cda0,0x609cdb0+104*target if target is not None else 0),(0x609cd9c,member),(0x609c970,1),(0x60a7154,1),(0x60a7150,spell),(0x60a74f8,spell),
            (0x609988c,x),(0x6099874,y),(0x6099890,x),(0x6099990,y),*((a,0) for a in ZERO)):w32(a,v)
        w16(0x6081158,seed)
        self.pictures=[self.empty()];stubs(HARDWARE);traps([WAIT,PLAY,ADD,TINT,PLAY_NOW,LOAD_GRAPHICS,KILL_TASK])
        run(CLEAR,sp=0x6003f00);run(FIGHT,sp=0x6003f00,handler=self.handler)
        return self.pictures[:-1]
def lit(pictures):
    """Without the pictures in which the screen grows dark or light."""
    dark=[i for i,p in enumerate(pictures) if p['tints'][ALL][0]<0]
    end=next(i for i,j in zip(dark,dark[1:]) if j-i>20)     # dark, light, the scene, dark, light
    return pictures[end+2:dark[dark.index(end)+1]-1]

if __name__=='__main__':
    fight,out,spell,*more=sys.argv[1:]
    s=Scene(open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read(),open(fight,'rb').read())
    shown=lit(s.scene(int(spell),*map(int,more)));json.dump(shown,open(out,'w'))
    print(len(shown),'pictures; sounds',[(i,p['sounds']) for i,p in enumerate(shown) if p['sounds']])
