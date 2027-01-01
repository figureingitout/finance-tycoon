"""Ranch country: the animals that walk over the land, and the land itself, seen like the city maps.

Usage: country.py herd <folder> [names...]     one sheet for each animal, 8 headings down and 8 steps across
       country.py land <folder> [names...]     fields, lanes and crossings
       country.py photo <folder> [names...]    an animal on its pasture, for the pages
       country.py close <folder> [names...]    one large picture of each animal, to look at
"""
import bpy,bmesh,math,os,random,sys,json
import numpy as np
from mathutils import Vector as V,Matrix,noise
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import kit
from kit import hexc,reset,camera,light,render
EL=36;PX=14.6;SIN=math.sin(math.radians(EL));R2=math.sqrt(2)/2

# ---- Animals ------------------------------------------------------------------------------------------------------------
# A body is rings along the spine: x, z, half width, half height. Forward is +x, meters.
# A leg is joints from the top to the hoof: x, z, radius. A neck ends at the nose, once raised and once down at the grass.
KINDS=dict(
  cow=dict(span=3.5,bump=.006,
    body=[(-.94,1.16,.08,.1),(-.88,1.11,.23,.25),(-.66,1.05,.31,.36),(-.3,.95,.37,.43),(.1,.92,.40,.46),(.42,.94,.36,.45),(.7,1.0,.28,.38),(.88,1.06,.19,.28)],
    neck=[(.62,1.08,.22,.32),(.9,1.17,.175,.27),(1.12,1.27,.14,.19),(1.25,1.31,.15,.155),(1.38,1.22,.13,.135),(1.52,1.09,.1,.105),(1.63,1.0,.098,.09),(1.68,.96,.07,.06)],
    down=[(.62,1.0,.22,.32),(.92,.82,.175,.25),(1.12,.6,.14,.18),(1.22,.47,.15,.15),(1.27,.35,.13,.13),(1.31,.22,.1,.1),(1.33,.12,.098,.085),(1.33,.07,.07,.055)],
    fore=(.52,.17,[(0,.86,.135),(.02,.62,.09),(.02,.42,.06),(.01,.2,.042),(.02,.09,.05),(.04,.0,.06)]),hind=(-.62,.17,[(0,.98,.19),(.04,.7,.13),(-.1,.47,.068),(-.06,.22,.046),(-.04,.09,.052),(-.01,.0,.06)]),
    tail=(.05,[(-.9,1.24),(-.98,1.1),(-1.0,.8),(-.99,.5)],.022,.06),ear=(.1,.04,.15,-.25),horn=None),
  horse=dict(span=3.9,bump=.002,
    body=[(-.84,1.24,.08,.1),(-.78,1.2,.22,.23),(-.55,1.2,.285,.3),(-.25,1.16,.265,.265),(.12,1.11,.285,.315),(.45,1.13,.26,.35),(.66,1.2,.21,.31),(.78,1.24,.14,.22)],
    neck=[(.5,1.26,.15,.28),(.78,1.48,.115,.225),(1.0,1.73,.09,.165),(1.12,1.9,.085,.13),(1.26,1.9,.095,.125),(1.42,1.76,.08,.1),(1.56,1.6,.06,.07),(1.63,1.52,.055,.055),(1.66,1.49,.04,.035)],
    down=[(.5,1.2,.15,.28),(.84,1.0,.115,.22),(1.1,.72,.09,.16),(1.22,.54,.085,.13),(1.27,.4,.095,.12),(1.3,.24,.08,.095),(1.33,.1,.06,.06),(1.34,.05,.05,.045),(1.34,.03,.04,.03)],
    fore=(.5,.15,[(0,1.0,.125),(.02,.74,.08),(.02,.52,.056),(.0,.26,.036),(.01,.13,.042),(.05,.0,.058)]),hind=(-.6,.15,[(-.02,1.12,.235),(.05,.84,.15),(-.1,.57,.062),(-.06,.28,.04),(-.04,.13,.044),(.0,.0,.058)]),
    tail=(.07,[(-.84,1.36),(-.98,1.26),(-1.04,.9),(-1.02,.5)],.05,.075),ear=(.075,.03,.13,.1),horn=None,mane=True),
  sheep=dict(span=2.0,bump=.03,wool=True,
    body=[(-.5,.58,.08,.1),(-.45,.56,.19,.2),(-.25,.54,.24,.25),(.05,.53,.25,.26),(.28,.55,.22,.24),(.42,.6,.15,.17)],
    neck=[(.34,.64,.12,.14),(.48,.76,.09,.105),(.56,.84,.075,.08),(.64,.82,.07,.075),(.73,.75,.055,.06),(.8,.69,.045,.045),(.82,.67,.03,.03)],
    down=[(.34,.54,.12,.14),(.5,.4,.09,.1),(.58,.28,.075,.08),(.63,.2,.07,.075),(.67,.12,.055,.06),(.69,.06,.045,.04),(.69,.04,.03,.025)],
    fore=(.27,.1,[(0,.42,.06),(0,.3,.04),(0,.2,.03),(0,.09,.024),(.01,.0,.03)]),hind=(-.32,.1,[(0,.45,.08),(.02,.33,.055),(-.04,.22,.032),(-.02,.1,.025),(0,.0,.03)]),
    tail=(.03,[(-.5,.66),(-.55,.58),(-.55,.48)],.03,.035),ear=(.065,.022,.1,-.15),horn=None),
  goat=dict(span=2.0,bump=.006,
    body=[(-.46,.66,.05,.07),(-.42,.63,.13,.15),(-.2,.58,.17,.2),(.08,.57,.175,.21),(.28,.6,.15,.19),(.4,.66,.1,.14)],
    neck=[(.32,.68,.09,.14),(.45,.82,.065,.1),(.54,.93,.055,.075),(.61,.95,.062,.068),(.7,.88,.05,.055),(.78,.8,.04,.042),(.81,.77,.028,.028)],
    down=[(.32,.6,.09,.14),(.5,.44,.065,.1),(.6,.29,.055,.075),(.64,.21,.062,.066),(.67,.13,.05,.055),(.69,.06,.04,.04),(.69,.03,.028,.025)],
    fore=(.27,.09,[(0,.5,.065),(0,.37,.04),(0,.25,.03),(0,.1,.022),(.01,.0,.028)]),hind=(-.32,.09,[(0,.54,.085),(.02,.39,.05),(-.05,.27,.03),(-.03,.11,.023),(0,.0,.028)]),
    tail=(.02,[(-.45,.72),(-.52,.78),(-.55,.76)],.025,.02),ear=(.055,.02,.13,-.35),horn='back'),
  bison=dict(span=4.1,bump=.03,
    body=[(-1.02,1.12,.07,.09),(-.95,1.09,.19,.22),(-.7,1.05,.27,.33),(-.3,1.06,.34,.42),(.1,1.14,.4,.54),(.42,1.22,.41,.64),(.7,1.18,.35,.58),(.9,1.08,.27,.45)],
    neck=[(.72,1.12,.3,.5),(.98,1.04,.25,.37),(1.18,.99,.21,.28),(1.33,.9,.185,.24),(1.46,.77,.14,.18),(1.55,.66,.1,.11),(1.59,.62,.06,.06)],
    down=[(.72,1.0,.3,.5),(.98,.82,.25,.36),(1.16,.66,.21,.27),(1.27,.5,.185,.23),(1.33,.33,.14,.17),(1.36,.19,.1,.1),(1.36,.12,.06,.06)],
    fore=(.56,.19,[(0,.88,.19),(.02,.62,.14),(.02,.42,.09),(.01,.2,.052),(.02,.09,.056),(.04,.0,.065)]),hind=(-.7,.17,[(0,.98,.19),(.04,.7,.13),(-.1,.48,.07),(-.06,.22,.05),(-.04,.09,.055),(-.01,.0,.062)]),
    tail=(.03,[(-1.0,1.24),(-1.08,1.1),(-1.1,.85)],.022,.05),ear=(.09,.04,.17,-.2),horn='up'))
