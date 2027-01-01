"""The white lines around a ranch on the map: rims.py <folder>. The game gives them their color. Half the size of the other pictures, because they are only lines."""
import sys,os
from PIL import Image,ImageDraw
FIELD,LANE,PX=80.4,11.0,14.6;ACROSS,DOWN=.70710678*PX,.41562694*PX
folder=os.path.abspath(sys.argv[1]);os.makedirs(folder,exist_ok=True)
for wide,deep in((1,1),(2,1),(1,2),(2,2)):
    x,y=wide*FIELD-LANE,deep*FIELD-LANE;w,h=int((x+y)*ACROSS),int((x+y)*DOWN);W,H=w//8*4,h//8*4;k=2 # four times as fine, then made smaller
    im=Image.new('L',(W*k,H*k),0);d=ImageDraw.Draw(im);sx,sy=W*k/w,H*k/h;p=lambda a,b:((a+b)*ACROSS*sx,(a-b+y)*DOWN*sy)
    for i,v in((1.2,70),(1.6,255),(3.0,0)): d.polygon([p(i,i),p(x-i,i),p(x-i,y-i),p(i,y-i)],fill=v)
    d.polygon([p(3.0,3.0),p(x-3.0,3.0),p(x-3.0,y-3.0),p(3.0,y-3.0)],fill=26)
    im=im.resize((W,H),Image.LANCZOS);o=Image.new('RGBA',(W,H),(255,255,255,0));o.putalpha(im);o.save('%s/rim-%d%d.png'%(folder,wide,deep))
