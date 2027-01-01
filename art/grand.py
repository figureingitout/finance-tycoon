# Large and luxurious buildings. city.py adds them to its list. Measures are in meters, as everywhere in these scripts.
from kit import *
from city import *
def mats(m):
    m['marble']=mat('marble','#e6e0d2',.45,noise=.05,nscale=.7);m['stone']=mat('stone','#b9a98a',.8,noise=.12,nscale=.8);m['brass']=mat('brass','#b98b45',.3,metal=.8)
    m['pool']=mat('pool','#2f9fb8',.06,noise=.08,nscale=.6,bump=.15,spec=.8);m['hedge']=mat('hedge','#2f5328',.9,noise=.35,nscale=2.4);m['lawn']=mat('lawn','#4a7540',.95,noise=.16,nscale=.5)
    m['pave']=mat('pave','#b7a88c',.9,noise=.12,nscale=1.1);m['slated']=mat('slated','#36414d',.7,brick=1,noise=.16);m['cwd']=mat('cwd','#3f5f80',.05,metal=.85);return m
def hip(G,mt,x0,y0,x1,y1,z,h,o=.7,flat=0,trim=None):
    # a roof that slopes on all four sides, with a level part on top if flat is above zero
    a,b,c,d=x0-o,y0-o,x1+o,y1+o;s=min(c-a,d-b)/2*(1-flat);p,q,r,t=a+s,b+s,c-s,d-s
    if r<p: p=r=(a+c)/2
    if t<q: q=t=(b+d)/2
    if trim: G.box(trim,a,b,z-.25,c,d,z+.02,True)
    A=[(a,b,z),(c,b,z),(c,d,z),(a,d,z)];B=[(p,q,z+h),(r,q,z+h),(r,t,z+h),(p,t,z+h)];ln=[c-a,d-b,c-a,d-b]
    for i in range(4): j=(i+1)%4;G.quad(mt,A[i],A[j],B[j],B[i],[(0,0),(ln[i],0),(ln[i]-s,s*1.2),(s,s*1.2)])
    G.quad(mt,*B)
def dormer(G,m,x,y,z,ax,roof):
    # a small window in the roof, looking to the viewer's left (y) or right (x)
    if ax=='y':
        G.box(m['marble'],x-.8,y,z,x+.8,y+2,z+1.7);G.box(m['l2'],x-.5,y-.05,z+.3,x+.5,y,z+1.4);G.quad(m[roof],(x-1,y-.2,z+1.7),(x,y-.2,z+2.5),(x,y+2.6,z+2.5),(x-1,y+2.6,z+1.7));G.quad(m[roof],(x,y-.2,z+2.5),(x+1,y-.2,z+1.7),(x+1,y+2.6,z+1.7),(x,y+2.6,z+2.5));G.quad(m['marble'],(x-.9,y-.05,z+1.7),(x+.9,y-.05,z+1.7),(x,y-.05,z+2.42),(x,y-.05,z+2.42))
    else:
        G.box(m['marble'],x-2,y-.8,z,x,y+.8,z+1.7);G.box(m['l2'],x,y-.5,z+.3,x+.05,y+.5,z+1.4);G.quad(m[roof],(x+.2,y-1,z+1.7),(x+.2,y,z+2.5),(x-2.6,y,z+2.5),(x-2.6,y-1,z+1.7));G.quad(m[roof],(x+.2,y,z+2.5),(x+.2,y+1,z+1.7),(x-2.6,y+1,z+1.7),(x-2.6,y,z+2.5));G.quad(m['marble'],(x+.05,y-.9,z+1.7),(x+.05,y+.9,z+1.7),(x+.05,y,z+2.42),(x+.05,y,z+2.42))
