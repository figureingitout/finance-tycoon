# Pictures of single lots and streets, always seen from the same side, that the game puts together like tiles.
# Usage: tiles.py <folder> <part> <parts> [names...]
import sys;sys.path.insert(0,'.')
from kit import *
import json,os,time
import numpy as np
L=14.6;BK=2*L;ST=11;N=BK+ST;W=2.2;PX=14.6;EL=36
S=lambda fl,st,wall,**k:dict(fl=fl,st=st,wall=wall,**k)
def base(G,m,w,d,mt='walk',z=.22,i=.35): G.box(m[mt],i,i,.02,w-i,d-i,z)
def fence(G,mt,x0,y0,x1,y1,h=1.0,z=.2):
    # only the two sides that face the camera plus thin back sides
    for a in((x0,y0,x1,y0),(x1,y0,x1,y1),(x0,y1,x1,y1),(x0,y0,x0,y1)):
        n=max(1,int(max(a[2]-a[0],a[3]-a[1])/1.5))
        for k in range(n+1):
            x=a[0]+(a[2]-a[0])*k/n;y=a[1]+(a[3]-a[1])*k/n;G.box(mt,x-.05,y-.05,z,x+.05,y+.05,z+h)
        for zz in(.35,.8): G.box(mt,min(a[0],a[2])-.03,min(a[1],a[3])-.03,z+zz*h,max(a[0],a[2])+.03,max(a[1],a[3])+.03,z+zz*h+.07)
def gable(G,m,x0,y0,x1,y1,z,h,roof,wall,over=.5,along='x'):
    r=m[roof];w=m[wall];o=over;t=.18
    if along=='x':
        c=(y0+y1)/2;s=h/((y1-y0)/2);a,b=x0-o,x1+o
        for zz in(0,):
            G.quad(r,(a,y0-o,z-o*s+t),(b,y0-o,z-o*s+t),(b,c,z+h+t),(a,c,z+h+t),[(a,0),(b,0),(b,6),(a,6)]);G.quad(r,(b,y1+o,z-o*s+t),(a,y1+o,z-o*s+t),(a,c,z+h+t),(b,c,z+h+t),[(b,0),(a,0),(a,6),(b,6)])
            G.quad(m['trim'],(a,y0-o,z-o*s),(b,y0-o,z-o*s),(b,y0-o,z-o*s+t),(a,y0-o,z-o*s+t));G.quad(m['trim'],(b,y0-o,z-o*s),(b,c,z+h),(b,c,z+h+t),(b,y0-o,z-o*s+t));G.quad(m['trim'],(b,c,z+h),(b,y1+o,z-o*s),(b,y1+o,z-o*s+t),(b,c,z+h+t))
        G.quad(w,(x1,y0,z),(x1,y1,z),(x1,c,z+h),(x1,c,z+h),[(y0,0),(y1,0),(c,h),(c,h)])
        if BACK[0]:
            G.quad(w,(x0,y0,z),(x0,y1,z),(x0,c,z+h),(x0,c,z+h),[(y0,0),(y1,0),(c,h),(c,h)])
            G.quad(m['trim'],(b,y1+o,z-o*s),(a,y1+o,z-o*s),(a,y1+o,z-o*s+t),(b,y1+o,z-o*s+t));G.quad(m['trim'],(a,y0-o,z-o*s),(a,c,z+h),(a,c,z+h+t),(a,y0-o,z-o*s+t));G.quad(m['trim'],(a,c,z+h),(a,y1+o,z-o*s),(a,y1+o,z-o*s+t),(a,c,z+h+t))
    else:
        c=(x0+x1)/2;s=h/((x1-x0)/2);a,b=y0-o,y1+o
        G.quad(r,(x1+o,a,z-o*s+t),(x1+o,b,z-o*s+t),(c,b,z+h+t),(c,a,z+h+t),[(a,0),(b,0),(b,6),(a,6)]);G.quad(r,(x0-o,b,z-o*s+t),(x0-o,a,z-o*s+t),(c,a,z+h+t),(c,b,z+h+t),[(b,0),(a,0),(a,6),(b,6)])
        G.quad(m['trim'],(x1+o,a,z-o*s),(x1+o,b,z-o*s),(x1+o,b,z-o*s+t),(x1+o,a,z-o*s+t));G.quad(m['trim'],(x0-o,a,z-o*s),(c,a,z+h),(c,a,z+h+t),(x0-o,a,z-o*s+t));G.quad(m['trim'],(c,a,z+h),(x1+o,a,z-o*s),(x1+o,a,z-o*s+t),(c,a,z+h+t))
        G.quad(w,(x0,y0,z),(x1,y0,z),(c,y0,z+h),(c,y0,z+h),[(x0,0),(x1,0),(c,h),(c,h)])
        if BACK[0]:
            G.quad(w,(x0,y1,z),(x1,y1,z),(c,y1,z+h),(c,y1,z+h),[(x0,0),(x1,0),(c,h),(c,h)])
            G.quad(m['trim'],(x0-o,a,z-o*s),(x0-o,b,z-o*s),(x0-o,b,z-o*s+t),(x0-o,a,z-o*s+t));G.quad(m['trim'],(x0-o,b,z-o*s),(c,b,z+h),(c,b,z+h+t),(x0-o,b,z-o*s+t));G.quad(m['trim'],(c,b,z+h),(x1+o,b,z-o*s),(x1+o,b,z-o*s+t),(c,b,z+h+t))
