"""Records what the original program draws and plays for a spell on the map, picture by picture.

Usage: SH2_RAM=FOLDER python3 spell_show.py FIGHT.DAT OUT.json SPELL CASTER_X,Y TARGET_X,Y [LEVEL [SEED]]
It runs the original's machine code (sh2.c) on a copy of its RAM. Only the hardware is left out: the screen's list of sprites,
sounds, colours and pictures are written down instead. A picture is 1/60 s; wait_frames(n) (0x0601E874) lasts n - 1 of them.
Every picture is {"sprites": [[x, y, width, height, tile, flip, mesh, half, order], ...], "sounds": [...], "tints": {layer: [r, g, b]},
"scroll": [x, y], "turn": n, "shown": bits, "rows": n}, with x and y in dots of the map as it lies while the screen does not shake. scroll
is how far it shakes, turn by how many the colours are turned round, shown which figures of the target's unit are on the map, rows how much
of a summoned figure is seen."""
import json,sys
from sh2 import *

WAIT,PLAY,ADD,TINT=0x601e874,0x6013880,0x60129c4,0x604da74
TURN,PLAY_NOW,COPY=0x60151d8,0x60169d0,0x6014da8            # colours turned round, a sound without play_effect, part of a figure's picture
BEHIND,ALL=4,0xff3c                                         # what a tint is for: the map or the stage's background, everything
UPDATE=0x6031918
STUBS=dict(extra_effect_load=0x6015e84,image_load_vdp1=0x6011840,hide_map_cursor=0x602070c,sound_request_stop=0x6016ab0,
           display_on=0x6014b9c,kill_task=0x601ea44,create_task=0x601e728,prepare_summon_sprite=0x6046b2c,remove_sprite=0x601c5c4,teleport_finish=0x6027dec)
w16=lambda a,v:wr(a,struct.pack('>H',v&0xffff))
s32=lambda a:struct.unpack('>i',rd(a,4))[0]
STATE=['PC','PR','GBR','MACH','MACL','T','S','Q','M','nlog']

class Show:
    def __init__(self,hi,lo,fight):
        load(hi,lo)
        VR=(ctypes.c_uint8*(1<<24)).in_dll(L,'VR');ctypes.memmove(ctypes.addressof(VR)+0xe7c000,fight,len(fight))
        self.tints={ALL:(0,0,0),BEHIND:(0,0,0)};self.turn=self.rows=0;self.pictures=[self.empty()];self.unit=None
        w32(0x609c970,0)                                    # no fight scene before it
        w32(0x60a7154,0);w32(0x6081154,0)
    def empty(self):return dict(sprites=[],sounds=[])
    def handler(self,at):
        R=(U*16).in_dll(L,'R');a=at&0xfffffff;r=[ctypes.c_int32(R[i]).value for i in range(16)];now=self.pictures[-1]
        if a==WAIT:                                         # the number wait_frames draws is left out
            self.wait(r[4]);return
        if a in(PLAY,PLAY_NOW):now['sounds'].append(r[4]);return
        if a==ADD:self.sprite(r[4],r[5]);return
        if a==TINT:self.tints[r[5]&0xffff]=(r[6],r[7],s32(R[15]));return
        if a==TURN:self.turn=r[5];return
        if a==COPY:self.rows=r[6]//3;return
    def wait(self,n):
        saved=[g(k).value for k in STATE],bytes((U*16).in_dll(L,'R'))
        for _ in range(max(1,n-1)):
            w32(0x60a43ec,0);w32(0x060a75a8,0);w32(0x6081150,len(self.pictures)-1)     # the last one counts the pictures
            run(UPDATE,sp=0x6002f00,handler=self.handler)
            self.pictures[-1].update(self.state())
            self.pictures.append(self.empty())
            if n<=1:break
        for k,v in zip(STATE,saved[0]):g(k).value=v
        ctypes.memmove((U*16).in_dll(L,'R'),saved[1],64)
    def state(self):
        shown=sum(1<<k for k in range(8) if r8(self.unit+8*k+2)&2) if self.unit else 0
        return dict(tints=dict(self.tints),scroll=[s32(0x6095104)-self.start[0],s32(0x60868bc)-self.start[1]],turn=self.turn,rows=self.rows,shown=shown)
    def sprite(self,p,order):
        q=struct.unpack('>4H12h',rd(p,32));ctrl,_,mode,colour=q[:4];src=q[4]&0xffff;size=q[5]&0xffff
        w,h=(size>>8)*8,size&255
        x,y=q[6]+self.scroll[0],q[7]+self.scroll[1]
        tile=(src-0xec00&0xffff)/4
        row=[x,y,w,h,tile,ctrl>>4&3,mode>>8&1,colour>>11&1,order]
        if ctrl&15==2:row+=[q[10]+self.scroll[0]-x,q[11]+self.scroll[1]-y]
        self.pictures[-1]['sprites'].append(row)
    def cast(self,spell,caster,target,level=1,seed=0,view=None):
        """caster and target are cells with units on them; the first one's unit casts"""
        width=s32(0x6094310);cell=lambda c:c[1]*width+c[0]
        w32(0x609cd94,0x609cdb0+104*r8(0x6097150+4*cell(caster)));w32(0x609cda4,r8(0x6097151+4*cell(caster)))
        w32(0x609e7d0,cell(target));self.unit=0x609cdb0+104*r8(0x6097150+4*cell(target));w32(0x609cda0,self.unit)
        left,top=view or (max(0,(caster[0]+target[0])//2-7),max(0,(caster[1]+target[1])//2-4))
        for a,v in((0x60864a0,left),(0x6094318,top),(0x6095104,24*left),(0x60868bc,24*top)):w32(a,v)
        if spell==29:                                       # a unit that appears is not on the map before
            for k in range(8):
                if r16(self.unit+8*k)!=0xffff and not r8(self.unit+8*k+2)&0x80:
                    wr(self.unit+8*k+2,bytes([r8(self.unit+8*k+2)&0xfd]));wr(0x6097150+4*cell((r8(self.unit+8*k+4),r8(self.unit+8*k+5))),b'\xff\xff')
        w32(0x60a7150,spell);w16(0x6081158,seed);self.start=s32(0x6095104),s32(0x60868bc)
        self.scroll=self.start
        stubs(list(STUBS.values()));traps([WAIT,PLAY,ADD,TINT,TURN,PLAY_NOW,COPY])
        run(0x6046cb0,*caster,*target,level,sp=0x6003f00,handler=self.handler)
        still=lambda p:not p['sprites'] and not p['sounds'] and not any(map(any,p.get('tints',{}).values())) and not any(p.get('scroll',[0]))
        while self.pictures and still(self.pictures[-1]):self.pictures.pop()
        return self.pictures

if __name__=='__main__':
    fight,out,spell,caster,target,*more=sys.argv[1:];pair=lambda s:tuple(map(int,s.split(',')))
    s=Show(open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read(),open(fight,'rb').read())
    shown=s.cast(int(spell),pair(caster),pair(target),*map(int,more));json.dump(shown,open(out,'w'))
    print(len(shown),'pictures, at most',max(len(p['sprites']) for p in shown),'sprites; sounds',[(i,p['sounds']) for i,p in enumerate(shown) if p['sounds']])
