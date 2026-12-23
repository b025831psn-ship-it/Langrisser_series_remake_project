// Minimal SH-2 interpreter: runs functions of the game on a copy of its RAM. Big-endian memory.
#include <stdint.h>
#include <string.h>
typedef uint32_t u32;typedef int32_t s32;typedef uint8_t u8;typedef uint16_t u16;typedef int16_t s16;typedef int8_t s8;
u8 HI[1<<20],LO[1<<20],OTHER[1<<16];
u32 R[16],PC,PR,GBR,MACH,MACL,VBR,T,S,Q,M;u32 bad,badpc,steps;
int nstub,ntrap,trapped;u32 trap[8];int nx;u32 stub[32];int nlog;u32 lg[4096][9];
u8 VR[1<<24];static u32 dvsr,dvdnt,dvdnth,dvdntl;
u8 ROM[1<<19];static u8*P(u32 a){if(a<0x80000)return ROM+a;u32 x=a&0x1fffffff;if(a>=0xffffff00){return OTHER+(a&0xff);}
 if((x&0x0f000000)==0x06000000)return HI+(x&0xfffff);if(x>=0x200000&&x<0x300000)return LO+(x&0xfffff);if((x&0x0f000000)==0x05000000)return VR+(x&0xffffff);if(!bad){bad=a;badpc=PC;}return OTHER+0x8000+(a&0xff);}
static u32 r8(u32 a){return *P(a);}static u32 r16(u32 a){u8*p=P(a);return p[0]<<8|p[1];}static u32 r32(u32 a){u8*p=P(a);return (u32)p[0]<<24|p[1]<<16|p[2]<<8|p[3];}
static void w8(u32 a,u32 v){*P(a)=v;}static void w16(u32 a,u32 v){u8*p=P(a);p[0]=v>>8;p[1]=v;}
static void w32(u32 a,u32 v){u8*p=P(a);p[0]=v>>24;p[1]=v>>16;p[2]=v>>8;p[3]=v;
 if(a==0xffffff04||a==0xffffff14){ if(a==0xffffff04){s32 d=r32(0xffffff00),n=v;s32 q=d?(d==-1?-(u32)n:n/d):0,r=d&&d!=-1?n%d:0;w32(0xffffff14+0x1000-0x1000+0,0);p=P(0xffffff14);p[0]=(u32)q>>24;p[1]=(u32)q>>16;p[2]=(u32)q>>8;p[3]=q;p=P(0xffffff10);p[0]=(u32)r>>24;p[1]=(u32)r>>16;p[2]=(u32)r>>8;p[3]=r;}}}