def more(m):
    m['shingle']=mat('shingle','#41454c',.9,brick=1,noise=.18);m['tile']=mat('tile','#8a4a36',.85,brick=1,noise=.18);m['slate']=mat('slate','#4f5f70',.8,brick=1,noise=.15)
    m['clap']=mat('clap','#d6d2c6',.75,noise=.05);m['clapb']=mat('clapb','#7d93a6',.75,noise=.06);m['clapy']=mat('clapy','#c9ad74',.8,noise=.06)
    m['metal']=mat('metal','#8f9aa5',.45,metal=.5,noise=.08);m['metalb']=mat('metalb','#4c6f93',.5,metal=.4,noise=.08);m['metalw']=mat('metalw','#c6c8c6',.5,metal=.3,noise=.06)
    m['dirt']=mat('dirt','#7a6148',.98,noise=.3,nscale=1.2);m['yellow']=mat('yellow','#d6a127',.5,metal=.2);m['net']=mat('net','#3f7a63',.9,alpha=.75);m['orange']=mat('orange','#c4622b',.6);m['water']=mat('water','#12384c',.08,noise=.1,nscale=.25,bump=.25,spec=.8)
    return m
def grand_mats(m): import grand;grand.mats(m)
def home(G,m,R,w,d,fl,wall,roof,garage=True,along='x',bw=8.8,bd=8.2):
    base(G,m,w,d,'grass');x,y=1.6,d-bd-1.6
    facade(G,m,R,(x,y,0),(1,0,0),(0,-1,0),bw,.2,fl,'punch',wall,'framew',.4);facade(G,m,R,(x+bw,y,0),(0,1,0),(1,0,0),bd,.2,fl,'punch',wall,'framew',.4)
    if BACK[0]:
        backs(G,m,x,y,bw,bd,.2,fl,'punch',wall,'framew',.4);a=x+bw*.62
        G.box(m['trim'],a-.7,y+bd-.02,.2,a+.7,y+bd+.12,2.75);G.box(m['navy'],a-.5,y+bd,.3,a+.5,y+bd+.16,2.6);G.box(m['trim'],a-.9,y+bd,.1,a+.9,y+bd+.9,.35)
    H=.2+fl*FH;gable(G,m,x,y,x+bw,y+bd,H,2.9,roof,wall,along=along)
    G.box(m['redbrick'],x+2,y+bd-2.6,H,x+3,y+bd-1.7,H+3.6)
    # porch and door
    a=x+bw/2;G.box(m['trim'],a-1.5,y-1.7,.2,a+1.5,y,.5)
    for q in(a-1.35,a+1.2): G.box(m['trim'],q,y-1.6,.5,q+.15,y-1.45,2.7)
    G.box(m[roof],a-1.7,y-1.9,2.7,a+1.7,y,2.95);G.box(m['navy'],a-.55,y-.12,.5,a+.55,y+.02,2.6);G.box(m['l1'],a+.75,y-.1,1.9,a+.95,y,2.2)
    G.box(m['path'],a-.6,.4,.2,a+.6,y-1.6,.26)
    if garage:
        gx=x+bw;gy=y+1.2;G.box(m[wall],gx,gy,.2,w-1.2,gy+5.6,2.9);G.box(m[roof],gx,gy-.3,2.9,w-.9,gy+5.9,3.15);G.box(m['white'],gx+.3,gy-.05,.2,w-1.5,gy,2.4);G.box(m['walk'],gx+.2,.4,.2,w-1.3,gy,.25);car(G,m,(gx+w-1.2)/2,2.9,'y',R.randrange(6))
    if 'wide' in ADDED:
        # rooms over the garage, or beside a small house
        l,z=(x+bw,3.15) if garage else (x+bw,.2);r,b,e=w-1.2,y+1.2,y+(6.8 if garage else 6.6)
        facade(G,m,R,(l,b,0),(1,0,0),(0,-1,0),r-l,z,1,'punch',wall,'framew',.7);facade(G,m,R,(r,b,0),(0,1,0),(1,0,0),e-b,z,1,'punch',wall,'framew',.7)
        if BACK[0]: backs(G,m,l,b,r-l,e-b,z,1,'punch',wall,'framew',.7,left=False)
        gable(G,m,l,b,r,e,z+FH,1.5,roof,wall,along='x')
    if 'pool' in ADDED:
        grand_mats(m);p=(1.5,1.2,4.3,3.6) if garage else (8.6,1.2,13,3.6);G.box(m['deck'],p[0]-.7,p[1]-.7,.1,p[2]+.7,p[3]+.7,.32);G.box(m['marble'],p[0]-.2,p[1]-.2,.2,p[2]+.2,p[3]+.2,.38);G.flat(m['pool'],p[0],p[1],p[2],p[3],.4)
    if garage and 'pool' in ADDED: return
    tree(m,R,1.9,2.6,.62)
    if not garage and 'wide' not in ADDED: tree(m,R,w-2.2,d-3.2,.7)
    if not garage and 'pool' not in ADDED: tree(m,R,w-2.4,2.8,.5)
