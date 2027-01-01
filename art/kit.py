import bpy, math, os, random
from mathutils import Vector as V
def hexc(h,a=1):
    c=[int(h[i:i+2],16)/255 for i in (1,3,5)]
    return tuple((x/12.92 if x<=.04045 else ((x+.055)/1.055)**2.4) for x in c)+(a,)
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
MATS={}
def mat(name,col,rough=.8,metal=0,emit=0,noise=.0,nscale=.6,bump=0,brick=None,spec=.5,alpha=1,trans=0):
    if name in MATS: return MATS[name]
    m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF']
    c=hexc(col);b.inputs['Base Color'].default_value=c;b.inputs['Roughness'].default_value=rough;b.inputs['Metallic'].default_value=metal
    b.inputs['Specular IOR Level'].default_value=spec;b.inputs['Alpha'].default_value=alpha;b.inputs['Transmission Weight'].default_value=trans
    if emit: b.inputs['Emission Color'].default_value=c;b.inputs['Emission Strength'].default_value=emit
    src=None
    if brick or noise or bump:
        co=nt.nodes.new('ShaderNodeTexCoord');out='UV' if brick else 'Object'
        n=nt.nodes.new('ShaderNodeTexNoise');n.inputs['Scale'].default_value=nscale;n.inputs['Detail'].default_value=8;n.inputs['Roughness'].default_value=.65
        nt.links.new(co.outputs['Object'],n.inputs['Vector'])
        hsv=nt.nodes.new('ShaderNodeHueSaturation');mr=nt.nodes.new('ShaderNodeMapRange');mr.inputs['From Min'].default_value=.3;mr.inputs['From Max'].default_value=.7;mr.inputs['To Min'].default_value=1-noise;mr.inputs['To Max'].default_value=1+noise
        nt.links.new(n.outputs['Fac'],mr.inputs['Value']);nt.links.new(mr.outputs['Result'],hsv.inputs['Value']);hsv.inputs['Color'].default_value=c
        if brick:
            t=nt.nodes.new('ShaderNodeTexBrick');t.inputs['Scale'].default_value=1;t.inputs['Brick Width'].default_value=.42;t.inputs['Row Height'].default_value=.15;t.inputs['Mortar Size'].default_value=.016
            t.inputs['Color1'].default_value=c;t.inputs['Color2'].default_value=tuple(x*.62 for x in c[:3])+(1,);t.inputs['Mortar'].default_value=tuple(min(1,x*1.25+.05) for x in c[:3])+(1,)
            nt.links.new(co.outputs['UV'],t.inputs['Vector']);nt.links.new(t.outputs['Color'],hsv.inputs['Color'])
        nt.links.new(hsv.outputs['Color'],b.inputs['Base Color'])
        if bump:
            bp=nt.nodes.new('ShaderNodeBump');bp.inputs['Strength'].default_value=bump;nt.links.new(n.outputs['Fac'],bp.inputs['Height']);nt.links.new(bp.outputs['Normal'],b.inputs['Normal'])
    MATS[name]=m;return m
