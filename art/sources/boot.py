# boot print masks (white = blood): 2 treads x 3 wear stages; left foot = mirrored right foot
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
W,H=256,512; S=3
def noise(seed,cell,w=W,h=H):
    r=np.random.default_rng(seed); g=(r.random((h//cell+3,w//cell+3))*255).astype(np.uint8)
    im=Image.fromarray(g).resize((g.shape[1]*cell,g.shape[0]*cell),Image.BICUBIC); return np.asarray(im,float)[:h,:w]/255
def width(y):   # half widths left/right of the centre line of a right boot, y 0 toe .. 1 heel
    ys=[0,.03,.08,.16,.28,.40,.52,.62,.70,.80,.90,.96,1]
    inn=[0,.30,.52,.66,.70,.58,.40,.36,.42,.50,.50,.36,0]
    out=[0,.34,.56,.70,.76,.72,.62,.54,.52,.52,.50,.36,0]
    return np.interp(y,ys,inn),np.interp(y,ys,out)
def outline():
    yy,xx=np.mgrid[0:H*S,0:W*S]; y=(yy/(H*S)-.03)/.94; x=(xx/(W*S)-.5)*2/.92
    x=x-np.interp(y,[0,.3,.6,1],[-.10,0,.05,0])
    i,o=width(np.clip(y,0,1)); return (x>-i)&(x<o)&(y>0)&(y<1),x,y
M,X,Y=outline()
def tread(kind):
    if kind==0:     # lugged work boot: chevrons down the middle, blocks round the edge
        i,o=width(np.clip(Y,0,1)); e=np.minimum(X+i,o-X)
        edge=(e<.20)&(np.mod(Y*15,1)>.24)&(e>.0)
        mid=(e>.27)&(np.mod(Y*11-np.abs(X)*1.1,1)>.40)
        t=edge|mid
    else:           # combat boot: wide bars with a centre groove
        i,o=width(np.clip(Y,0,1)); e=np.minimum(X+i,o-X)
        t=(np.mod(Y*13+X*.25,1)>.34)&(np.abs(X-.02)>.05)
        t|=(e<.07)
    arch=(Y>.585)&(Y<.685); t&=~arch
    return t&M
def stage(kind,k,seed):   # k 0 wet .. 2 nearly dry
    t=Image.fromarray((tread(kind)*255).astype(np.uint8)).resize((W,H),Image.LANCZOS)
    m=np.asarray(t.filter(ImageFilter.GaussianBlur([2.2,1.5,1.3][k])),float)/255
    full=np.asarray(Image.fromarray((M*255).astype(np.uint8)).resize((W,H),Image.LANCZOS),float)/255
    n=noise(seed,40)*.55+noise(seed+1,14)*.3+noise(seed+2,4)*.15
    if k==0: a=np.clip((m+ (n-.5)*.75-.30)*5,0,1); a=np.maximum(a,full*np.clip((n-.56)*9,0,1))
    else:
        cut=[0,.47,.58][k]; a=np.clip((m-.45)*6,0,1)*np.clip((n-cut)*[0,7,7][k],0,1)
        a*=.55+.45*noise(seed+3,3)
    return np.clip(a,0,1)*(full>.02)
if __name__=='__main__':
    def l2s(x): x=np.clip(x,0,1); return np.where(x<=.0031308,x*12.92,1.055*x**(1/2.4)-.055)*255
    img=np.zeros((560,1500,3))+.62; 
    img*= (0.93+.07*noise(9,3,1500,560))[...,None]
    def put(mask,cx,cy,left,sc=.36,al=1):
        m=Image.fromarray((mask*255).astype(np.uint8)); m=m.transpose(Image.FLIP_LEFT_RIGHT) if left else m
        m=m.rotate(-90+(4 if left else -4),expand=True,resample=Image.BICUBIC); m=m.resize((int(m.width*sc),int(m.height*sc)),Image.LANCZOS)
        a=np.asarray(m,float)/255*al; y,x=int(cy-a.shape[0]/2),int(cx-a.shape[1]/2); r=img[y:y+a.shape[0],x:x+a.shape[1]]
        c=np.array((.17,.007,.005))*(a[...,None])+np.array((.30,.013,.009))*(1-a[...,None]); r[:]=r*(1-a[...,None]*.96)+c*a[...,None]*.96
    for row,kind in ((0,0),(1,1)):
        for i in range(6): put(stage(kind,[0,0,1,1,2,2][i],10*i+kind*100+3),130+i*245,95+row*270+(0 if i%2 else 95),i%2==0,.42)
    im=Image.fromarray(l2s(img).astype(np.uint8)); d=ImageDraw.Draw(im); F=ImageFont.truetype('arial.ttf',20)
    d.text((10,4),'Boot A, walking right: fresh out of the pool  ->  nearly dry',font=F,fill=(20,20,20)); d.text((10,276),'Boot B',font=F,fill=(20,20,20)); im.save('boot_preview.png')