def hall(G,m,R,x,y,w,d,h,wall,docks=True,saw=False,roof='metalw'):
    M=m[wall];G.box(M,x,y,.2,x+w,y+d,h)
    for k in range(int(w/1.2)): G.box(M,x+k*1.2,y-.06,.2,x+k*1.2+.5,y,h)
    for k in range(int(d/1.2)): G.box(M,x+w,y+k*1.2,.2,x+w+.06,y+k*1.2+.5,h)
    if BACK[0]:
        for k in range(int(w/1.2)): G.box(M,x+k*1.2,y+d,.2,x+k*1.2+.5,y+d+.06,h)
        for k in range(int(d/1.2)): G.box(M,x-.06,y+k*1.2,.2,x,y+k*1.2+.5,h)
        for k in range(int(w/6)): G.box(m['l2'] if BACK[0].random()<.4 else m['gb'],x+1.5+k*6,y+d,h-2.4,x+5+k*6,y+d+.1,h-1.3)
        for k in range(int(d/6)): G.box(m['l2'] if BACK[0].random()<.4 else m['gb'],x-.1,y+1.5+k*6,h-2.4,x,y+5+k*6,h-1.3)
        a=x+w*.3;G.box(m['white'],a,y+d,.2,a+3.4,y+d+.12,4);G.box(m['dark'],a+4.4,y+d,.2,a+5.5,y+d+.12,2.4)
    G.box(m['dark'],x-.15,y-.15,h-.7,x+w+.15,y+d+.15,h+.05,True)
    if saw:
        n=max(3,int(w/5));s=w/n
        for k in range(n):
            a=x+k*s;b=a+s;G.quad(m[roof],(a,y,h),(b,y,h+2.6),(b,y+d,h+2.6),(a,y+d,h));G.quad(m['l3'] if k%2 else m['gb'],(b,y+.4,h+.2),(b,y+d-.4,h+.2),(b,y+d-.4,h+2.4),(b,y+.4,h+2.4));G.quad(M,(b-.01,y,h),(b-.01,y+d,h),(b-.01,y+d,h+2.6),(b-.01,y,h+2.6));G.quad(M,(a,y,h),(b,y,h),(b,y,h+2.6),(b,y,h+2.6))
            if BACK[0]: G.quad(M,(a,y+d,h),(b,y+d,h),(b,y+d,h+2.6),(b,y+d,h+2.6))
    else:
        G.flat(m[roof],x,y,x+w,y+d,h+.06)
        for k in range(int(w/4.2)):
            for j in range(max(1,int(d/9))): G.box(m['gb'],x+2+k*4.2,y+2+j*9,h+.06,x+3.2+k*4.2,y+6+j*9,h+.4)
        for k in range(int(w/8)): G.box(m['steel'],x+3.6+k*8,y+d-3,h,x+5.4+k*8,y+d-1.4,h+1.2)
    if docks:
        n=int((w-2)/4.4)
        for k in range(n):
            a=x+1.4+k*4.4;G.box(m['white'],a,y-.12,1.2,a+3,y,4.4);G.box(m['black'],a-.2,y-.3,4.4,a+3.2,y,4.8);G.box(m['black'],a-.2,y-.3,1.0,a,y,4.4);G.box(m['black'],a+3,y-.3,1.0,a+3.2,y,4.4)
        for k in range(int(d/6)): G.box(m['l2'] if R.random()<.5 else m['gb'],x+w,y+1.5+k*6,h-2.4,x+w+.1,y+5+k*6,h-1.3)