class Geo:
    def __init__(s): s.d={}
    def quad(s,m,a,b,c,d,uv=None):
        L=s.d.setdefault(m.name,(m,[],[],[]));i=len(L[1]);L[1].extend([a,b,c,d]);L[2].append((i,i+1,i+2,i+3));L[3].extend(uv or [(0,0),(1,0),(1,1),(0,1)])
    def box(s,m,x0,y0,z0,x1,y1,z1,bottom=False):
        w,d,h=x1-x0,y1-y0,z1-z0
        s.quad(m,(x0,y0,z0),(x1,y0,z0),(x1,y0,z1),(x0,y0,z1),[(x0,z0),(x1,z0),(x1,z1),(x0,z1)])
        s.quad(m,(x1,y0,z0),(x1,y1,z0),(x1,y1,z1),(x1,y0,z1),[(y0,z0),(y1,z0),(y1,z1),(y0,z1)])
        s.quad(m,(x1,y1,z0),(x0,y1,z0),(x0,y1,z1),(x1,y1,z1),[(x1,z0),(x0,z0),(x0,z1),(x1,z1)])
        s.quad(m,(x0,y1,z0),(x0,y0,z0),(x0,y0,z1),(x0,y1,z1),[(y1,z0),(y0,z0),(y0,z1),(y1,z1)])
        s.quad(m,(x0,y0,z1),(x1,y0,z1),(x1,y1,z1),(x0,y1,z1),[(x0,y0),(x1,y0),(x1,y1),(x0,y1)])
        if bottom: s.quad(m,(x0,y1,z0),(x1,y1,z0),(x1,y0,z0),(x0,y0,z0))
    def flat(s,m,x0,y0,x1,y1,z): s.quad(m,(x0,y0,z),(x1,y0,z),(x1,y1,z),(x0,y1,z),[(x0,y0),(x1,y0),(x1,y1),(x0,y1)])
    def cyl(s,m,x,y,z0,z1,r,n=20,r2=None):
        r2=r if r2 is None else r2;p=[(math.cos(2*math.pi*i/n),math.sin(2*math.pi*i/n)) for i in range(n+1)]
        for i in range(n):
            a,b=p[i],p[i+1];s.quad(m,(x+a[0]*r,y+a[1]*r,z0),(x+b[0]*r,y+b[1]*r,z0),(x+b[0]*r2,y+b[1]*r2,z1),(x+a[0]*r2,y+a[1]*r2,z1),[(i,z0),(i+1,z0),(i+1,z1),(i,z1)])
            if r2>0.01: s.quad(m,(x,y,z1),(x+a[0]*r2,y+a[1]*r2,z1),(x+b[0]*r2,y+b[1]*r2,z1),(x,y,z1))
    def build(s,name='g'):
        for k,(m,vs,fs,uv) in s.d.items():
            me=bpy.data.meshes.new(name+k);me.from_pydata(vs,[],fs);l=me.uv_layers.new()
            l.data.foreach_set('uv',[c for u in uv for c in u]);me.materials.append(m);me.update();o=bpy.data.objects.new(name+k,me);bpy.context.scene.collection.objects.link(o)
def P():
    # shared materials
    g=dict(
     redbrick=mat('redbrick','#9c4a35',.9,brick=1,noise=.16),brown=mat('brown','#6f4632',.9,brick=1,noise=.16),tan=mat('tan','#b58a5b',.9,brick=1,noise=.13),buff=mat('buff','#cbb083',.9,brick=1,noise=.12),
     lime=mat('lime','#cfc4aa',.75,noise=.10,nscale=.9),concrete=mat('concrete','#a9abab',.85,noise=.10,nscale=.8),dark=mat('dark','#33373d',.6,noise=.08),bluegray=mat('bluegray','#5d7890',.75,noise=.08),teal=mat('teal','#3f7f7c',.7,noise=.08),terra=mat('terra','#b9654a',.8,noise=.10),sage=mat('sage','#7f9676',.8,noise=.08),white=mat('white','#dedcd6',.7,noise=.05),
     trim=mat('trim','#d9d0bc',.7,noise=.06),frame=mat('frame','#23272c',.45),framew=mat('framew','#d8d5cc',.6),
     gd=mat('gd','#0d1a24',.06,spec=.9),gb=mat('gb','#2a4a60',.10,spec=.9),
     l1=mat('l1','#ffb765',.5,emit=1.5),l2=mat('l2','#ffcf94',.5,emit=.8),l3=mat('l3','#e9a45a',.5,emit=.45),shopl=mat('shopl','#ffc98a',.5,emit=1.7),
     cw=mat('cw','#6fa9d6',.05,metal=.85),cwg=mat('cwg','#64b3aa',.05,metal=.85),cwb=mat('cwb','#c39a68',.06,metal=.85),mull=mat('mull','#aab4bd',.35,metal=.7),mulld=mat('mulld','#3a3f46',.4,metal=.6),
     gravel=mat('gravel','#6b6c6e',.95,noise=.22,nscale=2.5),bitumen=mat('bitumen','#3d4046',.9,noise=.18,nscale=.7),copper=mat('copper','#5f9b88',.6,noise=.12),steel=mat('steel','#a4a9ae',.4,metal=.7),deck=mat('deck','#94683f',.7,noise=.15,nscale=1.5),wood=mat('wood','#7b5233',.8,noise=.2,nscale=2),
     asphalt=mat('asphalt','#2b2d31',.85,noise=.14,nscale=.5),walk=mat('walk','#8e8f8f',.9,noise=.10,nscale=.7),curb=mat('curb','#a6a6a3',.9),paint=mat('paint','#c9c9c4',.7,noise=.2,nscale=1.5),grass=mat('grass','#40663a',.95,noise=.3,nscale=.8),path=mat('path','#a8977a',.95,noise=.12,nscale=1),
     leaf=mat('leaf','#43702f',.7,noise=.35,nscale=1.2),leaf2=mat('leaf2','#5a7f36',.7,noise=.35,nscale=1.2),bark=mat('bark','#4a3a2d',.95),
     solar=mat('solar','#16304f',.12,spec=.9),black=mat('black','#17191c',.5),glassrail=mat('glassrail','#a9c9d8',.05,alpha=.28),
     navy=mat('navy','#22405e',.8),green=mat('green','#2c4a3a',.8),wine=mat('wine','#6b2a2c',.8),char=mat('char','#2a2c2f',.8))
    return g