def wing(G,m,R,x,y,w,d,fl,st,wall,roof=None,rh=3.2,flat=.0,z=.2,fr='framew',lit=.42):
    facade(G,m,R,(x,y,0),(1,0,0),(0,-1,0),w,z,fl,st,wall,fr,lit);facade(G,m,R,(x+w,y,0),(0,1,0),(1,0,0),d,z,fl,st,wall,fr,lit);H=z+fl*FH
    if BACK[0]: backs(G,m,x,y,w,d,z,fl,st,wall,fr,lit)
    else: G.box(m[wall],x,y+d-.1,z,x+w-.01,y+d,H)
    G.box(m['marble'],x-.18,y-.18,H-.35,x+w+.18,y+d+.18,H,True);G.flat(m['bitumen'],x,y,x+w,y+d,H+.02)
    if roof: hip(G,m[roof],x,y,x+w,y+d,H+.05,rh,.55,flat,m['marble'])
    return H
def columns(G,m,x0,x1,y,z,h,n,r=.3):
    for k in range(n): X=x0+(x1-x0)*k/(n-1);G.cyl(m['marble'],X,y,z,z+h,r,16,r*.86);G.box(m['marble'],X-r*1.3,y-r*1.3,z,X+r*1.3,y+r*1.3,z+.25);G.box(m['marble'],X-r*1.3,y-r*1.3,z+h-.25,X+r*1.3,y+r*1.3,z+h)
def portico(G,m,cx,y,w,h,z=.2,n=6,dp=2.6):
    for k in range(4): G.box(m['stone'],cx-w/2-.4,y-dp-.9+k*.3,z,cx+w/2+.4,y,z+.16*(k+1))
    b=z+.64;columns(G,m,cx-w/2+.4,cx+w/2-.4,y-dp+.5,b,h,n);t=b+h;G.box(m['marble'],cx-w/2-.2,y-dp,t,cx+w/2+.2,y,t+.7,True)
    G.quad(m['marble'],(cx-w/2-.4,y-dp-.1,t+.7),(cx+w/2+.4,y-dp-.1,t+.7),(cx,y-dp-.1,t+.7+w*.2),(cx,y-dp-.1,t+.7+w*.2));G.quad(m['slated'],(cx+w/2+.4,y-dp-.2,t+.7),(cx+w/2+.4,y+1.5,t+.7),(cx,y+1.5,t+.75+w*.2),(cx,y-dp-.2,t+.75+w*.2));G.quad(m['slated'],(cx-w/2-.4,y+1.5,t+.7),(cx-w/2-.4,y-dp-.2,t+.7),(cx,y-dp-.2,t+.75+w*.2),(cx,y+1.5,t+.75+w*.2))
    G.box(m['wine'],cx-1,y-.1,b,cx+1,y+.02,b+2.9);G.box(m['l1'],cx-1.6,y-.12,b+1.7,cx-1.25,y,b+2.3);G.box(m['l1'],cx+1.25,y-.12,b+1.7,cx+1.6,y,b+2.3)
def hedge(G,m,x0,y0,x1,y1,h=1.1,z=.2): G.box(m['hedge'],x0,y0,z,x1,y1,z+h)
def pool(G,m,x0,y0,x1,y1,z=.2,wood=False,R=None):
    G.box(m['deck' if wood else 'pave'],x0-1.4,y0-1.4,z-.1,x1+1.4,y1+1.4,z+.12);G.box(m['marble'],x0-.3,y0-.3,z,x1+.3,y1+.3,z+.18);G.flat(m['pool'],x0,y0,x1,y1,z+.2)
def loungers(G,m,x,y,n,ax='x',z=.32):
    for k in range(n):
        a,b=(x+k*1.5,y) if ax=='x' else (x,y+k*1.5);G.box(m['white'],a,b,z,a+(.7 if ax=='x' else 1.8),b+(1.8 if ax=='x' else .7),z+.3)
def palm(G,m,R,x,y,h=6.5,z=.2):
    G.cyl(m['bark'],x,y,z,z+h,.2,8,.13)
    for k in range(11):
        a=2*math.pi*k/11+R.uniform(-.2,.2);c,s=math.cos(a),math.sin(a);ln=R.uniform(2,2.6);t=z+h
        for (u0,z0,u1,z1) in((0,0,.5,.35),(.5,.35,1,-.35)):
            w0,w1=(.12,.42) if u0==0 else (.42,.05);G.quad(m['leaf2' if k%2 else 'leaf'],(x+c*ln*u0-s*w0,y+s*ln*u0+c*w0,t+z0),(x+c*ln*u0+s*w0,y+s*ln*u0-c*w0,t+z0),(x+c*ln*u1+s*w1,y+s*ln*u1-c*w1,t+z1),(x+c*ln*u1-s*w1,y+s*ln*u1+c*w1,t+z1))