def truck(G,m,x,y,ci):
    c=mat('car%d'%ci,CP[ci],.18,metal=.3,spec=.8);G.box(m['white'],x-1.25,y+.4,1.1,x+1.25,y+9,3.9);G.box(c,x-1.2,y-2.2,.5,x+1.2,y+.1,3.1);G.box(m['gd'],x-1.1,y-2.27,1.7,x+1.1,y-2.2,2.8)
    for q in(-1.4,1.5,6.6,7.8): G.box(m['black'],x-1.28,y+q-.45,.02,x+1.28,y+q+.45,.95)
def crane(G,m,x,y,h,ln):
    Y=m['yellow']
    for a in(-.6,.6):
        for b in(-.6,.6): G.box(Y,x+a-.09,y+b-.09,0,x+a+.09,y+b+.09,h)
    for k in range(int(h/1.6)): G.box(Y,x-.7,y-.7,k*1.6,x+.7,y+.7,k*1.6+.09)
    G.box(m['white'],x-.8,y-.8,h,x+.8,y+.8,h+1.6);G.box(Y,x-4.5,y-.35,h+1.7,x+ln,y+.35,h+1.85);G.box(Y,x-4.5,y-.06,h+2.8,x+ln*.9,y+.06,h+2.95);G.box(m['concrete'],x-4.6,y-.7,h+.6,x-3,y+.7,h+1.7)
    for k in range(int(ln/1.5)): G.box(Y,x+k*1.5,y-.05,h+1.8,x+k*1.5+.09,y+.05,h+2.9)
    G.box(m['black'],x+ln*.7,y-.03,h*.55,x+ln*.7+.06,y+.03,h+1.7);G.box(m['concrete'],x+ln*.7-1,y-.5,h*.55-.8,x+ln*.7+1,y+.5,h*.55)
def site(G,m,R,w,d,stage,big):
    G.box(m['dirt'],.3,.3,.02,w-.3,d-.3,.2);i=1.8
    for a in((.3,.3,w-.3,.42),(w-.42,.3,w-.3,d-.3)): G.box(m['net'],a[0],a[1],.2,a[2],a[3],1.9)
    if BACK[0]:
        for a in((.3,d-.42,w-.3,d-.3),(.3,.3,.42,d-.3)): G.box(m['net'],a[0],a[1],.2,a[2],a[3],1.9)
    if stage==0:
        G.box(m['concrete'],i,i,.2,w-i,d-i,.7);nx,ny=int((w-2*i)/3.4),int((d-2*i)/3.4)
        for a in range(nx+1):
            for b in range(ny+1): 
                X=i+.3+a*(w-2*i-.6)/nx;Y=i+.3+b*(d-2*i-.6)/ny;G.box(m['concrete'],X-.22,Y-.22,.7,X+.22,Y+.22,1.5);G.box(m['orange'],X-.05,Y-.05,1.5,X+.05,Y+.05,2.5)
        G.box(m['yellow'],w-5,i-.2,.7,w-2.6,i+1.4,2.3);G.box(m['gd'],w-3.6,i,2.3,w-2.7,i+1.2,3.2);G.box(m['wood'],2.2,d-5,.7,5,d-3.4,1.7)
    else:
        fl=big;nx,ny=max(2,int((w-2*i)/4)),max(2,int((d-2*i)/4))
        for f in range(fl):
            z=.2+f*FH;G.box(m['concrete'],i,i,z,w-i,d-i,z+.28)
            for a in range(nx+1):
                for b in range(ny+1): X=i+.25+a*(w-2*i-.5)/nx;Y=i+.25+b*(d-2*i-.5)/ny;G.box(m['concrete'],X-.2,Y-.2,z+.28,X+.2,Y+.2,z+FH)
            if f<fl*.5: facade(G,m,R,(i,i,0),(1,0,0),(0,-1,0),w-2*i,z,1,'big','concrete','frame',0)
            if BACK[0] and f<fl*.5: facade(G,m,BACK[0],(w-i,d-i,0),(-1,0,0),(0,1,0),w-2*i,z,1,'big','concrete','frame',0)
            for a in range(int((d-2*i)/2.2)+1): G.box(m['steel'],w-i+.9,i+a*2.2,z,w-i+1,i+a*2.2+.09,z+FH)
            G.box(m['wood'],w-i+.1,i,z+2.0,w-i+1,d-i,z+2.1)
        z=.2+fl*FH;G.box(m['concrete'],i,i,z,w-i,d-i,z+.28)
        crane(G,m,3.6 if w<20 else w*.35,d-1.0,z+7,w*.55)