FH=3.3
ADDED=set() # 'wide' for a side wing and 'pool' for a pool, set by tall.py
WORN=[False] # set by worn.py: some windows are dark or boarded up
BACK=[None] # set by city.py for a building that is seen from another side: a random generator for the windows on its back and left walls
TOPS=[] # the upper edge of every wall and where it looks, for the letters on a roof
MORE=[0] # floors that tall.py adds, for the parts that stand on a roof at a fixed height
def facade(G,m,R,o,u,n,ln,z0,fl,st,wall,fr,lit=.28,skip0=False):
    """detailed wall. o corner at base, u along (to viewer's right), n outward."""
    o=V(o);u=V(u);n=V(n);Z=V((0,0,1));TOPS.append((o+Z*(z0+fl*FH),o+u*ln+Z*(z0+fl*FH),n))
    def p(a,z,d=0): return tuple(o+u*a+Z*(z-0)+n*d)
    def q(mt,a0,a1,b0,b1,d=0,tilt=None):
        G.quad(mt,p(a0,b0,d),p(a1,b0,d),p(a1,b1,d+(tilt[1] if tilt else 0)),p(a0,b1,d+(tilt[1] if tilt else 0)),[(a0,b0),(a1,b0),(a1,b1),(a0,b1)])
    def bx(mt,a0,a1,b0,b1,d0,d1):
        q(mt,a0,a1,b0,b1,d1);G.quad(mt,p(a0,b1,d1),p(a1,b1,d1),p(a1,b1,d0),p(a0,b1,d0));G.quad(mt,p(a0,b0,d0),p(a1,b0,d0),p(a1,b0,d1),p(a0,b0,d1));G.quad(mt,p(a0,b0,d0),p(a0,b0,d1),p(a0,b1,d1),p(a0,b1,d0));G.quad(mt,p(a1,b0,d1),p(a1,b0,d0),p(a1,b1,d0),p(a1,b1,d1))
    def pane():
        r=R.random()
        if WORN[0]: return m['board'] if r<.07 else m['l3'] if r<.13 else m['gd'] if r<.8 else m['dusty']
        return m['l1'] if r<lit*.35 else m['l2'] if r<lit*.7 else m['l3'] if r<lit else m['gd'] if r<.72 else m['gb']
    if st in('cw','cwg','cwb'):
        nb=max(3,round(ln/1.6));w=ln/nb;mm=m['mulld'] if st=='cwb' else m['mull']
        for f in range(fl):
            for i in range(nb):
                r=R.random();mt=m['l2'] if r<lit*.22 else m['l3'] if r<lit*.4 else m[st]
                a0,a1=i*w,(i+1)*w;b0,b1=z0+f*FH+.45,z0+(f+1)*FH;t1=R.uniform(-.022,.022);t2=R.uniform(-.022,.022)
                G.quad(mt,p(a0,b0,0),p(a1,b0,t1),p(a1,b1,t1+t2),p(a0,b1,t2))
            bx(mm,0,ln,z0+f*FH,z0+f*FH+.45,0,.08)
        for i in range(nb+1): bx(mm,i*w-.05,i*w+.05,z0,z0+fl*FH,0,.16)
        return
    bay={'punch':2.5,'big':3.6,'ribbon':ln,'bal':3.2}[st];nb=max(1,round(ln/bay));w=ln/nb
    for f in range(1 if skip0 else 0,fl):
        zb=z0+f*FH
        for i in range(nb):
            a=i*w;ow={'punch':1.15,'big':2.5,'ribbon':ln-.9,'bal':2.2 if i%2==0 else 1.2}[st];lo={'punch':.95,'big':.75,'ribbon':1.0,'bal':.25 if i%2==0 else .95}[st];hi=2.85
            a0=a+(w-ow)/2;a1=a0+ow;D=-.28;wm=m[wall]
            q(wm,a,a0,zb,zb+FH);q(wm,a1,a+w,zb,zb+FH);q(wm,a0,a1,zb,zb+lo);q(wm,a0,a1,zb+hi,zb+FH)
            b0,b1=zb+lo,zb+hi
            G.quad(wm,p(a0,b0,0),p(a0,b0,D),p(a0,b1,D),p(a0,b1,0));G.quad(wm,p(a1,b0,D),p(a1,b0,0),p(a1,b1,0),p(a1,b1,D));G.quad(m['trim'],p(a0,b0,0),p(a1,b0,0),p(a1,b0,D),p(a0,b0,D));G.quad(wm,p(a0,b1,D),p(a1,b1,D),p(a1,b1,0),p(a0,b1,0))
            k=max(1,round(ow/1.15)) if st!='punch' else 1;pw=ow/k
            for j in range(k):
                q(pane(),a0+j*pw,a0+(j+1)*pw,b0,b1,D);bx(m[fr],a0+j*pw-.04,a0+j*pw+.05,b0,b1,D,D+.07)
            bx(m[fr],a1-.07,a1,b0,b1,D,D+.07);bx(m[fr],a0,a1,b1-.08,b1,D,D+.07);bx(m[fr],a0,a1,b0,b0+.07,D,D+.07)
            if st in('punch','big'): bx(m[fr],a0,a1,(b0+b1)/2-.035,(b0+b1)/2+.035,D,D+.08)
            if st=='punch' and wall in('redbrick','brown','tan','buff','terra','sage'): bx(m['trim'],a0-.14,a1+.14,b0-.18,b0,0,.12);bx(m['trim'],a0-.1,a1+.1,b1,b1+.28,0,.06)
            if st=='bal' and i%2==0:
                bx(m['concrete'],a0-.3,a1+.3,zb+.05,zb+.23,0,1.35);bx(m['glassrail'],a0-.28,a1+.28,zb+.28,zb+1.2,1.28,1.31);bx(m['frame'],a0-.3,a1+.3,zb+1.2,zb+1.26,1.25,1.33)
    if skip0:
        zb=z0;h=FH+.5;aw=m[skip0];nb=max(1,round(ln/4));w=ln/nb
        for i in range(nb):
            a=i*w;q(m['shopl'],a+.35,a+w-.35,zb+.55,zb+2.75,-.35);bx(m['dark'],a-.0,a+.35,zb,zb+FH,-.35,.04);bx(m['dark'],a+w-.35,a+w,zb,zb+FH,-.35,.04);bx(m['dark'],a+.35,a+w-.35,zb,zb+.55,-.35,-.02);bx(m['dark'],a+.35,a+w-.35,zb+2.75,zb+FH,-.35,.05)
            for j in (1,2): bx(m['frame'],a+.35+(w-.7)*j/3-.04,a+.35+(w-.7)*j/3+.04,zb+.55,zb+2.75,-.35,-.28)
            G.quad(aw,p(a+.2,zb+2.45,1.35),p(a+w-.2,zb+2.45,1.35),p(a+w-.2,zb+3.05,.05),p(a+.2,zb+3.05,.05));G.quad(aw,p(a+.2,zb+2.2,1.35),p(a+w-.2,zb+2.2,1.35),p(a+w-.2,zb+2.45,1.35),p(a+.2,zb+2.45,1.35))