def fountain(G,m,x,y,r=2.2,z=.2):
    G.cyl(m['marble'],x,y,z,z+.6,r,36);G.cyl(m['pool'],x,y,z,z+.62,r-.3,36);G.cyl(m['marble'],x,y,z+.6,z+1.7,.3,14);G.cyl(m['marble'],x,y,z+1.7,z+1.9,.4,20,.95);G.cyl(m['pool'],x,y,z+1.9,z+1.93,.85,20)
def gate(G,m,x,w,y=.7,z=.2):
    for a in(x-w/2-.35,x+w/2-.35): G.box(m['stone'],a,y-.35,z,a+.7,y+.35,z+2.3);G.box(m['marble'],a-.1,y-.45,z+2.3,a+.8,y+.45,z+2.5);G.box(m['l1'],a+.2,y-.15,z+2.5,a+.5,y+.15,z+2.95)
def wall(G,m,x0,y0,x1,y1,h=1.5,z=.2): G.box(m['stone'],x0,y0,z,x1,y1,z+h);G.box(m['marble'],x0-.06,y0-.06,z+h,x1+.06,y1+.06,z+h+.12)
def around(G,m,w,d,cx,gap):
    # a wall with hedges on the two sides that face the viewer, open at the drive
    if BACK[0]: wall(G,m,.5,.85,.85,d-.5);wall(G,m,.85,d-.85,w-.85,d-.5)
    wall(G,m,.5,.5,cx-gap/2-.4,.85);wall(G,m,cx+gap/2+.4,.5,w-.5,.85);wall(G,m,w-.85,.85,w-.5,d-.5);hedge(G,m,.6,1.0,cx-gap/2-.6,1.7,1.5);hedge(G,m,cx+gap/2+.6,1.0,w-1,1.7,1.5);hedge(G,m,w-1.7,1.7,w-1,d-.6,1.5);gate(G,m,cx,gap)
def villa(G,m,R,k):
    mats(m);w,d=BK,L;base(G,m,w,d,'lawn');a='white' if k==0 else 'lime'
    H=wing(G,m,R,3,5.6,15,7.4,1+MORE[0],'big',a,fr='frame');G.box(m['concrete'],2.4,4.4,H,18.6,13.4,H+.4,True)
    J=wing(G,m,R,8,6.4,9.4,6.2,1,'big','dark' if k==0 else 'wood',z=H+.42,fr='frame',lit=.6);G.box(m['concrete'],7.2,5.2,J,18.3,13.1,J+.4,True);G.box(m['glassrail'],2.7,4.6,H+.4,7.8,4.65,H+1.4)
    for q in range(1): G.box(m['deck'],3.4+q*.01,4.9,H+.41,7.6,12.6,H+.46)
    loungers(G,m,3.8,6.4,2,'x',H+.46);G.box(m['dark'],18,8,.2,22.4,13,3);G.box(m['concrete'],17.8,7.4,3,22.8,13.2,3.3,True);G.box(m['wood'],18.5,7.92,.25,22,8,2.6);G.box(m['pave'],18.3,.4,.2,22.4,7.9,.26);car(G,m,20.3,4.6,'y',0)
    pool(G,m,5,1.9,14,3.7,wood=True);loungers(G,m,14.9,2,2,'x');hedge(G,m,24,.7,24.6,4 if 'wide' in ADDED else d-.7,1.3)
    for p in((26.6,3,.8),(1.9,12.2,.7)) if 'wide' in ADDED else ((26.6,3,.8),(26.9,8,.95),(26.4,12.6,.8),(1.9,12.2,.7)): tree(m,R,*p)
    (palm if k else tree)(*((G,m,R,1.9,4.6,5) if k else (m,R,1.8,4,.5)))
    if 'wide' in ADDED: K=wing(G,m,R,23,5.4,5,7.6,1,'big',a,fr='frame',lit=.7);G.box(m['concrete'],22.7,5,K,28.4,13.3,K+.35,True)
