# Low ranch houses and a ranch with a barn and animals. city.py adds them to its list. Measures are in meters, as everywhere in these scripts.
from kit import *
from city import *
def mats(m):
    m['barn']=mat('barn','#8c2f26',.85,noise=.14,nscale=.9);m['plank']=mat('plank','#7a664e',.9,noise=.22,nscale=1.4);m['tin']=mat('tin','#9aa1a6',.4,metal=.5,noise=.12,nscale=.7);m['rust']=mat('rust','#8a5b41',.7,metal=.2,noise=.25,nscale=.8)
    m['pasture']=mat('pasture','#6f7a3c',.95,noise=.24,nscale=.6);m['yard']=mat('yard','#9a7f5c',.98,noise=.2,nscale=.8);m['straw']=mat('straw','#c9a550',.95,noise=.2,nscale=3);m['rail']=mat('rail','#8d7350',.9,noise=.15,nscale=2);m['fieldstone']=mat('fieldstone','#9b8f7e',.9,brick=1,noise=.25)
    m['bay']=mat('bay','#5a3420',.6,noise=.1);m['cream']=mat('cream','#c7b08a',.6,noise=.08);m['mane']=mat('mane','#1d1613',.7);m['cow']=mat('cow','#7a3a22',.75,noise=.12);m['cowb']=mat('cowb','#24201e',.7,noise=.1);m['muzzle']=mat('muzzle','#d8d0c2',.7)
    return m
def rails(G,m,x0,y0,x1,y1,mt='rail',z=.2,step=2.4,h=1.25,gap=None):
    """A split-rail fence along one line. gap: where along it nothing stands."""
    ln=abs(x1-x0)+abs(y1-y0);n=max(1,round(ln/step));ax=abs(x1-x0)>abs(y1-y0);A=(min(x0,x1),min(y0,y1))
    for k in range(n+1):
        t=ln*k/n
        if gap and gap[0]<t<gap[1]: continue
        x,y=(A[0]+t,A[1]) if ax else (A[0],A[1]+t)
        # two fences share their corner post
        if (round(x,1),round(y,1)) in G.posts: continue
        G.posts.add((round(x,1),round(y,1)));G.box(m[mt],x-.09,y-.09,z,x+.09,y+.09,z+h)
    for a,b in ([(0,ln)] if not gap else [(0,gap[0]),(gap[1],ln)]):
        for q in(.38,.72,1.06):
            if ax: G.box(m[mt],A[0]+a,A[1]-.04,z+q-.06,A[0]+b,A[1]+.04,z+q+.06)
            else: G.box(m[mt],A[0]-.04,A[1]+a,z+q-.06,A[0]+.04,A[1]+b,z+q+.06)
def egg(G,mt,c,r,turn=0,tip=0,n=12,k=7):
    ca,sa,ct,st=math.cos(turn),math.sin(turn),math.cos(tip),math.sin(tip)
    def p(i,j):
        a=2*math.pi*i/n;b=math.pi*j/k-math.pi/2;x,y,z=r[0]*math.cos(b)*math.cos(a),r[1]*math.cos(b)*math.sin(a),r[2]*math.sin(b)
        x,z=x*ct-z*st,x*st+z*ct;return (c[0]+x*ca-y*sa,c[1]+x*sa+y*ca,c[2]+z)
    for i in range(n):
        for j in range(k): G.quad(mt,p(i,j),p(i+1,j),p(i+1,j+1),p(i,j+1))
def animal(G,m,x,y,turn,body,horse=True,grazing=False,z=.2):
    ca,sa=math.cos(turn),math.sin(turn);w=lambda a,b,c:(x+a*ca-b*sa,y+a*sa+b*ca,z+c);leg=1.0 if horse else .72;B=m[body]
    egg(G,B,w(0,0,leg+.42),(.95,.36,.44),turn);egg(G,B,w(.55,0,leg+.45),(.46,.35,.46),turn);egg(G,B,w(-.6,0,leg+.48),(.46,.37,.45),turn)
    for a in(-.72,.66):
        for b in(-.2,.2): c=w(a,b,0);G.cyl(B if horse else B,c[0],c[1],z,z+leg+.3,.075,8,.12)
    if horse:
        up=-.75 if grazing else .85;egg(G,B,w(1.15,0,leg+.42+up*.55),(.62,.17,.24),turn,up);h=w(1.55,0,leg+.42+up*1.05);egg(G,B,h,(.36,.13,.15),turn,-.6 if not grazing else -1.1);egg(G,m['mane'],w(1.02,0,leg+.62+up*.6),(.6,.06,.2),turn,up);egg(G,m['mane'],w(-1.08,0,leg+.2),(.1,.1,.5),turn)
    else:
        up=-.55 if grazing else .2;egg(G,B,w(1.0,0,leg+.4+up*.4),(.4,.2,.26),turn,up);egg(G,B,w(1.36,0,leg+.42+up*.9),(.3,.17,.2),turn,-.4);egg(G,m['muzzle'],w(1.56,0,leg+.32+up*.9),(.12,.13,.14),turn);egg(G,m['mane'],w(-1.0,0,leg+.2),(.05,.05,.45),turn)