def backs(G,m,x,y,w,d,z,fl,st,wall,fr='frame',lit=.28,shop=False,left=True):
    """The two walls that nobody sees from the usual side."""
    facade(G,m,BACK[0],(x+w,y+d,0),(-1,0,0),(0,1,0),w,z,fl,st,wall,fr,lit,shop)
    if left: facade(G,m,BACK[0],(x,y+d,0),(0,-1,0),(-1,0,0),d,z,fl,st,wall,fr,lit,shop)
def bldg(G,m,R,x,y,w,d,fl,st,wall,fr='frame',shop=None,roof='ac',top=0,rm='bitumen',lit=.28,z=0,door=False):
    H=fl*FH;x1,y1=x+w,y+d
    facade(G,m,R,(x,y,0),(1,0,0),(0,-1,0),w,z,fl,st,wall,fr,lit,shop);facade(G,m,R,(x1,y,0),(0,1,0),(1,0,0),d,z,fl,st,wall,fr,lit,shop)
    wm=m[wall] if st not in('cw','cwg','cwb') else m['mull']
    if BACK[0]: backs(G,m,x,y,w,d,z,fl,st,wall,fr,lit,shop)
    else: G.quad(wm,(x1,y1,z),(x,y1,z),(x,y1,z+H),(x1,y1,z+H),[(0,0),(w,0),(w,H),(0,H)]);G.quad(wm,(x,y1,z),(x,y,z),(x,y,z+H),(x,y1,z+H),[(0,0),(d,0),(d,H),(0,H)])
    T=z+H
    if st=='punch':
        G.box(m['trim'],x-.15,y-.15,T,x1+.15,y1+.15,T+.22,True);G.box(m['trim'],x-.4,y-.4,T+.22,x1+.4,y1+.4,T+.5,True)
        for k in range(int(w/.8)): G.box(m['trim'],x+.25+k*.8,y-.34,T-.12,x+.5+k*.8,y,T+.22,True)
        for k in range(int(d/.8)): G.box(m['trim'],x1,y+.25+k*.8,T-.12,x1+.34,y+.5+k*.8,T+.22,True)
        if BACK[0]:
            for k in range(int(w/.8)): G.box(m['trim'],x+.25+k*.8,y1,T-.12,x+.5+k*.8,y1+.34,T+.22,True)
            for k in range(int(d/.8)): G.box(m['trim'],x-.34,y+.25+k*.8,T-.12,x,y+.5+k*.8,T+.22,True)
        c=m['trim'];b=T+.5;e=.4
    else: c=m['mulld'] if st=='cwb' else m['mull'] if st in('cw','cwg') else m['concrete'];b=T;e=.06;G.box(c,x-e,y-e,T,x1+e,y1+e,T+.25,True);b=T+.25
    # parapet ring + roof surface
    t=.32;pz=b+.75
    for a in((x-e+.05,y-e+.05,x1+e-.05,y-e+.05+t),(x-e+.05,y1+e-.05-t,x1+e-.05,y1+e-.05),(x-e+.05,y-e+.05+t,x-e+.05+t,y1+e-.05-t),(x1+e-.05-t,y-e+.05+t,x1+e-.05,y1+e-.05-t)): G.box(wm if st=='punch' else c,a[0],a[1],b,a[2],a[3],pz)
    G.flat(m[rm],x,y,x1,y1,b+.05);rz=b+.05
    if door:
        a=y+d/2;G.box(m['trim'],x1,a-1.1,0,x1+.25,a+1.1,3.1);G.box(m['navy'],x1+.1,a-.65,.4,x1+.3,a+.65,2.7);G.box(m['l1'],x1+.1,a-.6,2.72,x1+.29,a+.6,2.95)
        for k in range(3): G.box(m['trim'],x1,a-1.2,0,x1+.6+(2-k)*.4,a+1.2,.16*(k+1))
        a=x+w/2;G.box(m['trim'],a-.9,y-.2,0,a+.9,y,3);G.box(m['navy'],a-.6,y-.25,.1,a+.6,y-.05,2.6)
    if top:
        i=1.6;bldg(G,m,R,x+i,y+i+.4,w-2*i,d-2*i-.4,top,st,wall,fr,None,roof,0,rm,lit,rz);return
    cx,cy=x+w/2,y+d/2
    def ac(ax,ay,s=1):
        G.box(m['steel'],ax,ay,rz+.25,ax+1.7*s,ay+1.2*s,rz+1.35*s);G.box(m['black'],ax+.1,ay+.1,rz,ax+1.6*s,ay+1.1*s,rz+.25);G.cyl(m['black'],ax+.85*s,ay+.6*s,rz+1.35*s,rz+1.42*s,.42*s)
    if roof!='none': G.box(m['white'] if st!='punch' else m[wall],x+.9,y1-3.9,rz,x+3.6,y1-1,rz+2.5);G.box(m['bitumen'],x+.8,y1-4,rz+2.5,x+3.7,y1-.9,rz+2.65);G.box(m['dark'],x+3.6,y1-3,rz,x+3.65,y1-2,rz+2)
    if roof=='ac':
        for k in range(max(1,int(w/5))): ac(cx-1+k*2.4,cy-2.6);ac(cx-.6+k*2.4,cy+.4,.8)
        G.box(m['steel'],x+1.2,cy-3.2,rz+.3,cx-1.4,cy-2.7,rz+.75)
    if roof=='tank':
        X,Y=cx+1.8,cy-.6
        for a,b2 in((-.9,-.9),(.9,-.9),(.9,.9),(-.9,.9)): G.box(m['black'],X+a-.09,Y+b2-.09,rz,X+a+.09,Y+b2+.09,rz+1.8)
        G.cyl(m['wood'],X,Y,rz+1.8,rz+4.4,1.4);G.cyl(m['bitumen'],X,Y,rz+4.4,rz+5.3,1.55,20,.02)
        for zz in(2.2,3,3.8): G.cyl(m['black'],X,Y,rz+zz,rz+zz+.07,1.43)
        ac(x+2,y+1.6,.8)
    if roof=='solar':
        for k in range(max(1,int((d-5)/2.1))):
            yy=y+1.3+k*2.1;G.quad(m['solar'],(x+1.4,yy,rz+.3),(x1-1.4,yy,rz+.3),(x1-1.4,yy+1.4,rz+1.05),(x+1.4,yy+1.4,rz+1.05))
            for j in range(1,int((w-2.8)/1.1)): G.box(m['steel'],x+1.4+j*1.1-.02,yy,rz+.3,x+1.4+j*1.1+.02,yy+.03,rz+.36)
    if roof=='deck':
        G.box(m['deck'],cx-.4,y+1,rz,x1-1,cy+1.6,rz+.18)
        for a in(0,1,2): G.box(m['dark'],cx+.3+a*1.9,y+1.3,rz+.18,cx+1.6+a*1.9,y+2,rz+.75);G.cyl(m['leaf2'],cx+.95+a*1.9,y+1.65,rz+.7,rz+1.5,.55,9,.35)
        G.box(m['white'],cx+1,cy-.6,rz+.18,cx+3.4,cy+.4,rz+.6)