def mansion(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'lawn');wl,rf=[('marble','slated'),('redbrick','slate')][k];c=w/2
    G.cyl(m['pave'],c,8.2,.2,.27,5.6,40);G.box(m['pave'],c-1.9,.2,.2,c+1.9,4,.27);fountain(G,m,c,8.2,1.7)
    for x in(4.2,w-10.2): 
        H=wing(G,m,R,x,13,6,11,2,'punch',wl,rf,3.0);G.box(m[wl],x+2.4,20,H,x+3.4,21,H+4.6)
    H=wing(G,m,R,9.6,15.6,w-19.2,9.4,2,'punch',wl,rf,3.6,.25);dormer(G,m,c-3,16.1,H+.5,'y',rf);dormer(G,m,c+3,16.1,H+.5,'y',rf);portico(G,m,c,15.6,6.4,5.6,n=4)
    if 'wide' in ADDED: wing(G,m,R,w-9.2,5.4,5,7.6,1,'punch',wl,rf,2.2,lit=.7)
    if 'pool' in ADDED: pool(G,m,2.8,2.6,7.4,7.4);loungers(G,m,2.6,9.2,2,'x')
    dormer(G,m,w-4.9,18.5,(2+MORE[0])*FH+.7,'x',rf);car(G,m,c-4.1,6.6,'y',0);car(G,m,c+4.2,9.6,'y',3);around(G,m,w,w,c,4)
    for a in range(5):
        for x in(c-7.6-a*1.05,c+7+a*1.05):
            if 'wide' in ADDED and x>w-9.6: continue
            if a%2==0: G.cyl(m['hedge'],x,10.9,.2,2.4,.55,10,.05)
    for p in((3.2,4.6,1),(3,9.6,.85),(w-3.4,4.8,1),(w-3.6,9.4,.9),(2.4,26.6,1.1),(w-3.4,27,1),(c,27.4,.9)):
        if 'wide' not in ADDED or p[0]<w-5 or p[1]>20: tree(m,R,*p)
def estate(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'lawn');wl,rf=[('stone','slated'),('white','tile')][k]
    H=wing(G,m,R,3.4,17,17,8.2,3 if k==0 else 2,'punch',wl,rf,3.8,.3);W=wing(G,m,R,3,12,5.6,6,2,'punch',wl,rf,2.8);E=wing(G,m,R,16,12.4,5.8,6,2,'punch',wl,rf,2.8);portico(G,m,12.3,17,5.4,5.4,n=4)
    for x in(6.6,11.9,17.2): dormer(G,m,x,17.6,H+.5,'y',rf)
    if k==0:
        G.cyl(m[wl],20.6,17.4,.2,H+1.6,1.9,28);G.cyl(m[rf],20.6,17.4,H+1.6,H+6.4,2.3,28,.03);
        for z in(2.2,5.4,8.8): G.box(m['l2'],22.44,17.0,z,22.52,17.8,z+1.6);G.box(m['l2'],20.2,15.48,z,21,15.56,z+1.6)
    G.box(m['pave'],10.6,.3,.2,14,9.2,.26);G.cyl(m['pave'],12.3,10,.2,.27,4,36);fountain(G,m,12.3,10,1.5)
    pool(G,m,20.4,3.6,25.6,9.6);loungers(G,m,26.4,4,3,'y');G.box(m[wl],23.4,20,.2,27.6,26.4,3.4);hip(G,m[rf],23.4,20,27.6,26.4,3.4,1.9,.5,0,m['marble']);G.box(m['l3'],27.6,21,.5,27.66,25.4,2.8);G.box(m['l3'],24.2,19.94,.5,26.8,20,2.8)
    if 'wide' in ADDED: wing(G,m,R,3.2,4.4,5.2,7.6,1,'punch',wl,rf,2.4,lit=.7)
    else:
        G.box(m['green'],2.2,3.4,.2,8.4,9.4,.23)
        for a in((2.6,3.8,8,3.88),(2.6,8.9,8,8.98),(2.6,3.8,2.68,8.98),(7.92,3.8,8,8.98),(5.26,3.8,5.34,8.98)): G.box(m['paint'],a[0],a[1],.23,a[2],a[3],.25)
        G.box(m['white'],2.5,6.3,.3,8.1,6.36,1.2)
    around(G,m,w,w,12.3,3.8);car(G,m,12.3,4.4,'y',3)
    for p in((2.4,27,1.1),(12,27.4,1),(20.6,27.3,1.1),(26.8,13,.9),(23.6,13.2,.8),(27,17,.8),(16.6,4,.75)): tree(m,R,*p)
    if k: palm(G,m,R,19,2.8,6);palm(G,m,R,19.2,8,7);palm(G,m,R,27,2.6,6)