def near(v,c,r): return max(0,1-(v-V(c)).length/r)
def patchy(p,s,cut,at): return noise.fractal(V((p.x*s+at,p.y*s+at*2,p.z*s)),1,2,3)>cut
def coat(look,p,part,K):
    """The color of a hair at a place, when the animal stands with its head up. part: 0 body, 1 neck and head, 2 to 5 legs; h: 0 at the shoulder to 1 at the nose."""
    part,h=part
    if look=='cow_brown': # red with a white face, chest and feet
        if part==1 and h>.42: return '#e9dfd0' if h<.9 else '#c49a86'
        if part==0 and p.z<.66 or part==1 and h<.5 and p.z<1.0-.2*h: return '#e4d8c6'
        if part>=2 and p.z<.3: return '#ddd0bd'
        return '#50291b' if p.z>.9 else '#482417'
    if look=='cow_black': return '#4a403b' if part==1 and h>.93 else '#1f1c1b'
    if look=='horse_bay':
        if part>=2 and p.z<.55: return '#1d1613'
        if part==1 and h>.9: return '#2b1c15'
        return '#442718'
    if look=='horse_cream': # palomino
        if part>=2 and p.z<.3: return '#efe4cf'
        if part==1 and .6<h<.95 and abs(p.y)<.035: return '#f2e9d8'
        return '#a97b47'
    if look=='sheep': return '#2b2623' if part>=2 and p.z<.3 or part==1 and h>.5 else '#e3dac6'
    if look=='goat':
        if part==1: return '#63321a' if h>.3 else '#efe6d6'
        return '#efe6d6'
    if look=='bison':
        if part==1 or part==0 and p.x>.25 or part>=2 and p.x>.2: return '#2a1f18' if p.z<1.35 or part==1 else '#42352a'
        return '#4b3c2f'
LOOKS=dict(cow_brown='cow',cow_black='cow',horse_bay='horse',horse_cream='horse',sheep='sheep',goat='goat',bison='bison')
MANE=dict(horse_bay='#17110e',horse_cream='#efe3c8',cow_brown='#e4d8c6',cow_black='#191716',sheep='#d9cfba',goat='#efe6d6',bison='#1d130c')
def tube(bm,pts,n=16,tag=None,lay=None,hl=None):
    """Rings around points (center, half width, half height), turned to follow the line, closed at both ends."""
    rows=[]
    for i,(c,w,h) in enumerate(pts):
        a=V(pts[max(0,i-1)][0]);b=V(pts[min(len(pts)-1,i+1)][0]);d=(b-a).normalized();side=V((0,1,0));up=d.cross(side).normalized();up=-up if up.z<0 and abs(d.z)<.9 else up
        rows.append([bm.verts.new(V(c)+side*math.cos(2*math.pi*k/n)*w+up*math.sin(2*math.pi*k/n)*h) for k in range(n)])
    for a,b in zip(rows,rows[1:]):
        for k in range(n): bm.faces.new((a[k],a[(k+1)%n],b[(k+1)%n],b[k]))
    bm.faces.new(rows[0][::-1]);bm.faces.new(rows[-1])
def smooth(pts,times=6):
    """More rings along a soft curve through the given ones."""
    P=[np.array([*c,w,h]) for c,w,h in pts];out=[]
    for i in range(len(P)-1):
        p0,p1,p2,p3=P[max(0,i-1)],P[i],P[i+1],P[min(len(P)-1,i+2)]
        for k in range(times):
            t=k/times;q=.5*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t**3);out.append((tuple(q[:3]),max(.004,q[3]),max(.004,q[4])))
    q=P[-1];out.append((tuple(q[:3]),q[3],q[4]));return out
def hair(name,col,rough=.8,bump=.3,scale=90,vertex=False):
    m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];L=nt.links.new;b.inputs['Roughness'].default_value=rough;b.inputs['Specular IOR Level'].default_value=.25
    c=nt.nodes.new('ShaderNodeTexCoord');t=nt.nodes.new('ShaderNodeTexNoise');t.inputs['Scale'].default_value=scale;t.inputs['Detail'].default_value=4;L(c.outputs['Object'],t.inputs['Vector'])
    big=nt.nodes.new('ShaderNodeTexNoise');big.inputs['Scale'].default_value=5;L(c.outputs['Object'],big.inputs['Vector'])
    bp=nt.nodes.new('ShaderNodeBump');bp.inputs['Strength'].default_value=bump;bp.inputs['Distance'].default_value=.02;L(t.outputs['Fac'],bp.inputs['Height']);L(bp.outputs[0],b.inputs['Normal'])
    mix=nt.nodes.new('ShaderNodeHueSaturation');add=nt.nodes.new('ShaderNodeMath');add.operation='ADD';L(t.outputs['Fac'],add.inputs[0]);L(big.outputs['Fac'],add.inputs[1]);L(add.outputs[0],mix.inputs['Value'])
    if vertex: a=nt.nodes.new('ShaderNodeAttribute');a.attribute_name='coat';L(a.outputs['Color'],mix.inputs['Color'])
    else: mix.inputs['Color'].default_value=hexc(col)
    L(mix.outputs[0],b.inputs['Base Color']);return m
def leg(joints,x,y,swing,lift,dip=0):
    """A leg swung from the top, with its lower half folded back while it is in the air."""
    top=V((joints[0][0],0,joints[0][1]));out=[];knee=V((joints[2][0],0,joints[2][1]));a=Matrix.Rotation(-swing,3,'Y');b=Matrix.Rotation(lift,3,'Y')
    for i,(jx,jz,r) in enumerate(joints):
        p=V((jx,0,jz))
        if i>2: p=knee+b@(p-knee)
        p=top+a@(p-top);out.append(((x+p.x,y*(1+.1*(i==0)),p.z),r*.9,r))
    return out