static void ex(u16 o);
static void ds(void){u32 p=PC;PC+=2;ex(r16(p));}
#define N ((o>>8)&15)
#define K ((o>>4)&15)
#define D8 ((s32)(s8)(o&255))
#define U8 (o&255)
static void jump(u32 t,int call,u32 ret){ds();PC=t;if(call){for(int i=0;i<ntrap;i++)if(trap[i]==(t&0x0fffffff)){trapped=t;PC=ret;PR=ret;return;}for(int i=0;i<nstub;i++)if(stub[i]==(t&0x0fffffff)){if(nlog<4096){lg[nlog][0]=t;for(int j=0;j<8;j++)lg[nlog][1+j]=R[4+j<16?4+j:0];nlog++;}PC=ret;PR=ret;return;}PR=ret;}}
static void ex(u16 o){u32 p=PC-2;u32 t,a;int64_t q;
switch(o>>12){
case 0:switch(o&15){
 case 2:R[N]=K==0?(T|S<<1|M<<9|Q<<8|0xf0):K==1?GBR:VBR;return;
 case 3:if(K==0){t=R[N]+p+4;jump(t,1,p+4);}else if(K==2){t=R[N]+p+4;jump(t,0,0);}return;
 case 4:w8(R[N]+R[0],R[K]);return;case 5:w16(R[N]+R[0],R[K]);return;case 6:w32(R[N]+R[0],R[K]);return;
 case 7:MACL=R[N]*R[K];return;
 case 8:if(o==8)T=0;else if(o==0x18)T=1;else if(o==0x28)MACH=MACL=0;return;
 case 9:if(o==9)return;if(o==0x19){Q=M=T=0;return;}if(K==2){R[N]=T;return;}break;
 case 10:R[N]=K==0?MACH:K==1?MACL:PR;return;
 case 11:if(o==0xb){t=PR;jump(t,0,0);return;}if(o==0x1b||o==0x2b)break;break;
 case 12:R[N]=(s32)(s8)r8(R[K]+R[0]);return;case 13:R[N]=(s32)(s16)r16(R[K]+R[0]);return;case 14:R[N]=r32(R[K]+R[0]);return;
 case 15:q=((int64_t)(s32)MACH<<32)|MACL;q+=(int64_t)(s32)r32(R[N])*(s32)r32(R[K]);R[N]+=4;R[K]+=4;MACH=q>>32;MACL=q;return;
 }break;
case 1:w32(R[N]+(o&15)*4,R[K]);return;
case 2:switch(o&15){case 0:w8(R[N],R[K]);return;case 1:w16(R[N],R[K]);return;case 2:w32(R[N],R[K]);return;
 case 4:t=R[K];R[N]-=1;w8(R[N],t);return;case 5:t=R[K];R[N]-=2;w16(R[N],t);return;case 6:t=R[K];R[N]-=4;w32(R[N],t);return;
 case 7:Q=R[N]>>31;M=R[K]>>31;T=Q^M;return;case 8:T=(R[N]&R[K])==0;return;case 9:R[N]&=R[K];return;case 10:R[N]^=R[K];return;case 11:R[N]|=R[K];return;
 case 12:t=R[N]^R[K];T=!((t>>24)&255)||!((t>>16)&255)||!((t>>8)&255)||!(t&255);return;
 case 13:R[N]=(R[N]>>16)|(R[K]<<16);return;case 14:MACL=(R[N]&0xffff)*(R[K]&0xffff);return;case 15:MACL=(s32)(s16)R[N]*(s32)(s16)R[K];return;}break;
case 3:switch(o&15){case 0:T=R[N]==R[K];return;case 2:T=R[N]>=R[K];return;case 3:T=(s32)R[N]>=(s32)R[K];return;
 case 4:{u32 oq=Q,t0,t2=R[K];Q=R[N]>>31;R[N]=(R[N]<<1)|T;t0=R[N];if(oq==0){if(M==0){R[N]-=t2;a=R[N]>t0;Q=Q?!a:a;}else{R[N]+=t2;a=R[N]<t0;Q=Q?a:!a;}}else{if(M==0){R[N]+=t2;a=R[N]<t0;Q=Q?!a:a;}else{R[N]-=t2;a=R[N]>t0;Q=Q?a:!a;}}T=Q==M;return;}
 case 5:{uint64_t z=(uint64_t)R[N]*R[K];MACH=z>>32;MACL=z;return;}
 case 6:T=R[N]>R[K];return;case 7:T=(s32)R[N]>(s32)R[K];return;case 8:R[N]-=R[K];return;
 case 10:{u32 x=R[N]-R[K],y=x-T;T=(R[N]<x)|(x<y);R[N]=y;return;}
 case 12:R[N]+=R[K];return;case 13:q=(int64_t)(s32)R[N]*(s32)R[K];MACH=q>>32;MACL=q;return;
 case 14:{u32 x=R[N]+R[K],y=x+T;T=(R[N]>x)|(x>y);R[N]=y;return;}}break;
case 4:switch(o&255){
 case 0x00:case 0x20:T=R[N]>>31;R[N]<<=1;return;case 0x01:T=R[N]&1;R[N]>>=1;return;case 0x21:T=R[N]&1;R[N]=(s32)R[N]>>1;return;
 case 0x04:T=R[N]>>31;R[N]=R[N]<<1|T;return;case 0x05:T=R[N]&1;R[N]=R[N]>>1|T<<31;return;
 case 0x24:t=R[N]>>31;R[N]=R[N]<<1|T;T=t;return;case 0x25:t=R[N]&1;R[N]=R[N]>>1|T<<31;T=t;return;
 case 0x08:R[N]<<=2;return;case 0x18:R[N]<<=8;return;case 0x28:R[N]<<=16;return;case 0x09:R[N]>>=2;return;case 0x19:R[N]>>=8;return;case 0x29:R[N]>>=16;return;
 case 0x10:R[N]--;T=R[N]==0;return;case 0x11:T=(s32)R[N]>=0;return;case 0x15:T=(s32)R[N]>0;return;
 case 0x02:R[N]-=4;w32(R[N],MACH);return;case 0x12:R[N]-=4;w32(R[N],MACL);return;case 0x22:R[N]-=4;w32(R[N],PR);return;case 0x13:R[N]-=4;w32(R[N],GBR);return;case 0x03:R[N]-=4;w32(R[N],0);return;case 0x23:R[N]-=4;w32(R[N],VBR);return;
 case 0x06:MACH=r32(R[N]);R[N]+=4;return;case 0x16:MACL=r32(R[N]);R[N]+=4;return;case 0x26:PR=r32(R[N]);R[N]+=4;return;case 0x17:GBR=r32(R[N]);R[N]+=4;return;case 0x07:R[N]+=4;return;
 case 0x0a:MACH=R[N];return;case 0x1a:MACL=R[N];return;case 0x2a:PR=R[N];return;case 0x1e:GBR=R[N];return;case 0x0e:return;case 0x2e:VBR=R[N];return;
 case 0x0b:jump(R[N],1,p+4);return;case 0x2b:jump(R[N],0,0);return;case 0x1b:t=r8(R[N]);T=t==0;w8(R[N],t|0x80);return;}
 break;
case 5:R[N]=r32(R[K]+(o&15)*4);return;
case 6:switch(o&15){case 0:R[N]=(s32)(s8)r8(R[K]);return;case 1:R[N]=(s32)(s16)r16(R[K]);return;case 2:R[N]=r32(R[K]);return;case 3:R[N]=R[K];return;
 case 4:t=(s32)(s8)r8(R[K]);R[K]+=1;R[N]=t;return;case 5:t=(s32)(s16)r16(R[K]);R[K]+=2;R[N]=t;return;case 6:t=r32(R[K]);R[K]+=4;R[N]=t;return;
 case 7:R[N]=~R[K];return;case 8:t=R[K];R[N]=(t&0xffff0000)|((t&255)<<8)|((t>>8)&255);return;case 9:t=R[K];R[N]=t>>16|t<<16;return;
 case 10:t=0u-R[K];a=t-T;T=(0<t)|(t<a);R[N]=a;return;case 11:R[N]=0u-R[K];return;
 case 12:R[N]=R[K]&255;return;case 13:R[N]=R[K]&0xffff;return;case 14:R[N]=(s32)(s8)R[K];return;case 15:R[N]=(s32)(s16)R[K];return;}break;
case 7:R[N]+=D8;return;
case 8:switch(N){case 0:w8(R[K]+(o&15),R[0]);return;case 1:w16(R[K]+(o&15)*2,R[0]);return;case 4:R[0]=(s32)(s8)r8(R[K]+(o&15));return;case 5:R[0]=(s32)(s16)r16(R[K]+(o&15)*2);return;
 case 8:T=R[0]==(u32)D8;return;case 9:if(T)PC=p+4+D8*2;return;case 11:if(!T)PC=p+4+D8*2;return;case 13:if(T){jump(p+4+D8*2,0,0);}return;case 15:if(!T){jump(p+4+D8*2,0,0);}return;}break;
case 9:R[N]=(s32)(s16)r16(p+4+U8*2);return;
case 10:t=p+4+(((s32)(o<<20))>>20)*2;jump(t,0,0);return;case 11:t=p+4+(((s32)(o<<20))>>20)*2;jump(t,1,p+4);return;
case 12:switch(N){case 0:w8(GBR+U8,R[0]);return;case 1:w16(GBR+U8*2,R[0]);return;case 2:w32(GBR+U8*4,R[0]);return;case 4:R[0]=(s32)(s8)r8(GBR+U8);return;case 5:R[0]=(s32)(s16)r16(GBR+U8*2);return;case 6:R[0]=r32(GBR+U8*4);return;
 case 7:R[0]=((p+4)&~3)+U8*4;return;case 8:T=(R[0]&U8)==0;return;case 9:R[0]&=U8;return;case 10:R[0]^=U8;return;case 11:R[0]|=U8;return;}break;
case 13:R[N]=r32(((p+4)&~3)+U8*4);return;
case 14:R[N]=D8;return;}
if(!bad){bad=0xdead0000|o;badpc=p;}}
u32 resume_(u32);
// run function f with r4-r7 and stack args; returns r0
u32 call(u32 f,const u32*arg,int n,u32 sp,u32 maxsteps){bad=0;steps=0;nlog=0;for(int i=0;i<4;i++)R[4+i]=i<n?arg[i]:0;
 R[15]=sp-(n>4?(n-4)*4:0);for(int i=4;i<n;i++)w32(R[15]+(i-4)*4,arg[i]);PR=0x0ffffff0;PC=f;trapped=0;return resume_(maxsteps);}
u32 resume_(u32 maxsteps){trapped=0;
 while(PC!=0x0ffffff0&&!bad&&!trapped&&steps<maxsteps){u32 p=PC;PC+=2;ex(r16(p));steps++;}if(steps>=maxsteps&&!bad){bad=1;badpc=PC;}return R[0];}
// Whole games (check_game.py): at[] marks addresses of the program, 1 = stop there and ask, 2 = return at once. Unlike trap and stub this also sees jumps.
u8 at[1<<20];
u32 walk(u32 maxsteps,int go){bad=trapped=0;steps=0;
 while(PC!=0x0ffffff0&&!bad){if(steps++>=maxsteps){bad=1;badpc=PC;break;}
  if(((PC>>24)&15)==6&&!go){u8 k=at[PC&0xfffff];if(k==1){trapped=PC;return PC;}if(k==2){R[0]=0;PC=PR;continue;}}
  go=0;u32 p=PC;PC+=2;ex(r16(p));}
 return 0;}