def residence(G,m,R,k):
    # a classic apartment house with a stepped top and roof gardens
    mats(m);w,d=BK,L;base(G,m,w,d);wl=['lime','redbrick'][k];z=.2;i=1.2
    H=wing(G,m,R,i,i,w-2*i,d-2*i,8,'punch',wl);G.box(m['marble'],i-.2,i-.2,2*FH+.1,w-i+.2,d-i+.2,2*FH+.4,True)
    J=wing(G,m,R,i+2.4,i+2,w-2*i-4.8,d-2*i-2.4,2,'punch',wl,z=H+.05);T2=wing(G,m,R,i+6.4,i+3.6,w-2*i-12.8,d-2*i-4.4,1,'big',wl,'copper',2.8,.45,z=J+.05,lit=.7)
    for x in range(6): G.cyl(m['hedge'],3+x*4.7,2,H,H+1.3,.55,9,.2);G.box(m['l2'],3.9+x*4.2,1.14,1,5.9+x*4.2,1.2,2.9)
    G.box(m['green'],w/2-2.4,.1,3,w/2+2.4,1.3,3.35);G.box(m['l1'],w/2-2.2,.2,2.9,w/2+2.2,1.2,3);G.box(m['brass'],w/2-1,1.1,.2,w/2+1,1.2,2.8)
    for a in(w/2-2.2,w/2+2.1): G.box(m['brass'],a,.15,.2,a+.1,.25,3)
    for a in((i,i,w-i,i+.08),(w-i-.08,i,w-i,d-i))+(((i,d-i-.08,w-i,d-i),(i,i,i+.08,d-i)) if BACK[0] else ()): G.box(m['glassrail'],a[0],a[1],H,a[2],a[3],H+1.1)