def mall(G,m,R,wall):
    base(G,m,BK,BK,'asphalt');bldg(G,m,R,1.4,8.4,BK-2.8,BK-9.8,2,'big',wall,shop='navy',roof='none',lit=.5);z=(2+MORE[0])*FH+.35
    for k in range(3): G.box(m['steel'],4+k*8,13,z,9+k*8,24,z+.5);G.quad(m['gb'],(4+k*8,13,z+.5),(9+k*8,13,z+.5),(9+k*8,18.5,z+2),(4+k*8,18.5,z+2));G.quad(m['gb'],(9+k*8,24,z+.5),(4+k*8,24,z+.5),(4+k*8,18.5,z+2),(9+k*8,18.5,z+2))
    for k in range(9):
        G.box(m['paint'],1.6+k*3,.8,.22,1.7+k*3,6,.24)
        if R.random()<.75 and k<8: car(G,m,3.15+k*3,3.4,'y',R.randrange(6))
    G.box(m['white'],BK/2-4,8.0,5.2,BK/2+4,8.3,7.2);G.box(m['l1'],BK/2-3.4,7.9,5.7,BK/2+3.4,8.0,6.7)
def block(w,d,i=1.4,**s):
    def f(G,m,R):
        k=dict(s);fl,st,wall=k.pop('fl'),k.pop('st'),k.pop('wall');base(G,m,w,d);bldg(G,m,R,i,i,w-2*i,d-2*i,fl,st,wall,**k)
    return f
def tower(w,d,fl,st,wall,top,pod='lime',shop='char',roof='ac',lit=.32):
    def f(G,m,R):
        base(G,m,w,d);bldg(G,m,R,1.4,1.4,w-2.8,d-2.8,2,'big',pod,shop=shop,roof='none',lit=.5);G.d.setdefault;z=2*FH+.3;i=2.6
        bldg(G,m,R,i,i,w-2*i,d-2*i,fl-2-top,st,wall,roof=roof,top=top,lit=lit,z=z)
    return f
def hotel(wall,st):
    def f(G,m,R):
        base(G,m,BK,L);bldg(G,m,R,1.4,1.4,BK-2.8,L-2.8,9,st,wall,shop='wine',roof='ac',fr='framew',lit=.55)
        G.box(m['wine'],BK/2-3.4,-.4+.4,3,BK/2+3.4,1.5,3.4);G.box(m['l1'],BK/2-3.3,.05,2.9,BK/2+3.3,1.4,3)
        x=BK-1.35;G.box(m['wine'],x,3,11,x+.9,4.1,26);G.box(m['l1'],x+.9,3.15,11.4,x+.95,3.95,25.6)
    return f
T={}
def add(n,w,d,h,f): T[n]=(w,d,h,f)
for k,(a,b,al) in enumerate([('clap','shingle','x'),('clapb','slate','y'),('clapy','tile','x')]): add('cottage-%d'%k,L,L,8,lambda G,m,R,a=a,b=b,al=al:home(G,m,R,L,L,1,a,b,False,al,8,7.4))
for k,(a,b,al) in enumerate([('redbrick','shingle','x'),('clap','slate','y'),('sage','shingle','y')]): add('house-%d'%k,L,L,12,lambda G,m,R,a=a,b=b,al=al:home(G,m,R,L,L,2,a,b,True,al))
for k,(a,b) in enumerate([('redbrick','lime'),('brown','sage'),('buff','redbrick')]):
    def f(G,m,R,a=a,b=b):
        base(G,m,L,L);bldg(G,m,R,.9,1.4,6.3,L-2.8,3,'punch',a,door=True,roof='deck',fr='framew',rm='gravel',lit=.4);bldg(G,m,R,7.4,1.4,6.0,L-2.8,3,'punch',b,door=True,roof='none',fr='framew',lit=.4)
    add('townhouse-%d'%k,L,L,14,f)