TREES=[]
def tree_mesh(m,seed):
    R=random.Random(seed);vs=[];fs=[];mi=[];bl=[(R.uniform(-1,1),R.uniform(-1,1),R.uniform(3.4,5.4),R.uniform(1.1,1.7)) for _ in range(9)]
    for bx,by,bz,r in bl:
        for _ in range(420):
            d=V((R.gauss(0,1),R.gauss(0,1),R.gauss(0,1))).normalized()*r*(R.random()**.28);c=V((bx,by,bz))+d;a=V((R.gauss(0,1),R.gauss(0,1),R.gauss(0,1))).normalized()*.2;b=a.cross(V((R.random(),R.random(),R.random()))).normalized()*.15
            i=len(vs);vs+= [tuple(c-a),tuple(c+b),tuple(c+a),tuple(c-b)];fs.append((i,i+1,i+2,i+3));mi.append(0 if R.random()<.6 else 1)
    n=8
    for i in range(n):
        a,b=2*math.pi*i/n,2*math.pi*(i+1)/n;k=len(vs);vs+=[(.2*math.cos(a),.2*math.sin(a),0),(.2*math.cos(b),.2*math.sin(b),0),(.12*math.cos(b),.12*math.sin(b),4),(.12*math.cos(a),.12*math.sin(a),4)];fs.append((k,k+1,k+2,k+3));mi.append(2)
    me=bpy.data.meshes.new('tree');me.from_pydata(vs,[],fs)
    for k in('leaf','leaf2','bark'): me.materials.append(m[k])
    me.polygons.foreach_set('material_index',mi);return me