def lux_tower(G,m,R,k):
    # a slim tower with a garden on its base and a penthouse on top
    mats(m);w=BK;base(G,m,w,w,'pave');bldg(G,m,R,1.4,1.4,w-2.8,w-2.8,2,'big',['lime','dark'][k],shop='char',roof='none',lit=.6);z=2*FH+.35
    pool(G,m,4,4,11,7,z);loungers(G,m,4.2,8.6,4,'x',z+.1)
    for p in((3.4,12,.45),(3.4,18,.5),(14,3.6,.45),(20,3.4,.4),(25.6,4.4,.5)): 
        o=tree(m,R,*p);bpy.context.scene.collection.objects[-1].location.z=z
    st=['bal','cwd'][k]
    x,y,s=9,9,16.5;f1,f2,f3=[(16,9,4),(18,8,4)][k];f1+=MORE[0]
    if k==0:
        H=wing(G,m,R,x,y,s,s,f1,'bal','white',z=z,fr='frame',lit=.4);J=wing(G,m,R,x+1.6,y+1.6,s-3,s-3,f2,'bal','white',z=H,fr='frame',lit=.4);T1=wing(G,m,R,x+3.4,y+3.4,s-6.4,s-6.4,f3,'big','white',z=J,fr='frame',lit=.75)
    else:
        bldg(G,m,R,x,y,s,s,f1,'cwb','dark',roof='none',z=z,lit=.4);H=z+f1*FH+.3;bldg(G,m,R,x+1.8,y+1.8,s-3.4,s-3.4,f2,'cwb','dark',roof='none',z=H,lit=.4);J=H+f2*FH+.3;bldg(G,m,R,x+3.6,y+3.6,s-6.8,s-6.8,f3,'cwb','dark',roof='none',z=J,lit=.8);T1=J+f3*FH+.3
    for q,b in((H,1.5),(J,3.3)):
        for a in range(4): G.cyl(m['hedge'],x+b+a*3.9,y+b-.9+.2,q,q+1.1,.4,8,.15)
    G.box(m['brass'],x+4,y+4,T1,x+s-4,y+s-4,T1+.5);G.box(m['l1'],x+4.6,y+4.6,T1+.5,x+s-4.6,y+s-4.6,T1+1.1);G.box(m['dark'],x+4.4,y+4.4,T1+1.1,x+s-4.4,y+s-4.4,T1+1.5)
    G.box(m['brass'],w/2-3,.3,3.2,w/2+3,1.5,3.5);G.box(m['l1'],w/2-2.8,.4,3.1,w/2+2.8,1.4,3.2)
def skyscraper(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'pave');st=['cw','cwg'][k];bldg(G,m,R,1.2,1.2,w-2.4,w-2.4,3,'cwb' if k else 'big','lime',shop='char',roof='none',lit=.55);z=3*FH+.3;i=3.2;s=w-2*i
    steps=[(13,0),(12,2.2),(8,4.4),(4,6.6)] if k==0 else [(22,0),(15,2.6)]
    steps[0]=(steps[0][0]+MORE[0],0)
    for n,(f,o) in enumerate(steps):
        bldg(G,m,R,i+o,i+o,s-2*o,s-2*o,f,st,'concrete',roof='none',z=z,lit=.4);z+=f*FH+.3
        if n<len(steps)-1:
            G.box(m['l3'],i+o+2,i+o-.12,z-.75,w-i-o-2,i+o-.05,z-.5);G.box(m['l3'],w-i-o+.05,i+o+2,z-.75,w-i-o+.12,w-i-o-2,z-.5)
            if BACK[0]: G.box(m['l3'],i+o+2,w-i-o+.05,z-.75,w-i-o-2,w-i-o+.12,z-.5);G.box(m['l3'],i+o-.12,i+o+2,z-.75,i+o-.05,w-i-o-2,z-.5)
    o=steps[-1][1]+2.4;q=i+o;r=s-2*o;G.box(m['steel'],q,q,z,q+r,q+r,z+3);G.box(m['l1'],q-.05,q-.05,z+2.3,q+r+.05,q+r+.05,z+2.7);c=w/2
    G.cyl(m['steel'],c,c,z+3,z+8,.9,16,.45);G.cyl(m['white'],c,c,z+8,z+17,.35,10,.05)
    G.box(m['steel'],c-4,.1,4,c+4,1.4,4.35);G.box(m['l1'],c-3.8,.2,3.9,c+3.8,1.3,4)