for k,s in enumerate([S(4,'punch','redbrick',door=True,roof='deck',rm='gravel',fr='framew',lit=.4),S(4,'punch','lime',door=True,roof='tank',fr='framew'),S(4,'big','brown',roof='tank'),S(4,'bal','bluegray',roof='solar')]): add('walkup-%d'%k,L,L,20,block(L,L,**s))
for k,s in enumerate([S(6,'big','tan',roof='tank',lit=.35),S(6,'bal','teal',roof='solar',lit=.35),S(6,'punch','brown',roof='tank',shop='navy',fr='framew'),S(6,'bal','white',roof='ac',lit=.35)]): add('apartments-%d'%k,L,L,27,block(L,L,**s))
for k,s in enumerate([S(2,'punch','buff',shop='navy',roof='deck',fr='framew'),S(2,'big','redbrick',shop='wine',roof='ac'),S(2,'punch','terra',shop='green',roof='solar',fr='framew')]): add('shop-%d'%k,L,L,11,block(L,L,**s))
for k,s in enumerate([S(4,'ribbon','white',roof='solar'),S(4,'ribbon','lime',roof='ac'),S(4,'cw','concrete',roof='ac')]): add('office_small-%d'%k,L,L,19,block(L,L,**s))
add('home_tower-0',BK,L,56,tower(BK,L,14,'bal','white',2));add('home_tower-1',BK,L,56,tower(BK,L,14,'bal','bluegray',2,'brown','navy','solar'));add('home_tower-2',BK,L,56,tower(BK,L,14,'big','tan',3,'redbrick','green','tank'))
for k,s in enumerate([S(2,'punch','redbrick',shop='green',roof='ac',fr='framew'),S(2,'big','lime',shop='wine',roof='solar'),S(2,'punch','tan',shop='navy',roof='deck',fr='framew')]): add('shop_row-%d'%k,BK,L,11,block(BK,L,**s))
for k,s in enumerate([S(7,'cwb','dark',roof='ac'),S(7,'ribbon','lime',roof='ac',shop='char'),S(7,'cw','concrete',roof='solar')]): add('office_block-%d'%k,BK,L,30,block(BK,L,**s))
add('office_tower-0',BK,L,78,tower(BK,L,20,'cw','concrete',3,'concrete'));add('office_tower-1',BK,L,78,tower(BK,L,20,'cwb','dark',4,'dark'));add('office_tower-2',BK,L,78,tower(BK,L,20,'cwg','concrete',2,'lime','green'))
for k,(a,b) in enumerate([('metalb','metalw'),('metal','metalw')]):
    def f(G,m,R,a=a,b=b): base(G,m,BK,L,'asphalt');hall(G,m,R,1.4,5.2,BK-2.8,L-6.4,7.5,a,roof=b);G.box(m['concrete'],1.4,4.4,.2,BK-1.4,5.2,1.1)
    add('warehouse-%d'%k,BK,L,10,f)
for k,a in enumerate(['metalw','metalb']):
    def f(G,m,R,a=a):
        base(G,m,BK,BK,'asphalt');hall(G,m,R,1.4,12,BK-2.8,BK-13.4,9.5,a,roof='metalw' if k else 'metal')
        for q in(4.3,13.1,21.9): truck(G,m,q,2.9,R.randrange(6))
    add('logistics_hall-%d'%k,BK,BK,12,f)
for k,a in enumerate(['redbrick','metal']):
    def f(G,m,R,a=a):
        base(G,m,BK,BK,'asphalt');hall(G,m,R,1.4,9,BK-9,BK-10.4,8,a,saw=True,roof='metalw');G.box(m['concrete'],BK-7.2,14,.2,BK-1.4,BK-1.4,6)
        for q in(BK-5.6,BK-3): G.cyl(m['redbrick' if a=='redbrick' else 'concrete'],q,BK-4,6,24,.95,20,.7);G.cyl(m['white'],q,BK-4,21,22.4,.82,20,.78)
        G.cyl(m['steel'],BK-4.4,9.5,.2,7,2.6,28);G.cyl(m['steel'],BK-4.4,9.5,7,7.8,2.6,28,.4);truck(G,m,6,2.9,3);car(G,m,13,4,'y',1);car(G,m,16,4,'y',2);car(G,m,19,4,'y',4)
    add('factory-%d'%k,BK,BK,26,f)