def tree(m,R,x,y,s=1):
    if not TREES:
        for k in range(4): TREES.append(tree_mesh(m,k))
    o=bpy.data.objects.new('t',R.choice(TREES));o.location=(x,y,.1);o.scale=(s,s,s*R.uniform(.9,1.15));o.rotation_euler=(0,0,R.uniform(0,6));bpy.context.scene.collection.objects.link(o)
CP=['#15171a','#c9ccce','#8b9198','#22364f','#5c1f22','#e4e3df']
def car(G,m,x,y,ax,ci):
    pm=mat('car%d'%ci,CP[ci],.18,metal=.3,spec=.8)
    def T(a,b): return (x+a,y+b) if ax=='x' else (x-b,y+a)
    def hexa(mt,l0,l1,w,z0,t0,t1,w2,z1):
        B=[(l0,-w,z0),(l1,-w,z0),(l1,w,z0),(l0,w,z0)];A=[(t0,-w2,z1),(t1,-w2,z1),(t1,w2,z1),(t0,w2,z1)];f=lambda p:(*T(p[0],p[1]),p[2]);B=[f(p) for p in B];A=[f(p) for p in A]
        G.quad(mt,*A)
        for i in range(4): j=(i+1)%4;G.quad(mt,B[i],B[j],A[j],A[i])
    hexa(pm,-2.25,2.25,.9,.3,-2.2,2.15,.86,.95);hexa(m['gd'],-1.7,1.1,.82,.95,-1.15,.45,.68,1.45);hexa(pm,-1.15,.45,.69,1.45,-1.1,.4,.66,1.49)
    for a in(-1.4,1.4):
        for b in(-.86,.86): hexa(m['black'],a-.33,a+.33,.1,.0,a-.33,a+.33,.1,.62) if False else G.box(m['black'],*[min(T(a-.32,b-.08)[k],T(a+.32,b+.08)[k]) for k in(0,1)],.02,*[max(T(a-.32,b-.08)[k],T(a+.32,b+.08)[k]) for k in(0,1)],.62)
    for b in(-.62,.62): c=T(2.25,b);G.box(m['l1'],c[0]-.12,c[1]-.12,.6,c[0]+.12,c[1]+.12,.78)
