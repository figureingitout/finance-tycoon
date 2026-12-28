# The app icon: three buildings that rise like a chart. python art/icon.py 1024 32 app/ios/icon.png
import os, sys
from kit import *
reset(); m=P(); R=random.Random(5); G=Geo()
m['ground']=mat('ground','#1d232c',.55,noise=.05)
G.flat(m['ground'],-200,-200,200,200,0)
m['cw']=mat('cwi','#4ea1ff',.12,metal=.55,emit=.16); W=8.4
def b(x,y,fl,st,wall,lit,ant):
    bldg(G,m,R,x,y,W,W,fl,st,wall,'frame',lit=lit)
    top=fl*FH+1; c=(x+W/2,y+W/2); G.box(m['trim' if wall!='x' else 'mull'],c[0]-1.6,c[1]-1.6,top-.5,c[0]+1.6,c[1]+1.6,top+1.2,True); G.cyl(m['steel'],c[0],c[1],top+1.2,top+ant,.5,12,.32)
# seen from the lower right corner, a step along (1,1) goes to the right
b(-10.6-W/2,-10.6-W/2,4,'big','concrete',.62,6)
b(-W/2,-W/2,7,'punch','redbrick',.7,7)
b(10.6-W/2,10.6-W/2,10,'cw','x',.6,8)
G.build()
light(sun=3.2,elev=26,az=-12,skys=.42)
w=int(sys.argv[1]); camera((0,0,16.4),49.5,w,w,elev=24,az=-45)
render(os.path.abspath(sys.argv[3]),int(sys.argv[2]),exposure=.35)