add('hotel-0',BK,L,36,hotel('lime','punch'));add('hotel-1',BK,L,36,hotel('white','bal'))
add('shopping_center-0',BK,BK,12,lambda G,m,R:mall(G,m,R,'white'));add('shopping_center-1',BK,BK,12,lambda G,m,R:mall(G,m,R,'tan'))
for n,(w,d) in {'1':(L,L),'2':(BK,L),'4':(BK,BK)}.items():
    def f(G,m,R,w=w,d=d):
        base(G,m,w,d,'grass',.16);G.box(m['dirt'],w*.2,d*.25,.16,w*.62,d*.6,.19);fence(G,m['steel'],.6,.6,w-.6,d-.6,1.1,.16)
        for _ in range(2 if w<20 else 4): tree(m,R,R.uniform(2,w-2),R.uniform(d*.65,d-1.6),R.uniform(.4,.7))
        G.box(m['white'],w-4.6,1.0,1.1,w-2.2,1.08,2.5);G.box(m['wood'],w-4.4,1.08,.1,w-4.25,1.18,1.2);G.box(m['wood'],w-2.6,1.08,.1,w-2.45,1.18,1.2)
    add('land-'+n,w,d,6,f);fl={'1':3,'2':6,'4':3}[n]
    add('site0-'+n,w,d,6,lambda G,m,R,w=w,d=d:site(G,m,R,w,d,0,0));add('site1-'+n,w,d,fl*FH+13,lambda G,m,R,w=w,d=d,fl=fl:site(G,m,R,w,d,1,fl))
def park(G,m,R,kind):
    G.box(m['grass'],.2,.2,.02,BK-.2,BK-.2,.3);c=BK/2
    for a in((c-1.3,0,c+1.3,BK),(0,c-1.3,BK,c+1.3)): G.box(m['path'],a[0]+.2,a[1]+.2,.05,a[2]-.2,a[3]-.2,.35)
    if kind==0: G.cyl(m['path'],c,c,.1,.36,6.2,40);G.cyl(m['trim'],c,c,.1,.95,3.7,40);G.cyl(m['water'],c,c,.1,.97,3.3,40);G.cyl(m['trim'],c,c,.9,1.9,.5,16)
    else: G.cyl(m['curb'],c,c,.1,.5,8.2,48);G.cyl(m['water'],c,c,.1,.53,7.8,48)
    got=[]
    for _ in range(500):
        a,b=R.uniform(1.8,BK-1.8),R.uniform(1.8,BK-1.8)
        if min(abs(a-c),abs(b-c))<2.6 or (a-c)**2+(b-c)**2<(70 if kind==0 else 110) or any((a-q[0])**2+(b-q[1])**2<14 for q in got): continue
        got.append((a,b));tree(m,R,a,b,R.uniform(.85,1.2))
add('park-0',BK,BK,9,lambda G,m,R:park(G,m,R,0));add('park-1',BK,BK,9,lambda G,m,R:park(G,m,R,1))
# street: the block's sidewalk and the roads on its two front sides. front: trees and lamps that stand before the buildings.
def street(G,m,R,k):
    o=.06;x0,y0,x1,y1=-W-o,-W-ST+2*W-o,BK+W+ST-2*W+o,BK+W+o
    G.flat(m['asphalt'],x0,y0,x1,y1,0);G.box(m['curb'],-W,-W,0,BK+W,BK+W,.16);G.box(m['walk'],-W+.2,-W+.2,0,BK+W-.2,BK+W-.2,.18);mid=BK+ST/2;s0=BK+W
    for q in range(10): G.flat(m['paint'],mid-.08,q*3,mid+.08,q*3+1.5,.02);G.flat(m['paint'],q*3,-ST/2-.08,q*3+1.5,-ST/2+.08,.02)
    for q in range(6): G.flat(m['paint'],s0+.4+q*1.05,-W+.2,s0+.95+q*1.05,-W+2.8,.02);G.flat(m['paint'],BK+W-2.8,-W-.95-q*1.05,BK+W-.2,-W-.4-q*1.05,.02)
    for q in range(4):
        if R.random()<.5: car(G,m,BK+W+1.1,3.6+q*6.2,'y',R.randrange(6))
        if R.random()<.5: car(G,m,3+q*6.4,-W-1.1,'x',R.randrange(6))
    if k!=1: car(G,m,mid+1.7,R.uniform(5,23),'y',R.randrange(6))
    if k!=2: car(G,m,R.uniform(5,20),-ST/2-1.6,'x',R.randrange(6))
def front(G,m,R,k):
    for q in range(5):
        if R.random()<.8: tree(m,R,BK+W-.8,2.5+q*6,R.uniform(.48,.62))
        if R.random()<.8: tree(m,R,3+q*6,-W+.8,R.uniform(.48,.62))
    for p in((BK+W-.5,BK/2+1.6),(BK/2+1.6,-W+.5)): G.cyl(m['frame'],p[0],p[1],.1,5.4,.08,8);G.box(m['l1'],p[0]-.25,p[1]-.25,5.4,p[0]+.25,p[1]+.25,5.65)