def low(G,m,R,x,y,w,d,wall,roof,fl=1,rise=1.7,z=.2,over=.9,lit=.45,along='x'):
    facade(G,m,R,(x,y,0),(1,0,0),(0,-1,0),w,z,fl,'big',wall,'framew',lit);facade(G,m,R,(x+w,y,0),(0,1,0),(1,0,0),d,z,fl,'punch',wall,'framew',lit)
    if BACK[0]: backs(G,m,x,y,w,d,z,fl,'punch',wall,'framew',lit)
    H=z+fl*FH;G.flat(m['bitumen'],x,y,x+w,y+d,H-.05);gable(G,m,x,y,x+w,y+d,H,rise,roof,wall,over=over,along=along);return H
def porch(G,m,x0,x1,y,dp,roof,z=.2,h=2.75):
    G.box(m['deck'],x0,y-dp,z,x1,y,z+.28);n=max(2,round((x1-x0)/2.6))
    for k in range(n+1): a=x0+.1+(x1-x0-.35)*k/n;G.box(m['trim'],a,y-dp+.08,z+.28,a+.16,y-dp+.24,z+h)
    G.quad(m[roof],(x0-.3,y-dp-.35,z+h),(x1+.3,y-dp-.35,z+h),(x1+.3,y+.1,z+h+.75),(x0-.3,y+.1,z+h+.75),[(x0,0),(x1,0),(x1,dp),(x0,dp)]);G.box(m['trim'],x0-.3,y-dp-.4,z+h-.14,x1+.3,y-dp-.3,z+h+.04)
    G.quad(m['trim'],(x1+.3,y-dp-.35,z+h-.1),(x1+.3,y+.1,z+h-.1),(x1+.3,y+.1,z+h+.75),(x1+.3,y-dp-.35,z+h))
    a=(x0+x1)/2;G.box(m['navy'],a-.55,y-.1,z+.28,a+.55,y+.03,z+2.45);G.box(m['l1'],a+.8,y-.1,z+1.8,a+1,y,z+2.1);G.box(m['wood'],x0+.8,y-1.1,z+.55,x0+2.3,y-.6,z+.68);G.box(m['wood'],x0+.8,y-.62,z+.55,x0+2.3,y-.55,z+1.15)
def pickup(G,m,x,y,ax,ci):
    pm=mat('car%d'%ci,CP[ci],.18,metal=.3,spec=.8)
    def b(mt,a0,b0,z0,a1,b1,z1): G.box(mt,*((x+a0,y+b0,z0,x+a1,y+b1,z1) if ax=='x' else (x+b0,y+a0,z0,x+b1,y+a1,z1)))
    b(pm,-2.7,-.95,.4,2.7,.95,1.0);b(pm,-.6,-.9,1.0,1.2,.9,1.85);b(m['gd'],-.62,-.8,1.2,1.24,.8,1.7);b(m['gd'],-.4,-.93,1.2,1.0,.93,1.7);b(pm,-2.7,-.95,1.0,-.6,-.85,1.3);b(pm,-2.7,.85,1.0,-.6,.95,1.3);b(m['black'],-2.6,-.84,1.0,-.65,.84,1.04)
    for q in(-1.75,1.75): b(m['black'],q-.4,-1.0,.02,q+.4,1.0,.8)