def grand_hotel(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'pave');wl,rf=[('marble','copper'),('buff','slated')][k];c=w/2;n=9
    # two wings around an open court with a drive
    A=wing(G,m,R,1.4,6,8,w-7.4,n,'punch',wl,rf,4,.45,lit=.5);B=wing(G,m,R,w-9.4,6,8,w-7.4,n,'punch',wl,rf,4,.45,lit=.5);C=wing(G,m,R,9.4,15,w-18.8,w-16.4,n+2,'punch',wl,rf,5,.4,lit=.5)
    for x in(5.4,w-5.4): dormer(G,m,x,6.1,A+.5,'y',rf)
    for y in(10,15,20,25): dormer(G,m,w-1.6,y,B+.5,'x',rf)
    dormer(G,m,c,15.1,C+.6,'y',rf);G.cyl(m[wl],c,21.6,C,C+7,2.2,24);G.cyl(m[rf],c,21.6,C+7,C+9,2.6,24,1.2);G.cyl(m[rf],c,21.6,C+9,C+10,1.2,24,.05);G.cyl(m['brass'],c,21.6,C+10,C+12.4,.09,8,.02)
    portico(G,m,c,15,8.6,5,n=6,dp=3);G.cyl(m['walk'],c,6.6,.2,.27,4.4,36);fountain(G,m,c,6.2,1.9)
    for x in(3,7.4,w-7.8,w-3.4): G.box(m['wine'],x-1,5,2.6,x+1.1,5.95,3);G.box(m['l1'],x-.8,5.9,.6,x+.9,5.96,2.6)
    for a in(-3.6,3.4): G.box(m['steel'],c+a,11.9,8,c+a+.08,11.98,12.4);G.box(m['wine' if a<0 else 'navy'],c+a+.08,11.9,10.6,c+a+1.9,11.96,12.2)
    car(G,m,c-4.4,3,'x',0);car(G,m,c+3.4,2.6,'x',1)
    for x in(2.6,7.4,w-6.6,w-2.6): G.cyl(m['hedge'],x,3.8,.2,2.6,.7,10,.06)
    for x in(11,18.2): palm(G,m,R,x,9.8,5.5)
def resort(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'lawn')
    H=wing(G,m,R,1.6,19,w-3.2,8.6,8,'bal','white',lit=.45,fr='frame');J=wing(G,m,R,1.6,9,7.6,10,6,'bal','white',lit=.45,fr='frame');G.box(m['wood'],8,20,H,w-8,26,H+3);G.box(m['l2'],8.4,19.95,H+.6,w-8.4,20,H+2.6);G.box(m['concrete'],7.4,19.4,H+3,w-7.4,26.6,H+3.35,True)
    G.box(m['pave'],9.8,3,.2,w-1.4,18.6,.27);pool(G,m,13,5,24,10);G.cyl(m['marble'],22.6,12.2,.2,.42,3.3,36);G.cyl(m['pool'],22.6,12.2,.2,.45,3,36);loungers(G,m,12.6,12,4,'x');loungers(G,m,26,5,4,'y')
    for x,y in((12,16),(16,15.4)): G.cyl(m['wood'],x,y,.2,2.6,.08,8);G.cyl(m['tan'],x,y,2.5,3.6,1.6,14,.05)
    for x,y,h in((11,3.8,6),(26.6,3.4,6.5),(27.4,12.6,7),(19,17,6),(10.6,10,7),(5,3.6,6),(2.6,6.4,7),(7.6,6.6,5.6),(25.6,17,7.4)): palm(G,m,R,x,y,h)
    hedge(G,m,.7,.7,w-.7,1.3,.9);hedge(G,m,w-1.3,1.3,w-.7,w-1,.9)
def gallery(G,m,R,k):
    # luxury shops around a glass vault
    mats(m);w,d=BK,L;base(G,m,w,d,'pave');wl=['marble','stone'][k];bldg(G,m,R,1.2,1.2,w-2.4,d-2.4,3,'punch',wl,shop=['char','wine'][k],roof='none',fr='frame',lit=.6);z=(3+MORE[0])*FH+.6
    for t in range(8):
        a,b=math.pi*t/8,math.pi*(t+1)/8;r=3
        G.quad(m['cw' if t%2 else 'gb'],(3.4,d/2-math.cos(a)*r,z+math.sin(a)*r),(w-3.4,d/2-math.cos(a)*r,z+math.sin(a)*r),(w-3.4,d/2-math.cos(b)*r,z+math.sin(b)*r),(3.4,d/2-math.cos(b)*r,z+math.sin(b)*r));G.quad(m['l2'],(w-3.4,d/2,z),(w-3.4,d/2-math.cos(a)*r,z+math.sin(a)*r),(w-3.4,d/2-math.cos(b)*r,z+math.sin(b)*r),(w-3.4,d/2,z))
        if BACK[0]: G.quad(m['l2'],(3.4,d/2,z),(3.4,d/2-math.cos(a)*r,z+math.sin(a)*r),(3.4,d/2-math.cos(b)*r,z+math.sin(b)*r),(3.4,d/2,z))
    for q in range(9): G.box(m['steel'],3.4+q*2.78,d/2-3.05,z,3.5+q*2.78,d/2-2.9,z+.6)
    c=w/2;G.box(m['marble'],c-2.6,.7,.2,c+2.6,1.3,7.6);G.box(m['l1'],c-1.7,.62,.4,c+1.7,.7,6);G.box(m['brass'],c-2,.55,6.2,c+2,.7,7)