def camera(target,width,resx,resy,elev=35,az=-45,dist=400):
    e,a=math.radians(elev),math.radians(az);d=V((math.cos(e)*math.cos(a),math.cos(e)*math.sin(a),math.sin(e)));c=bpy.data.cameras.new('c');c.type='ORTHO';c.ortho_scale=width if resx>=resy else width*resy/resx;c.clip_end=2000
    o=bpy.data.objects.new('c',c);o.location=V(target)+d*dist;o.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler();s=bpy.context.scene;s.collection.objects.link(o);s.camera=o;s.render.resolution_x=resx;s.render.resolution_y=resy;bpy.context.view_layer.update();return o
def project(cam,p,css_w):
    from bpy_extras.object_utils import world_to_camera_view as w
    s=bpy.context.scene;c=w(s,cam,V(p));return round(c.x*css_w,1),round((1-c.y)*css_w*s.render.resolution_y/s.render.resolution_x,1)
def light(sun=2.6,sunc='#ffd2a1',elev=30,az=18,sky='#6f93bd',skys=.55,ang=3):
    w=bpy.data.worlds.new('w');bpy.context.scene.world=w;w.use_nodes=True;nt=w.node_tree;bg=nt.nodes['Background'];bg.inputs['Strength'].default_value=skys
    # vertical sky gradient so that glass has something to reflect
    tc=nt.nodes.new('ShaderNodeTexCoord');sp=nt.nodes.new('ShaderNodeSeparateXYZ');cr=nt.nodes.new('ShaderNodeValToRGB');nt.links.new(tc.outputs['Generated'],sp.inputs[0]);nt.links.new(sp.outputs[2],cr.inputs[0]);nt.links.new(cr.outputs[0],bg.inputs[0])
    e=cr.color_ramp.elements;e[0].position=0;e[0].color=hexc('#2a3442');e[1].position=1;e[1].color=hexc(sky);x=e.new(.03);x.color=hexc('#f0b98a');x=e.new(.22);x.color=hexc('#9fb6cc')
    l=bpy.data.lights.new('s','SUN');l.energy=sun;l.color=hexc(sunc)[:3];l.angle=math.radians(ang);o=bpy.data.objects.new('s',l);ee,aa=math.radians(elev),math.radians(az);d=V((math.cos(ee)*math.cos(aa),math.cos(ee)*math.sin(aa),math.sin(ee)));o.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler();bpy.context.scene.collection.objects.link(o)
def render(path,samples=96,film=False,exposure=0,look='AgX - Medium High Contrast'):
    s=bpy.context.scene;s.render.engine='CYCLES';c=s.cycles;c.device='CPU';c.samples=samples;c.use_adaptive_sampling=True;c.adaptive_threshold=.03;c.use_denoising=True;c.denoiser='OPENIMAGEDENOISE';c.max_bounces=6;c.sample_clamp_indirect=4
    s.view_settings.view_transform='AgX';s.view_settings.look=look;s.view_settings.exposure=exposure;s.render.film_transparent=film;s.render.image_settings.file_format='PNG';s.render.image_settings.color_mode='RGBA' if film else 'RGB';s.render.filepath=path;bpy.ops.render.render(write_still=True)