def ranch_house(G,m,R,k):
    mats(m);G.posts=set();w,d=BK,L;base(G,m,w,d,'grass');wall,roof,front=[('redbrick','shingle','clap'),('clap','tin','fieldstone'),('buff','tile','buff')][k];more=MORE[0]
    H=low(G,m,R,3.4,6.6,14.6,6.4,wall,roof,1+more);low(G,m,R,13.2,4.4,5.6,8.2,front,roof,1,1.75,along='y',lit=.6)
    porch(G,m,3.6,13.0,6.6,2.0,roof)
    G.box(m['fieldstone' if k!=0 else 'redbrick'],7.2,11.2,H,8.5,12.2,H+2.9);G.box(m['dark'],7.1,11.1,H+2.9,8.6,12.3,H+3.05)
    # garage and drive
    G.box(m[wall],18.8,7,.2,24.6,12.6,3.0);gable(G,m,18.8,7,24.6,12.6,3.0,1.25,roof,wall,over=.5,along='x');G.box(m['white'],19.3,6.92,.2,24.1,7,2.5)
    for q in(.7,1.25,1.85): G.box(m['trim'],19.3,6.88,.2+q,24.1,6.92,.24+q)
    G.box(m['walk'],19.2,.4,.2,24.2,6.9,.25);pickup(G,m,21.7,3.8,'y',[3,4,1][k]);G.box(m['path'],7.7,.4,.2,8.9,4.6,.25)
    if 'wide' in ADDED: low(G,m,R,24.7,5.6,3.6,7.4,wall,roof,1,1.1,over=.4,along='y',lit=.7)
    if 'pool' in ADDED: grand_mats(m);G.box(m['deck'],10.2,1.0,.1,17.6,4.0,.32);G.box(m['marble'],10.8,1.4,.2,17,3.6,.38);G.flat(m['pool'],11,1.6,16.8,3.4,.4)
    rails(G,m,.6,.6,w-.6,.6,gap=(6.8,8.6) if k==1 else None) if k!=2 else None
    if k!=2: rails(G,m,w-.6,.6,w-.6,d-.6)
    if k!=2 and BACK[0]: rails(G,m,.6,d-.6,w-.6,d-.6);rails(G,m,.6,.6,.6,d-.6)
    if 'pool' not in ADDED: tree(m,R,15.6,2.2,.62)
    tree(m,R,1.9,3.0,.8);tree(m,R,1.8,12.4,.95)
    if 'wide' not in ADDED: tree(m,R,27,11.4,.9);tree(m,R,27.2,4.4,.55)
    for q in range(5): egg(G,m['leaf'],(13.7+q*1.05,3.95,.45),(.5,.42,.42),n=9,k=5)