def pose(step):
    """step: 0 to 3 walking, 4 and 5 eating, 6 standing, 7 looking up. Returns the swing and the fold of each leg, how far down the head is, and the wag of the tail."""
    if step<4:
        out=[]
        for k in range(4): # left front, right front, left back, right back: each a quarter of a stride after the other
            a=2*math.pi*(step/4+[0,.5,.75,.25][k]);out.append((.34*math.sin(a),.75*max(0,math.cos(a))))
        return out,.18+.05*math.cos(step*math.pi),.06*(step%2*2-1)
    if step<6: return [(.2,0),(-.12,0),(-.1,0),(.1,0)],[1,.93][step-4],[.0,.12][step-4]
    return [(.05,0),(-.05,0),(-.08,0),(.06,0)],[.12,-.08][step-6],[0,-.1][step-6]
def animal(look,step,size=1.0):
    K=KINDS[LOOKS[look]];legs,low,wag=pose(step);bm=bmesh.new();parts=[]
    mix=lambda a,b,t:tuple(p+(q-p)*t for p,q in zip(a,b))
    body=smooth([((x,0,z),w,h) for x,z,w,h in K['body']]);neck=smooth([((q[0],0,q[1]),q[2],q[3]) for q in (mix(a,b,low) for a,b in zip(K['neck'],K['down']))]);rest=smooth([((x,0,z),w,h) for x,z,w,h in K['neck']])
    tube(bm,body,20);tube(bm,neck,18);L=[]
    for k,(sw,li) in enumerate(legs):
        x,y,j=K['fore' if k<2 else 'hind'];s=1 if k%2==0 else -1;L.append(smooth(leg(j,x,s*y,sw,li*(1 if k<2 else .8)),5));tube(bm,L[-1],12)
    me=bpy.data.meshes.new('coat');bm.to_mesh(me);bm.free();o=bpy.data.objects.new('coat',me);S=bpy.context.scene.collection;S.objects.link(o)
    m=o.modifiers.new('r','REMESH');m.mode='VOXEL';m.voxel_size=.021 if K['span']>3 else .012;m=o.modifiers.new('s','SMOOTH');m.factor=.6;m.iterations=6 if not K.get('wool') else 3
    dg=bpy.context.evaluated_depsgraph_get();dg.update();new=bpy.data.meshes.new_from_object(o.evaluated_get(dg));o.modifiers.clear();o.data=new
    # Every hair takes the color of the nearest ring of the animal as it stands.
    near=[(V(c),(0,0),V(c)) for c,w,h in body]+[(V(c),(1,i/(len(neck)-1)),V(rest[i][0])) for i,(c,w,h) in enumerate(neck)]
    for k,l in enumerate(L): near+=[(V(c),(2+k,0),V(c)) for c,w,h in l]
    R=np.array([tuple(c) for c,_,_ in near]);W=np.array([max(.03,w) for c,w,h in body]+[w for c,w,h in neck]+[w for l in L for c,w,h in l])
    co=np.empty(len(new.vertices)*3);new.vertices.foreach_get('co',co);co=co.reshape(-1,3);cols=np.ones((len(co),4));pick=np.empty(len(co),int)
    for i in range(0,len(co),4000): d=np.linalg.norm(co[i:i+4000,None]-R[None],axis=2)/W[None];pick[i:i+4000]=d.argmin(1)
    for i,p in enumerate(co): c,part,was=near[pick[i]];cols[i]=hexc(coat(look,V(p)+(was-c)+V((noise.noise(V(p)*9)*.03,0,noise.noise(V(p)*9+V((7,7,7)))*.05)),part,K))
    at=new.color_attributes.new('coat','FLOAT_COLOR','POINT')
    # Colors run into each other a little.
    E=np.empty(len(new.edges)*2,int);new.edges.foreach_get('vertices',E);E=E.reshape(-1,2)
    for _ in range(2):
        s=cols.copy();n=np.ones(len(co));np.add.at(s,E[:,0],cols[E[:,1]]);np.add.at(s,E[:,1],cols[E[:,0]]);np.add.at(n,E[:,0],1);np.add.at(n,E[:,1],1);cols=s/n[:,None]
    at.data.foreach_set('color',cols.ravel())
    if K['bump']>.01: # wool and the coat of a bison
        nrm=np.empty(len(co)*3);new.vertices.foreach_get('normal',nrm);nrm=nrm.reshape(-1,3);f=7 if K.get('wool') else 6
        for i,p in enumerate(co):
            part=near[pick[i]][1]
            if K.get('wool') and (part[0]>1 and p[2]<.3 or part[0]==1 and part[1]>.5) or not K.get('wool') and (p[0]<.15 or part[0]>1 and p[2]<.5): continue
            co[i]=p+nrm[i]*(noise.turbulence(V(p)*f*1.6,3,True)*K['bump']*1.5)
        new.vertices.foreach_set('co',co.ravel())
    new.materials.append(hair('coat',None,.8 if LOOKS[look]!='horse' else .62,.55 if K['bump']>.01 else .22,70,True));new.polygons.foreach_set('use_smooth',[True]*len(new.polygons));new.update()
    objs=[o]
    def part(f,mt,sm=True):
        b=bmesh.new();f(b);q=bpy.data.meshes.new('part');b.to_mesh(q);b.free();q.materials.append(mt);q.polygons.foreach_set('use_smooth',[sm]*len(q.polygons));x=bpy.data.objects.new('part',q);S.objects.link(x);objs.append(x);return x
    dark=hair('dark','#14100e',.5,.1);locks=hair('locks',MANE[look],.7,.8,40);eye=hair('eye','#0b0908',.15,0)
    head=[V(c) for c,w,h in neck];hw=[w for c,w,h in neck];hh=[h for c,w,h in neck];n=len(neck);poll=next(i for i in range(n) if i/(n-1)>=(.43 if LOOKS[look] not in('sheep','goat') else .42 if look=='sheep' else .42));fw=(head[min(n-1,poll+4)]-head[poll]).normalized();up=fw.cross(V((0,1,0)));up=-up if up.z<0 and low<.6 else up
    if low>=.6: up=V((abs(up.x),0,up.z)) # the head hangs: its top looks forward
    ew,et,el,ed=K['ear'];top=head[poll]+up*hh[poll]*.72
    for s in(-1,1): # ears, eyes, nostrils
        side=V((0,s,0));base=top+side*hw[poll]*.75;tip=base+(side*(1 if look[:5]!='horse' else .35)+up*(ed*1.0 if look[:5]!='horse' else 1)-fw*.15).normalized()*el
        part(lambda b:tube(b,smooth([(base,ew*.4,et*.5),(base.lerp(tip,.4),ew*.55,et*.6),(base.lerp(tip,.8),ew*.35,et*.4),(tip,.008,.008)],4),10),hair('ear',dict(cow_brown='#5f2c19',cow_black='#1f1c1b',horse_bay='#3e2416',horse_cream='#a07443',sheep='#2b2623',goat='#5c2f19',bison='#2a1b12')[look],.7,.1))
        e=poll+max(2,(n-poll)//3);at_=head[e]+side*hw[e]*.9+up*hh[e]*.35;part(lambda b:bmesh.ops.create_icosphere(b,subdivisions=2,radius=.024 if K['span']>3 else .015,matrix=Matrix.Translation(at_)),eye)
    if K['horn']:
        bone=hair('horn','#3b322b' if look=='bison' else '#8d7f6b',.45,.1)
        for s in(-1,1):
            b0=top+V((0,s*hw[poll]*(.85 if look=='bison' else .35),0))
            if look=='bison': c=[b0,b0+V((0,s*.12,0))+up*.02,b0+V((0,s*.18,0))+up*.12,b0+V((0,s*.15,0))+up*.22];r=[.04,.035,.022,.004]
            else: c=[b0,b0+up*.1-fw*.02,b0+up*.17-fw*.1,b0+up*.18-fw*.18];r=[.02,.018,.012,.003]
            part(lambda b:tube(b,smooth([(q,a,a) for q,a in zip(c,r)],4),10),bone)
    _,T,r0,r1=K['tail'];tp=[V((x,wag*(i/len(T))**1.3*2,z)) for i,(x,z) in enumerate(T)]
    part(lambda b:tube(b,smooth([(q,(r0 if i<len(T)-1 else r1*.35) if LOOKS[look]!='horse' else [r0,r1,r1*.9,.02][i],(r0 if i<len(T)-1 else r1*.35) if LOOKS[look]!='horse' else [r0,r1,r1*.9,.02][i]) for i,q in enumerate(tp)],5),10),locks if LOOKS[look] in('horse','sheep','goat') else hair('dock',dict(cow_brown='#5b2918',cow_black='#1f1c1b',bison='#3a2618')[look],.7,.2))
    if LOOKS[look]=='cow':
        q=tp[-1];part(lambda b:tube(b,smooth([(q+V((0,0,.06)),.02,.02),(q-V((0,0,.05)),.045,.045),(q-V((0,0,.2)),.008,.008)],4),8),locks)
    if K.get('mane'): # thin locks that hang from the crest of the neck to one side
        Q=random.Random(4)
        def crest(b):
            for i in range(2,poll+3):
                for k in range(5):
                    t=i+k/5;c=head[i].lerp(head[min(n-1,i+1)],k/5);d=(head[min(n-1,i+1)]-head[i]).normalized();u=d.cross(V((0,1,0)));u=-u if u.x>0 and low<.6 else u
                    if low>=.6: u=V((u.x,0,abs(u.z)))
                    a=c+u*hh[i]*.98;s=-1 if Q.random()<.82 else 1;ln=Q.uniform(.17,.27)*(1 if i<poll else .8);w=a+V((0,s*(hw[i]+.02),0))-u*.03;e=w+V((Q.uniform(-.03,.03),s*.01,-ln));tube(b,smooth([(a-V((0,s*.01,0)),.022,.02),(a.lerp(w,.6)+u*.025,.03,.018),(w,.03,.014),(e,.006,.004)],3),6)
        part(crest,locks)
    if look=='bison':
        q=next(i for i in range(n) if i/(n-1)>.8);part(lambda b:tube(b,smooth([(head[q]-up*hh[q]*.5,.09,.09),(head[q]-up*(hh[q]+.1)-fw*.03,.07,.07),(head[q]-up*(hh[q]+.24)-fw*.05,.015,.015)],4),10),locks)
    if look.startswith('cow'): part(lambda b:bmesh.ops.create_icosphere(b,subdivisions=2,radius=.13,matrix=Matrix.Translation((-.42,0,.66))@Matrix.Diagonal((1,.85,.7,1))),hair('udder','#c79484' if look=='cow_brown' else '#3a302c',.6,.05))
    for l in L:
        c,w,h=l[-1];part(lambda b:tube(b,[(V(c)+V((-.005,0,.075 if K['span']>3 else .04)),w*.86,h*.86),(V(c)+V((.012,0,0)),w*1.08,h*1.12)],12),dark)
    root=bpy.data.objects.new('root',None);S.objects.link(root)
    for x in objs: x.parent=root
    root.scale=(size,)*3;return root
def scene(samples): reset();kit.MATS.clear();light(sun=3.4,skys=.95);s=bpy.context.scene;return s
def catcher(z=0,size=60):
    bpy.ops.mesh.primitive_plane_add(size=size,location=(0,0,z));o=bpy.context.object;o.is_shadow_catcher=True;return o
CELL=160;STEPS=8;HEADS=8
WIDE,ASIDE,UNDER=1.3,.13,.11 # a cell is this much wider than the animal and holds it right of the middle, because its shadow falls to the left
def herd(folder,look):
    """8 rows of headings, a quarter turn is two rows; 8 steps in each. The point on the ground under the belly lies right of and below the middle of a cell."""
    K=KINDS[LOOKS[look]];wide=K['span']*WIDE;sheet=np.zeros((CELL*HEADS,CELL*STEPS,4),np.float32);tmp='%s/.%s.png'%(folder,look)
    for step in range(STEPS):
        scene(0);catcher();root=animal(look,step)
        for head in range(HEADS):
            root.rotation_euler=(0,0,head*math.pi/4);up=V((-R2*SIN,R2*SIN,math.cos(math.radians(EL))));side=V((R2,R2,0))
            camera(tuple(up*wide*UNDER-side*wide*ASIDE),1,CELL*2,CELL*2,elev=EL);bpy.context.scene.camera.data.ortho_scale=wide;render(tmp,int(os.environ.get('SAMPLES','40')),film=True,exposure=.5)
            im=bpy.data.images.load(tmp);a=np.array(im.pixels[:],np.float32).reshape(CELL*2,CELL*2,4);bpy.data.images.remove(im);a[...,:3]*=a[...,3:];a=(a[::2,::2]+a[1::2,::2]+a[::2,1::2]+a[1::2,1::2])/4;a[...,:3]/=np.maximum(a[...,3:],1e-4)
            a[...,3]=np.clip((a[...,3]-.05)/.95,0,1) # the ground around an animal stays as it is
            edge=np.minimum(np.minimum(np.arange(CELL),np.arange(CELL)[::-1])/6,1);a[...,3]*=edge[None]*edge[:,None]
            r=(HEADS-1-head)*CELL;sheet[r:r+CELL,step*CELL:step*CELL+CELL]=a
        print('STEP',look,step,flush=True)
    im=bpy.data.images.new('sheet',CELL*STEPS,CELL*HEADS,alpha=True);im.pixels=sheet.ravel();im.filepath_raw='%s/%s.png'%(folder,look);im.file_format='PNG';im.save();os.remove(tmp)
def close(folder,look,steps=(6,0,4)):
    scene(0);K=KINDS[LOOKS[look]]
    for i,st in enumerate(steps):
        r=animal(look,st);r.location=(R2*(i-1)*K['span']*.95,R2*(i-1)*K['span']*.95,0);r.rotation_euler=(0,0,math.radians([10,-20,45+180][i]))
    catcher();w=K['span']*3;camera((0,0,K['span']*.2),1,1200,480,elev=EL);bpy.context.scene.camera.data.ortho_scale=w;render('%s/close-%s.png'%(folder,look),48,film=True,exposure=.5)

def photo(folder,look):
    """A herd on its pasture in low light, seen from the air like a picture of land for sale. pasture_green, pasture_prairie and pasture_dry are land without animals."""
    empty=look.startswith('pasture_');scene(0);big=2.7 if empty else KINDS[LOOKS[look]]['span']/3.5;ground=look[8:] if empty else dict(bison='prairie',goat='dry').get(look,'green');s=SOIL[ground];Q=np.random.default_rng(5+len(look))
    field(ground,1);sheet(soil(ground),-260,-160,160,260,2.0,-.03,lambda x,y:(0*x,1,1));tuft=[plain('tuft%d'%j,c) for j,c in enumerate(s['tuft'])]
    def more(n,x0,y0,x1,y1,h,w):
        xy=np.stack([Q.uniform(x0,x1,n),Q.uniform(y0,y1,n)],1);xy=xy[np.hypot((xy[:,0]-54)/13,(xy[:,1]-24)/9)>1.05];i=Q.integers(0,3,len(xy))
        for j in range(3): blades(Q,xy[i==j],Q.uniform(.5,1.2,int((i==j).sum()))*h,w,tuft[j],wide=.2)
    more(90000 if ground!='dry' else 25000,10,0,85,70,.22,.014);more(90000,-90,0,10,180,.3,.03);more(60000,10,70,110,180,.3,.03)
    at=V((54-6*max(1,big),24+10*max(1,big),0)) # where the herd stands, beside the pond
    for k,(x,y,step,turn) in enumerate([] if empty else [(0,-2.2,6,30),(-4.6,1.2,4,200),(3.6,2.6,5,75),(-2.2,6.4,0,20),(-8.6,-3.4,4,310),(-10.5,4.6,6,150),(5.0,8.2,4,240),(-5.6,11.2,7,15),(-15,1.0,5,95),(1.6,14.6,4,330),(-13.6,10.4,2,35),(-19.5,7.4,4,265)]):
        o=animal(look,step,.94+.1*Q.random());o.location=at+V((x*big,y*big,0));o.rotation_euler=(0,0,math.radians(turn))
    aim=V((40,38,.2)) if empty else at+V((-3.4*big,3.4*big,.2));e,z=math.radians(27),math.radians(-45);d=V((math.cos(e)*math.cos(z),math.cos(e)*math.sin(z),math.sin(e)));cam=bpy.data.cameras.new('c');o=bpy.data.objects.new('c',cam);o.location=aim+d*34*big;o.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler();cam.lens=52;cam.clip_end=2000
    r=bpy.context.scene;r.collection.objects.link(o);r.camera=o;r.render.resolution_x,r.render.resolution_y=1008,704
    render('%s/%s.png'%(folder,look.replace('_','-',1) if empty else 'animal-'+look),int(os.environ.get('SAMPLES','64')),exposure=.6)

# ---- Land ---------------------------------------------------------------------------------------------------------------
# A field is as large as the distance from one lane to the next, so that fields of one ranch lie side by side without a seam.
FIELD,LANE=80.4,11.0
KEEP=(0,42,38,80.4) # the corner for the houses, farthest from the viewer
SOIL=dict(green=dict(base='#596a34',light='#758045',dark='#44562a',dirt='#736049',tuft=('#5f7a30','#7a8b3e','#47602a'),tree='#3f6a2e',trees=7,shrub=10),
  prairie=dict(base='#80784a',light='#9f935e',dark='#67693c',dirt='#80694c',tuft=('#9a8c4a','#b3a35e','#74753a'),tree='#56702f',trees=4,shrub=26),
  dry=dict(base='#8f7a57',light='#b0946a',dark='#7a6a43',dirt='#957c5f',tuft=('#a08f5c','#bba673','#7c7d55'),tree='#5f6d3c',trees=2,shrub=60))
PLACE=[0] # every field has its own patches
def soil(look,kind='grass'):
    """kind: grass with worn earth in it, road with soft edges, or mud around a pond."""
    s=SOIL[look];m=bpy.data.materials.new(kind);m.use_nodes=True;nt=m.node_tree;N=nt.nodes;L=nt.links.new;b=N['Principled BSDF'];b.inputs['Roughness'].default_value=.95;b.inputs['Specular IOR Level'].default_value=.1
    g=N.new('ShaderNodeNewGeometry')
    def tex(scale,detail=5,shift=0):
        q=N.new('ShaderNodeVectorMath');q.operation='ADD';q.inputs[1].default_value=(shift+PLACE[0]*173,shift*2+PLACE[0]*61,0);L(g.outputs['Position'],q.inputs[0]);n=N.new('ShaderNodeTexNoise');n.inputs['Scale'].default_value=scale;n.inputs['Detail'].default_value=detail;L(q.outputs[0],n.inputs['Vector']);return n.outputs['Fac']
    def math_(op,x,y=0.0,z=0.0):
        n=N.new('ShaderNodeMath');n.operation=op
        for i,v in enumerate((x,y,z)):
            if hasattr(v,'links'): L(v,n.inputs[i])
            else: n.inputs[i].default_value=v
        return n.outputs[0]
    def step(v,lo,hi): n=N.new('ShaderNodeMapRange');n.interpolation_type='SMOOTHSTEP';L(v,n.inputs[0]);n.inputs[1].default_value=lo;n.inputs[2].default_value=hi;return n.outputs[0]
    def mix(f,x,y):
        n=N.new('ShaderNodeMix');n.data_type='RGBA'
        if hasattr(f,'links'): L(f,n.inputs[0])
        else: n.inputs[0].default_value=f
        for v,i in((x,6),(y,7)):
            if hasattr(v,'links'): L(v,n.inputs[i])
            else: n.inputs[i].default_value=hexc(v)
        return n.outputs[2]
    at=N.new('ShaderNodeAttribute');at.attribute_name='worn';worn,calm=N.new('ShaderNodeSeparateColor'),None;L(at.outputs['Color'],worn.inputs[0]) # red: bare earth, green: how lively the field is, blue: how much of it shows
    big,mid,fine=tex(.07,4),tex(.35,5,9),tex(4.5,4,3);live=worn.outputs[1]
    if kind=='grass':
        c=mix(math_('MULTIPLY',step(big,.48,.66),live),s['base'],s['light']);c=mix(math_('MULTIPLY',step(mid,.54,.7),math_('MULTIPLY',live,.75)),c,s['dark']);c=mix(math_('MULTIPLY',step(tex(.16,6,31),.57,.68),math_('MULTIPLY',live,.25 if look=='green' else .5)),c,s['dirt'])
        c=mix(step(math_('ADD',worn.outputs[0],math_('MULTIPLY',math_('SUBTRACT',mid,.5),.9)),.35,.75),c,s['dirt'])
    else: c=mix(step(mid,.4,.65),s['dirt'],{'green':'#5f5040','prairie':'#6d5a43','dry':'#80694f'}[look])
    h=N.new('ShaderNodeHueSaturation');L(c,h.inputs['Color']);L(math_('ADD',.5,fine),h.inputs['Value']);L(h.outputs[0],b.inputs['Base Color'])
    bp=N.new('ShaderNodeBump');bp.inputs['Strength'].default_value=.5;bp.inputs['Distance'].default_value=.12;L(fine,bp.inputs['Height']);L(bp.outputs[0],b.inputs['Normal'])
    if kind!='grass': L(step(math_('ADD',worn.outputs[2],math_('MULTIPLY',math_('SUBTRACT',fine,.5),.8)),.3,.7),b.inputs['Alpha'])
    return m
def sheet(m,x0,y0,x1,y1,step,z,f):
    """A flat net whose corners carry three numbers between 0 and 1: f(x, y) for arrays."""
    nx,ny=max(1,round((x1-x0)/step)),max(1,round((y1-y0)/step));X,Y=np.meshgrid(np.linspace(x0,x1,nx+1),np.linspace(y0,y1,ny+1));P=np.stack([X.ravel(),Y.ravel(),np.full(X.size,z)],1);i=np.arange(nx)[None]+np.arange(ny)[:,None]*(nx+1);i=i.ravel()
    me=bpy.data.meshes.new('sheet');me.from_pydata(P.tolist(),[],np.stack([i,i+1,i+nx+2,i+nx+1],1).tolist());a=me.color_attributes.new('worn','FLOAT_COLOR','POINT');r,g,b=f(X.ravel(),Y.ravel());one=np.ones(X.size);a.data.foreach_set('color',np.stack([r*one,g*one,b*one,one],1).ravel());me.materials.append(m);o=bpy.data.objects.new('sheet',me);bpy.context.scene.collection.objects.link(o);return o
def plain(name,col,rough=.9,spread=.35,thin=False):
    """One color, a bit different for every blade, leaf or stone."""
    m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;L=nt.links.new;b=nt.nodes['Principled BSDF'];b.inputs['Roughness'].default_value=rough;b.inputs['Specular IOR Level'].default_value=.2;g=nt.nodes.new('ShaderNodeNewGeometry');h=nt.nodes.new('ShaderNodeHueSaturation');r=nt.nodes.new('ShaderNodeMapRange');L(g.outputs['Random Per Island'],r.inputs[0]);r.inputs[3].default_value=1-spread;r.inputs[4].default_value=1+spread;L(r.outputs[0],h.inputs['Value']);h.inputs['Color'].default_value=hexc(col);L(h.outputs[0],b.inputs['Base Color'])
    if thin: b.inputs['Transmission Weight'].default_value=0;b.inputs['Subsurface Weight'].default_value=0
    return m
def tris(P,m):
    me=bpy.data.meshes.new('tris');n=len(P)//3;me.vertices.add(n*3);me.vertices.foreach_set('co',P.ravel());me.loops.add(n*3);me.loops.foreach_set('vertex_index',np.arange(n*3));me.polygons.add(n);me.polygons.foreach_set('loop_start',np.arange(n)*3);me.materials.append(m);me.update();o=bpy.data.objects.new('tris',me);bpy.context.scene.collection.objects.link(o);return o
def blades(Q,xy,h,w,m,z=0,each=6,wide=.25):
    """Clumps of grass: a few blades around each place."""
    n=len(xy)*each;p=np.repeat(xy,each,0)+Q.normal(0,wide,(n,2));a=Q.uniform(0,6.283,n);hh=np.repeat(h,each)*Q.uniform(.6,1.2,n);dx,dy=np.cos(a)*w,np.sin(a)*w;lean=Q.normal(0,.3,(n,2))*hh[:,None];zz=np.full(n,z)
    tris(np.stack([np.stack([p[:,0]-dx,p[:,1]-dy,zz],1),np.stack([p[:,0]+dx,p[:,1]+dy,zz],1),np.stack([p[:,0]+lean[:,0],p[:,1]+lean[:,1],hh+z],1)],1).reshape(-1,3).astype(np.float32),m)
def crown(Q,c,r,leaves,m,size=.2):
    """Leaves around a few balls that touch each other."""
    k=max(7,int(14*r[0]**.5));g=Q.uniform(0,6.283,k);far=.72*np.sqrt(Q.uniform(0,1,k));up=Q.uniform(-.5,.75,k);balls=np.stack([np.cos(g)*far*r[0]*(1-.5*np.clip(up,0,1)),np.sin(g)*far*r[1]*(1-.5*np.clip(up,0,1)),up*r[2]],1);rad=Q.uniform(.34,.58,k)*min(r);i=Q.integers(0,k,leaves);d=Q.normal(0,1,(leaves,3));d/=np.linalg.norm(d,axis=1)[:,None];p=np.array(c)+balls[i]+d*(rad[i]*Q.uniform(.75,1.08,leaves))[:,None]
    u=Q.normal(0,1,(leaves,3));u/=np.linalg.norm(u,axis=1)[:,None];v=np.cross(u,d);v/=np.linalg.norm(v,axis=1)[:,None]+1e-6;s=size*Q.uniform(.6,1.3,leaves)[:,None];tris(np.stack([p-u*s*.5,p+u*s*.5,p+v*s],1).reshape(-1,3).astype(np.float32),m)
def trunk(x,y,h,r,m):
    b=bmesh.new();tube(b,[((x,y,0),r*1.5,r*1.5),((x+.05,y,h*.3),r,r),((x+.12,y+.06,h),r*.6,r*.6)],9);me=bpy.data.meshes.new('trunk');b.to_mesh(me);b.free();me.materials.append(m);me.polygons.foreach_set('use_smooth',[True]*len(me.polygons));bpy.context.scene.collection.objects.link(bpy.data.objects.new('trunk',me))
def tree(Q,x,y,s,leaf,bark,look):
    if look=='dry': trunk(x,y,1.5*s,.14*s,bark);crown(Q,(x,y,2.1*s),(1.9*s,1.9*s,1.3*s),int(7000*s),leaf,.13) # a juniper
    else: trunk(x,y,3.6*s,.24*s,bark);crown(Q,(x,y,5.0*s),(3.3*s,3.3*s,2.3*s),int(15000*s),leaf,.22)
def rocks(Q,at,m,lo=.2,hi=.6):
    for x,y in at:
        b=bmesh.new();r=Q.uniform(lo,hi);bmesh.ops.create_icosphere(b,subdivisions=2,radius=r)
        for v in b.verts: v.co*=1+.35*noise.noise(v.co*2/r+V((x,y,0)));v.co.z*=.6
        me=bpy.data.meshes.new('rock');b.to_mesh(me);b.free();me.materials.append(m);o=bpy.data.objects.new('rock',me);o.location=(x,y,r*.2);o.rotation_euler=(0,0,Q.uniform(0,6));bpy.context.scene.collection.objects.link(o)
# What stands or lies in a field besides grass, as x, y and how far animals keep away. The game knows the same places.
THINGS=[dict(path=[(40,2),(38,26),(52,44),(66,74)],trees=[(68,12),(72,19),(71,60),(74,52),(48,8),(44,12),(20,9)],rocks=[(13,22),(14,26),(50,62)]),
  dict(path=[(4,24),(30,18),(44,20)],pond=(54,24,13,9),trees=[(67,39),(72,33),(72,60),(20,12),(46,62),(27,8),(73,10)],rocks=[(38,30),(66,16),(44,11)]),
  dict(path=[(40,40),(56,58),(75,60)],trees=[(72,10),(30,10),(37,8),(66,46),(73,40),(20,13),(74,62)],bales=[(56,20),(61,24),(53,27),(64,16),(58,30)],mill=(52,58),rocks=[(36,31)])]
def far_from(x,y,line):
    best=np.full(x.shape,1e9)
    for (ax,ay),(bx,by) in zip(line,line[1:]): dx,dy=bx-ax,by-ay;t=np.clip(((x-ax)*dx+(y-ay)*dy)/(dx*dx+dy*dy),0,1);best=np.minimum(best,np.hypot(x-ax-t*dx+1.6*np.sin(y*.21),y-ay-t*dy+1.6*np.sin(x*.17)))
    return best
def field(look,k):
    import kit,ranch
    s=SOIL[look];Q=np.random.default_rng(100*k+len(look));T=THINGS[k];pond=T.get('pond')
    def worn(x,y):
        e=np.minimum(np.minimum(x,FIELD-x),np.minimum(y,FIELD-y));r=np.clip(1.1-far_from(x,y,T['path'])/1.5,0,1)*.62*np.clip(e/10,0,1)
        for q in(T.get('mill'),): r=np.maximum(r,np.clip(1.3-np.hypot(x-q[0]-2,y-q[1]+3)/6,0,.9)) if q else r
        if pond: r=np.maximum(r,np.clip(3.3-2.4*np.hypot((x-pond[0])/pond[2],(y-pond[1])/pond[3]),0,1))
        return r,np.clip(e/14,0,1),1
    PLACE[0]=k;ground=soil(look);PLACE[0]=0
    sheet(ground,-.15,-.15,FIELD+.15,FIELD+.15,1.0,0,worn)
    n=dict(green=26000,prairie=20000,dry=9000)[look];xy=Q.uniform(0,FIELD,(n,2));keep=Q.uniform(0,1,n)>worn(xy[:,0],xy[:,1])[0]*1.3
    if pond: keep&=np.hypot((xy[:,0]-pond[0])/pond[2],(xy[:,1]-pond[1])/pond[3])>1.05
    xy=xy[keep];i=Q.integers(0,3,len(xy))
    for j,c in enumerate(s['tuft']): blades(Q,xy[i==j],Q.uniform(.14,.34,int((i==j).sum())),.022,plain('tuft%d'%j,c))
    leaf,leaf2,bark,stone=plain('leaf',s['tree'],.8,.45),plain('sage',{'green':'#55702f','prairie':'#77804a','dry':'#7f8660'}[look],.9,.4),plain('bark','#4a3a2c',.9,.1),plain('stone','#8d857a' if look!='dry' else '#a07e62',.9,.1)
    for x,y in T['trees'][:s['trees']]: tree(Q,x,y,Q.uniform(.85,1.2),leaf,bark,look)
    free=lambda x,y:not(KEEP[0]<x<KEEP[2] and KEEP[1]<y<KEEP[3]) and 7<x<FIELD-7 and 7<y<FIELD-7 and not(pond and math.hypot((x-pond[0])/pond[2],(y-pond[1])/pond[3])<1.25)
    for _ in range(s['shrub']):
        x,y=Q.uniform(7,FIELD-7,2)
        if free(x,y): r=Q.uniform(.35,.8);crown(Q,(x,y,r*.45),(r,r,r*.6),int(900*r),leaf2,.1)
    rocks(Q,T['rocks'],stone)
    if pond:
        m=bpy.data.materials.new('water');m.use_nodes=True;b=m.node_tree.nodes['Principled BSDF'];b.inputs['Base Color'].default_value=hexc('#2f4a4a' if look!='dry' else '#4a5346');b.inputs['Roughness'].default_value=.06;b.inputs['Specular IOR Level'].default_value=.8
        b=bmesh.new();a=np.linspace(0,2*math.pi,72,endpoint=False);b.faces.new([b.verts.new((pond[0]+math.cos(q)*pond[2]*(.86+.09*math.sin(3*q)+.05*math.sin(5*q+1)),pond[1]+math.sin(q)*pond[3]*(.86+.09*math.sin(3*q)+.05*math.sin(5*q+1)),.03)) for q in a]);me=bpy.data.meshes.new('water');b.to_mesh(me);b.free();me.materials.append(m);bpy.context.scene.collection.objects.link(bpy.data.objects.new('water',me))
        q=Q.uniform(0,6.28,160);xy=np.stack([pond[0]+np.cos(q)*pond[2]*Q.uniform(.9,1.05,160),pond[1]+np.sin(q)*pond[3]*Q.uniform(.9,1.05,160)],1);blades(Q,xy[xy[:,0]<pond[0]],np.full(int((xy[:,0]<pond[0]).sum()),.9),.03,plain('reed','#6c7238'),each=8)
    if 'bales' in T or 'mill' in T:
        m=kit.P();ranch.mats(m);m['water']=kit.mat('trough','#2f4a4a',.1,spec=.8);G=kit.Geo()
        for x,y in T.get('bales',[]): ranch.bale(G,m,x,y,0,.8,1.4)
        if 'mill' in T: x,y=T['mill'];ranch.windmill(G,m,x,y,9.5,0);G.cyl(m['steel'],x+3.4,y-3,0,.7,1.5,28);G.cyl(m['water'],x+3.4,y-3,.6,.72,1.36,28)
        G.build()
def rail(x0,y0,x1,y1,wood,look):
    """Posts with three rails where the grass is green, and with wire on the open range."""
    b=bmesh.new();n=max(1,round(math.hypot(x1-x0,y1-y0)/3));dx,dy=(x1-x0),(y1-y0);Q=random.Random(x0*7+y0)
    def bar(p,q,w,h):
        d=(q-p);s=V((-d.y,d.x,0)).normalized()*w;u=V((0,0,h));a=[b.verts.new(c) for c in(p-s-u,p+s-u,p+s+u,p-s+u,q-s-u,q+s-u,q+s+u,q-s+u)]
        for f in((0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)): b.faces.new([a[i] for i in f])
    for k in range(n+1):
        x,y=x0+dx*k/n,y0+dy*k/n;h=1.35+Q.uniform(-.05,.05);bmesh.ops.create_cone(b,segments=8,radius1=.1,radius2=.09,depth=h,cap_ends=True,matrix=Matrix.Translation((x,y,h/2)))
    for z in((.45,.82,1.18) if look=='green' else (.4,.7,1.0,1.25)): w=(.035,.075) if look=='green' else (.014,.014);bar(V((x0,y0,z)),V((x1,y1,z)),*w)
    me=bpy.data.meshes.new('rail');b.to_mesh(me);b.free();me.materials.append(wood);bpy.context.scene.collection.objects.link(bpy.data.objects.new('rail',me))
def tracks(d): # two wheel tracks in a road, d meters from its middle
    return np.clip(1-np.abs(np.abs(d)-.85)/.5,0,1)
def lane(look,turned):
    """The road between two fields, with the fences of both. Its corner is at the start of the left fence."""
    n,w=FIELD-LANE,LANE;wood=plain('post','#8b7c69' if look=='green' else '#6f6253',.9,.25);f=lambda x,y:(0,1,np.clip(1.25-np.abs((y if not turned else x)-w/2)/2.5,0,1)*.9)
    sheet(soil(look,'road'),0,0,n if not turned else w,w if not turned else n,.5,.02,f)
    for q in(1.1,w-1.1): rail(*((0,q,n,q) if not turned else (q,0,q,n)),wood,look)
def crossing(look,sides):
    """Where lanes meet. sides: 1 goes on to larger x, 2 to smaller x, 4 to larger y, 8 to smaller y. Fences close the other sides."""
    M=LANE/2;wood=plain('post','#8b7c69' if look=='green' else '#6f6253',.9,.25)
    def f(x,y):
        r=np.zeros(x.shape)
        for bit,along,off in((1,x-M,y-M),(2,M-x,y-M),(4,y-M,x-M),(8,M-y,x-M)):
            if sides&bit: r=np.maximum(r,np.clip(1.25-np.where(along>0,np.abs(off),np.hypot(along,off))/2.5,0,1))
        return 0,1,r*.9
    sheet(soil(look,'road'),0,0,LANE,LANE,.5,.02,f);a,b=1.1,LANE-1.1;x0,x1,y0,y1=(0 if sides&2 else a),(LANE if sides&1 else b),(0 if sides&8 else a),(LANE if sides&4 else b)
    if not sides&4: rail(x0,b,x1,b,wood,look)
    if not sides&2: rail(a,y0,a,y1,wood,look)
    if not sides&1: rail(b,y0,b,y1,wood,look)
    if not sides&8: rail(x0,a,x1,a,wood,look)
def drive(look):
    """From the houses out to the lane."""
    sheet(soil(look,'road'),0,0,6,42,.5,.02,lambda x,y:(0,1,np.clip(1.2-np.abs(x-3-.8*np.sin(y*.14))/2.0,0,1)*.9*np.clip((42-y)/2,0,1)))
LAND={}
for _l in SOIL:
    for _k in range(3): LAND['field-%s-%d'%(_l,_k)]=(FIELD,FIELD,7,lambda l=_l,k=_k:field(l,k))
    LAND['lane-%s'%_l]=(FIELD-LANE,LANE,2,lambda l=_l:lane(l,False));LAND['lane-%s_turned'%_l]=(LANE,FIELD-LANE,2,lambda l=_l:lane(l,True));LAND['drive-%s'%_l]=(6,42,.5,lambda l=_l:drive(l))
    for _m in range(3,16):
        if _m not in(4,8): LAND['crossing-%s-%d'%(_l,_m)]=(LANE,LANE,2,lambda l=_l,m=_m:crossing(l,m))
    for _k in range(3): LAND['snow-%s-%d'%(_l,_k)]=LAND['field-%s-%d'%(_l,_k)]
def whiten():
    """The same field after snow fell: the ground is white, and what stands on it shows through a little."""
    for m in bpy.data.materials:
        part=dict(grass=.9,tuft=.55,leaf=.5,sage=.55,bark=.1,stone=.5,reed=.2,water=.35,straw=.6).get(m.name.rstrip('0123456789.'),0) if m.use_nodes else 0
        b=m.node_tree.nodes.get('Principled BSDF') if part else None
        if not b: continue
        c=b.inputs['Base Color'];mix=m.node_tree.nodes.new('ShaderNodeMix');mix.data_type='RGBA';mix.inputs[0].default_value=part;mix.inputs[7].default_value=(.82,.86,.92,1)
        if c.links: m.node_tree.links.new(c.links[0].from_socket,mix.inputs[6])
        else: mix.inputs[6].default_value=c.default_value
        m.node_tree.links.new(mix.outputs[2],c)
def land(folder,n):
    """Like the pictures of the city: how large, and where in it the nearest left corner of the ground lies."""
    w,d,h,f=LAND[n];scene(0);f();snow=n.startswith('snow');ground=snow or n.startswith('field')
    if snow: whiten()
    if not ground: catcher(0,400)
    e=math.radians(EL);pad=.4;x0,x1=-pad,(w+d)*R2+pad;top=d*R2*math.sin(e)+(h*math.cos(e) if not ground else h)+pad;low=-w*R2*math.sin(e)-pad;px=PX*(.5 if snow else 1)*float(os.environ.get('SMALL','1'))
    rx,ry=[math.ceil(v*px/4)*4 for v in(x1-x0,top-low)];a,b=x0+rx/px/2,top-ry/px/2;right=V((R2,R2,0));up=V((-R2*math.sin(e),R2*math.sin(e),math.cos(e)));camera(tuple(right*a+up*b),1,rx,ry,elev=EL);bpy.context.scene.camera.data.ortho_scale=max(rx,ry)/px
    render('%s/%s.png'%(folder,n),int(os.environ.get('SAMPLES','40')),film=True,exposure=.5);print('SIZE ["country/%s"] = new CitySprite(%d, %d, %gf, %gf),'%(n,round(rx*PX/px),round(ry*PX/px),round(-x0*PX,1),round(top*PX,1)),flush=True)
if __name__=='__main__':
    what,folder=sys.argv[1],os.path.abspath(sys.argv[2]);os.makedirs(folder,exist_ok=True);names=sys.argv[3:]
    for n in names or sorted(LOOKS if what!='land' else LAND): dict(herd=herd,close=close,photo=photo,land=land)[what](folder,n);print('DONE',n,flush=True)