# ---- Layers -----------------------------------------------------------------------------------------------------------
# A layer lies over the usual picture of a building: its lights at night, snow, or its leaves in one light color that the game tints.
LIGHTS={'l1':4.0,'l2':2.6,'l3':1.8,'shopl':3.4}
GLOW={} # the color of other lights, by their material: the neon of casino_buildings.py
OPEN=('glassrail',) # one can see through these
AT_NIGHT={'gd':.34,'gb':.30,'cw':.30,'cwg':.30,'cwb':.30,'cwd':.30} # the part of the dark windows that is lit as well
BARE=('asphalt','paint','water','pool','gd','gb','cw','cwg','cwb','cwd','l1','l2','l3','shopl','black','glassrail','net','solar') # no snow stays on these
def layer(kind):
    """Shows only what belongs to a layer, and cuts out everything that stands in front of it."""
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        nt=m.node_tree;n=nt.nodes;out=next(x for x in n if x.type=='OUTPUT_MATERIAL');old=n['Principled BSDF'] if 'Principled BSDF' in n else None
        for l in list(out.inputs[0].links): nt.links.remove(l)
        hole=n.new('ShaderNodeHoldout') if m.name not in OPEN else n.new('ShaderNodeBsdfTransparent');shown=None;part=None
        if kind=='lights':
            if m.name in LIGHTS: shown=n.new('ShaderNodeEmission');shown.inputs[0].default_value=hexc({'l2':'#ffd9a0','headlight':'#fff0d8','taillight':'#ff3020',**GLOW}.get(m.name,'#ffc070'));shown.inputs[1].default_value=LIGHTS[m.name]*.3
            elif m.name in AT_NIGHT:
                shown=n.new('ShaderNodeEmission');shown.inputs[0].default_value=hexc('#ffc983');shown.inputs[1].default_value=.7;g=n.new('ShaderNodeNewGeometry');c=n.new('ShaderNodeMath');c.operation='LESS_THAN';c.inputs[1].default_value=AT_NIGHT[m.name]*(.3 if WORN[0] else 1);nt.links.new(g.outputs['Random Per Island'],c.inputs[0]);part=c.outputs[0]
        elif kind=='leaves':
            if m.name.startswith('leaf'): shown=n.new('ShaderNodeBsdfDiffuse');shown.inputs[0].default_value=(.75,.75,.75,1) if m.name=='leaf' else (.55,.55,.55,1)
        elif kind=='snow' and m.name not in BARE:
            shown=n.new('ShaderNodeBsdfDiffuse');shown.inputs[0].default_value=(.86,.9,.96,1);g=n.new('ShaderNodeNewGeometry');z=n.new('ShaderNodeSeparateXYZ');nt.links.new(g.outputs['Normal'],z.inputs[0])
            r=n.new('ShaderNodeMapRange');r.inputs['From Min'].default_value=.45;r.inputs['From Max'].default_value=.7;r.inputs['To Max'].default_value=.7 if m.name.startswith('leaf') else .62 if m.name in('walk','curb','path','deck') else .94;nt.links.new(z.outputs[2],r.inputs['Value']);part=r.outputs[0]
        if shown and part:
            mix=n.new('ShaderNodeMixShader');nt.links.new(part,mix.inputs[0]);nt.links.new(hole.outputs[0],mix.inputs[1]);nt.links.new(shown.outputs[0],mix.inputs[2]);shown=mix
        nt.links.new((shown or hole).outputs[0],out.inputs[0])
def finish(path,shine,px):
    """Lets light spread a little around what is lit, and cuts off everything empty. Gives back what is left of the picture: left, top, width and height, or None."""
    import numpy as np
    im=bpy.data.images.load(path);w,h=im.size;a=np.array(im.pixels[:],dtype=np.float32).reshape(h,w,4);bpy.data.images.remove(im)
    if shine:
        def blur(x,s):
            k=np.exp(-np.arange(-3*s,3*s+1)**2/(2*s*s)).astype(np.float32);k/=k.sum()
            for ax in(0,1): x=np.apply_along_axis(lambda v:np.convolve(v,k,'full')[3*s:3*s+len(v)],ax,x)
            return x
        p=a.copy();p[...,:3]*=p[...,3:];halo=blur(p,max(1,round(px*.35)))*.55+blur(p,max(2,round(px*1.4)))*.5;rest=1-p[...,3:];al=p[...,3:]+halo[...,3:]*rest;co=p[...,:3]+halo[...,:3]*rest
        a=np.concatenate([np.where(al>1e-4,co/np.maximum(al,1e-4),0),np.clip(al,0,1)],-1)
    seen=a[...,3]>.02
    if not seen.any(): os.remove(path);return None
    ys,xs=np.where(seen.any(1))[0],np.where(seen.any(0))[0];y0,y1,x0,x1=ys[0],ys[-1]+1,xs[0],xs[-1]+1;c=np.clip(a[y0:y1,x0:x1],0,1)
    out=bpy.data.images.new('cut',x1-x0,y1-y0,alpha=True);out.pixels=c.ravel().tolist();out.filepath_raw=path;out.file_format='PNG';out.save();bpy.data.images.remove(out)
    return int(x0),int(h-y1),int(x1-x0),int(y1-y0)
def edges():
    """Where letters can stand on the roof: the front edges of the highest part on the viewer's left and right, as x, y, x, y and height."""
    bpy.context.view_layer.update();found=[]
    for face in((0,-1),(1,0)):
        best=None
        for a,b,n in TOPS:
            if n.x*face[0]+n.y*face[1]<.9: continue
            key=(round(a.z,1),round((b-a).length,1),-(a.y if face[1] else -a.x))
            if best is None or key>best[0]: best=(key,a,b)
        found.append([round(v,2) for v in(best[1].x,best[1].y,best[2].x,best[2].y,best[1].z)] if best else None)
    return found