def grand_mall(G,m,R,k):
    mats(m);w=BK;base(G,m,w,w,'pave');wl=['white','lime'][k];bldg(G,m,R,1.4,5.4,w-2.8,w-6.8,4,'big',wl,shop='char',roof='none',lit=.6);z=(4+MORE[0])*FH+.35;c=w/2
    G.box(m['steel'],8,11,z,w-8,w-7,z+.6);r=6.2;y=(11+w-7)/2
    for t in range(6):
        a0,a1=t/6*math.pi/2,(t+1)/6*math.pi/2
        for s in range(20):
            b0,b1=2*math.pi*s/20,2*math.pi*(s+1)/20;f=lambda a,b:(c+math.cos(a)*r*math.cos(b),y+math.cos(a)*r*math.sin(b),z+.6+math.sin(a)*r*.62);G.quad(m['l3'] if (s*7+t*5)%11==0 else m['cw' if (s+t)%2 else 'gb'],f(a0,b0),f(a0,b1),f(a1,b1),f(a1,b0))
    for x in(3.4,w-7): 
        for q in range(4): G.box(m['steel'],x,12+q*3.6,z,x+2.2,14+q*3.6,z+1.3)
    G.box(m['cw'],c-4.6,4.4,.2,c+4.6,5.4,12);G.box(m['steel'],c-4.9,4.1,12,c+4.9,5.6,12.5)
    for a in range(6): G.box(m['mull'],c-4.6+a*1.82,4.32,.2,c-4.5+a*1.82,4.42,12)
    for a in range(3): G.box(m['mull'],c-4.6,4.32,3+a*3,c+4.6,4.42,3.12+a*3)
    G.box(m['l1'],c-3,4.2,9.8,c+3,4.3,11);G.box(m['marble'],1.4,3.9,3.3,w-1.4,5.4,3.6)
    for x in(3,7,w-7,w-3): tree(m,R,x,2,.55)
    for x in(5,w-5): fountain(G,m,x+(1.6 if x<c else -1.6)*2,2.2,1.1)
G=dict(villa=(BK,L,9,villa),mansion=(BK,BK,13,mansion),estate=(BK,BK,17,estate),residence=(BK,L,42,residence),luxury_tower=(BK,BK,110,lux_tower),grand_hotel=(BK,BK,52,grand_hotel),resort=(BK,BK,32,resort),gallery=(BK,L,15,gallery),grand_mall=(BK,BK,20,grand_mall),skyscraper=(BK,BK,152,skyscraper))
for n,(w,d,h,f) in G.items():
    for k in range(1 if n=='resort' else 2): add('%s-%d'%(n,k),w,d,h,lambda G,m,R,f=f,k=k:f(G,m,R,k))
if __name__=='__main__':
    # Usage: grand.py <folder> <part> <parts> [names...]
    import sys,os,time
    folder=os.path.abspath(sys.argv[1]);part,parts=int(sys.argv[2]),int(sys.argv[3]);os.makedirs(folder,exist_ok=True);names=sys.argv[4:] or [n for n in T if n.rsplit('-',1)[0] in G]
    for i,n in enumerate(names):
        if i%parts==part and (sys.argv[4:] or not os.path.exists('%s/%s.json'%(folder,n))): t=time.time();w,d,h,f=T[n];shot(folder,n,w,d,h,f,int(os.environ.get('SAMPLES','48')));print('DONE',n,round(time.time()-t,1),flush=True)