for k in range(3): add('street-%d'%k,BK,BK,2,lambda G,m,R,k=k:street(G,m,R,k));add('front-%d'%k,BK,BK,6,lambda G,m,R,k=k:front(G,m,R,k))
def fade(path,cut):
    # shadows end softly at the picture's left edge
    im=bpy.data.images.load(path);w,h=im.size;a=np.array(im.pixels[:],dtype=np.float32).reshape(h,w,4);r=np.clip(np.arange(w)/cut,0,1)[None,:];a[...,3]*=r;im.pixels=a.ravel().tolist();im.filepath_raw=path;im.file_format='PNG';im.save()
def turned(w,d):
    """Turns everything a quarter turn to the left around the middle of the lot: what was at (x, y) is now at (d - y, x)."""
    from mathutils import Matrix
    M=Matrix(((0,-1,0,d),(1,0,0,0),(0,0,1,0),(0,0,0,1)));bpy.context.view_layer.update()
    for o in bpy.context.scene.objects:
        if o.type=='MESH': o.matrix_world=M@o.matrix_world
    TOPS[:]=[(M@a,M@b,(M.to_3x3()@n)) for a,b,n in TOPS]
    return d,w
def shot(folder,n,w,d,h,f,samples):
    # TURNS: from which side it is seen, 0 to 3. SMALL: the size of the picture, as a part of the usual one.
    turns=int(os.environ.get('TURNS','0'));PX=globals()['PX']*float(os.environ.get('SMALL','1'));BACK[0]=random.Random(n+' back') if turns else None
    reset();MATS.clear();TREES.clear();TOPS.clear();light(sun=3.1,skys=.85);m=more(P());R=random.Random(n);G=Geo();f(G,m,R);G.build()
    for _ in range(turns): w,d=turned(w,d)
    kind=os.environ.get('LAYER','') # lights, snow or leaves: only that, to lie over the usual picture
    flat=n.startswith('street');ground=ST+W if flat or n.startswith('front') else 0
    if not flat and not kind: bpy.ops.mesh.primitive_plane_add(size=1,location=(w/2,d/2,.19 if n.startswith('front') else .015));o=bpy.context.object;o.scale=(120,120,1);o.is_shadow_catcher=True
    e=math.radians(EL);r=math.sqrt(2)/2;lamp=bool(ground) and not flat
    x0,x1=0-ground,(w+d)*r+ground;extra=0 if flat else min(7,2+h*.22);x0-=extra+(.3 if not flat else 0);x1+=1.2;top=h*math.cos(e)+(d)*r*math.sin(e)+(ground*.8 if flat else 0)+.5;low=-w*r*math.sin(e)-(ground*1.45 if ground else 0)-.8
    rx,ry=round((x1-x0)*PX),round((top-low)*PX);a,b=(x0+x1)/2,(top+low)/2;right=V((r,r,0));up=V((-r*math.sin(e),r*math.sin(e),math.cos(e)))
    camera(tuple(right*a+up*b),1,rx,ry,elev=EL);bpy.context.scene.camera.data.ortho_scale=max(rx,ry)/PX
    p='%s/%s.png'%(folder,n)
    if kind: layer(kind)
    render(p,samples,film=True,exposure=.55)
    if kind:
        # Where the picture lies, from the lot's nearest left corner, in pixels of the usual size.
        cut=finish(p,kind=='lights',PX);k=globals()['PX']/PX
        json.dump(dict(cut=cut and [round(v,1) for v in((cut[0]+x0*PX)*k,(cut[1]-top*PX)*k,cut[2]*k,cut[3]*k)],roof=edges() if kind=='lights' else None),open('%s/%s.json'%(folder,n),'w'));return
    if extra: fade(p,extra*PX)
    json.dump(dict(w=rx,h=ry,x=round(-x0*PX,1),y=round(top*PX,1)),open('%s/%s.json'%(folder,n),'w'))
if __name__=='__main__':
    folder=os.path.abspath(sys.argv[1]);part,parts=int(sys.argv[2]),int(sys.argv[3]);os.makedirs(folder,exist_ok=True);names=sys.argv[4:] or sorted((n for n in T if os.environ.get('TURNS','0')=='0' or not n.startswith(('street','front'))),key=lambda n:-T[n][0]*T[n][1]*(T[n][2]+10));sm=int(os.environ.get('SAMPLES','48'))
    for i,n in enumerate(names):
        if i%parts!=part or (not sys.argv[4:] and os.path.exists('%s/%s.json'%(folder,n))): continue
        t=time.time();w,d,h,f=T[n];shot(folder,n,w,d,h,f,sm);print('DONE',n,round(time.time()-t,1),flush=True)