def barn(G,m,x,y,w,d,h,wall,roof,z=.2):
    # a gambrel roof, open to the viewer's left
    M=m[wall];G.box(M,x,y,z,x+w,y+d,h)
    for k in range(int(d/.75)): G.box(M,x+w,y+k*.75,z,x+w+.04,y+k*.75+.3,h)
    for k in range(int(w/.75)): G.box(M,x+k*.75,y-.04,z,x+k*.75+.3,y,h)
    c=x+w/2;P=[(x-.35,h-.25),(x+w*.17,h+w*.27),(c,h+w*.42),(x+w-w*.17,h+w*.27),(x+w+.35,h-.25)]
    for (a,za),(b,zb) in zip(P,P[1:]):
        G.quad(m[roof],(a,y-.5,za+.12),(b,y-.5,zb+.12),(b,y+d+.5,zb+.12),(a,y+d+.5,za+.12),[(0,0),(0,3),(d,3),(d,0)]);G.quad(m['white'],(a,y-.5,za-.1),(b,y-.5,zb-.1),(b,y-.5,zb+.14),(a,y-.5,za+.14))
        G.quad(M,(max(x,a),y,h),(min(x+w,b),y,h),(min(x+w,b),y,zb),(max(x,a),y,za),[(a,h),(b,h),(b,zb),(a,za)])
        if BACK[0]: G.quad(M,(max(x,a),y+d,h),(min(x+w,b),y+d,h),(min(x+w,b),y+d,zb),(max(x,a),y+d,za),[(a,h),(b,h),(b,zb),(a,za)]);G.quad(m['white'],(a,y+d+.5,za-.1),(b,y+d+.5,zb-.1),(b,y+d+.5,zb+.14),(a,y+d+.5,za+.14))
    a,b=c-1.7,c+1.7;G.box(m['white'],a-.2,y-.1,z,b+.2,y-.03,3.9);G.box(M,a,y-.14,z,b,y-.09,3.7)
    for u,v in((a,c-.06),(c+.06,b)):
        for t in range(14): s=t/14;X=u+(v-u)*s;Z=z+.1+3.4*s;G.box(m['white'],X,y-.18,Z,X+.2,y-.13,Z+.34);G.box(m['white'],X,y-.18,3.5-3.4*s,X+.2,y-.13,3.5-3.4*s+.34)
        for t in((u,u+.14),(v-.14,v)): G.box(m['white'],t[0],y-.18,z,t[1],y-.13,3.7)
        G.box(m['white'],u,y-.18,z+1.65,v,y-.13,z+1.82)
    G.box(m['white'],c-.95,y-.1,h+.35,c+.95,y-.03,h+2.15);G.box(m['l3'],c-.75,y-.14,h+.5,c+.75,y-.09,h+2);G.box(m['white'],c-.05,y-.17,h+.5,c+.05,y-.13,h+2)
    for k in range(int((d-1)/3)): G.box(m['white'],x+w,y+1.2+k*3,1.7,x+w+.08,y+2.5+k*3,2.8);G.box(m['l3'] if k%2 else m['gd'],x+w+.02,y+1.35+k*3,1.82,x+w+.11,y+2.35+k*3,2.68)
    if BACK[0]:
        for k in range(int(d/.75)): G.box(M,x-.04,y+k*.75,z,x,y+k*.75+.3,h)
        for k in range(int(w/.75)): G.box(M,x+k*.75,y+d,z,x+k*.75+.3,y+d+.04,h)
        for k in range(int((d-1)/3)): G.box(m['white'],x-.08,y+1.2+k*3,1.7,x,y+2.5+k*3,2.8);G.box(m['l3'] if k%2 else m['gd'],x-.11,y+1.35+k*3,1.82,x-.02,y+2.35+k*3,2.68)
        G.box(m['white'],c-1.5,y+d+.03,z,c+1.5,y+d+.1,3.5);G.box(M,c-1.35,y+d+.09,z,c+1.35,y+d+.14,3.35);G.box(m['white'],c-.06,y+d+.1,z,c+.06,y+d+.18,3.35);G.box(m['white'],c-.95,y+d+.03,h+.35,c+.95,y+d+.1,h+2.15);G.box(m['l3'],c-.75,y+d+.09,h+.5,c+.75,y+d+.14,h+2)
    t=P[2][1];G.box(m['white'],c-.6,y+d/2-.6,t-.2,c+.6,y+d/2+.6,t+1.1);G.cyl(m[roof],c,y+d/2,t+1.1,t+1.9,.95,4,.02)
def windmill(G,m,x,y,h=9.5,z=.2):
    S=m['steel']
    for a,b in((-1,-1),(1,-1),(1,1),(-1,1)):
        for t in range(12): s=t/12;r=1.05*(1-s)+.16*s;r2=1.05*(1-s-1/12)+.16*(s+1/12);G.quad(S,(x+a*r-.06,y+b*r-.06,z+h*s),(x+a*r+.06,y+b*r+.06,z+h*s),(x+a*r2+.06,y+b*r2+.06,z+h*(s+1/12)),(x+a*r2-.06,y+b*r2-.06,z+h*(s+1/12)))
    for t in range(1,6): s=t/6;r=1.05*(1-s)+.16*s;Z=z+h*s;G.box(S,x-r,y-r-.03,Z,x+r,y-r+.03,Z+.07);G.box(S,x+r-.03,y-r,Z,x+r+.03,y+r,Z+.07)
    c=(x+.35,y-.35,z+h+.3);u=(.7,.7,0)
    for t in range(16):
        a=2*math.pi*t/16;b=a+.26
        P=lambda an,r:(c[0]+u[0]*math.cos(an)*r,c[1]+u[1]*math.cos(an)*r,c[2]+math.sin(an)*r);G.quad(m['tin'],P(a,.35),P(b,.35),P(b,1.55),P(a,1.55))
    G.quad(m['tin'],(x-.4,y+.4,z+h+.1),(x-1.5,y+1.5,z+h-.2),(x-1.5,y+1.5,z+h+.9),(x-.4,y+.4,z+h+.5))
def bale(G,m,x,y,z=.2,r=.62,w=1.15):
    n=16
    for i in range(n):
        a,b=2*math.pi*i/n,2*math.pi*(i+1)/n;p=lambda q,X:(X,y+r*math.cos(q),z+r+r*math.sin(q));G.quad(m['straw'],p(a,x),p(a,x+w),p(b,x+w),p(b,x));G.quad(m['straw'],(x+w,y,z+r),p(a,x+w),p(b,x+w),(x+w,y,z+r));G.quad(m['straw'],(x,y,z+r),p(b,x),p(a,x),(x,y,z+r))
def ranch(G,m,R,k):
    mats(m);G.posts=set();w=BK;base(G,m,w,w,'pasture');G.box(m['yard'],1,.4,.1,w-1,14.6,.23);G.box(m['yard'],13.4,14.6,.1,w-1,17,.23);G.box(m['grass'],1.2,1.2,.1,14.4,13.2,.25)
    wall,roof,bw,br,rl=[('clap','shingle','barn','tin','white'),('fieldstone','rust','plank','rust','rail')][k];more=MORE[0]
    H=low(G,m,R,2.4,6.4,10.8,6.2,wall,roof,1+more,1.8);porch(G,m,2.6,13,6.4,2.1,roof);G.box(m['fieldstone' if k else 'redbrick'],4.4,11,H,5.6,12,H+3)
    if 'wide' in ADDED: low(G,m,R,13.2,7.2,3.0,5.4,wall,roof,1,1.2,over=.4,along='y',lit=.7)
    if 'pool' in ADDED: grand_mats(m);G.box(m['deck'],3.4,1.3,.1,12.4,3.9,.34);G.box(m['marble'],4,1.7,.2,11.8,3.5,.4);G.flat(m['pool'],4.2,1.9,11.6,3.3,.42)
    barn(G,m,17.6,16.4,9.8,11.4,5.0,bw,br)
    # the paddock
    f=lambda *a,**q:rails(G,m,*a,mt=rl,**q);f(1.2,14.6,16.4,14.6);f(16.4,14.6,16.4,w-1);f(1.2,w-1,16.4,w-1);f(1.2,14.6,1.2,w-1);G.box(m['steel'],12.6,15.6,.2,15.4,16.5,.75);G.box(m['water'],12.7,15.7,.7,15.3,16.4,.77)
    if k==0: animal(G,m,4.4,18.6,.3,'bay');animal(G,m,9.4,17.4,-.5,'cream',grazing=True);animal(G,m,11.2,22.4,2.6,'cowb');animal(G,m,5.6,24.0,-.9,'bay',grazing=True)
    else:
        for x,y,t,c,g in((3.6,17.4,.2,'cow',0),(7.6,19.6,-.6,'cowb',1),(11.6,18.6,2.7,'cow',1),(5,23.6,.8,'cowb',0),(9.6,24.6,-.3,'cow',1),(13.4,22.6,-1.2,'cow',0)): animal(G,m,x,y,t,c,False,bool(g))
    pickup(G,m,18.6,7.6,'y',4 if k==0 else 3);windmill(G,m,25.4,11.4)
    for x,y in((23.4,2.6),(25.0,2.6),(26.6,2.6),(24.2,4.2),(25.8,4.2)): bale(G,m,x-.6,y)
    bale(G,m,23.6,3.4,1.3);G.box(m['dirt'],19.9,14.6,.2,25,16.3,.25)
    f(.7,.7,w-.7,.7,gap=(15.2,20.6));f(w-.7,.7,w-.7,15.6)
    if BACK[0]: f(.7,.7,.7,14.6)
    for x in(15.2,20.6): G.box(m['rail'],x-.16,.5,.2,x+.16,.9,4.4)
    G.box(m['rail'],14.6,.55,4.2,21.2,.85,4.55);G.box(m['plank'],16.6,.6,3.4,19.2,.72,4.1)
    tree(m,R,1.9,12.9,1.0);tree(m,R,14.9,3.4,.62);tree(m,R,27.4,14.2,.8) if k else None;tree(m,R,2,4,.5)
for k in range(3): add('ranch_house-%d'%k,BK,L,8,lambda G,m,R,k=k:ranch_house(G,m,R,k))
for k in range(2): add('ranch-%d'%k,BK,BK,13,lambda G,m,R,k=k:ranch(G,m,R,k))
if __name__=='__main__':
    # Usage: ranch.py <folder> <part> <parts> [names...]
    import sys,os,time
    folder=os.path.abspath(sys.argv[1]);part,parts=int(sys.argv[2]),int(sys.argv[3]);os.makedirs(folder,exist_ok=True);names=sys.argv[4:] or [n for n in T if n.startswith('ranch')]
    for i,n in enumerate(names):
        if i%parts==part and (sys.argv[4:] or not os.path.exists('%s/%s.json'%(folder,n))): t=time.time();w,d,h,f=T[n];shot(folder,n,w,d,h,f,int(os.environ.get('SAMPLES','48')));print('DONE',n,round(time.time()-t,1),flush=True)
