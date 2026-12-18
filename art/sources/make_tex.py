import numpy as np, sys
from PIL import Image, ImageFilter
OUT=sys.argv[1]
SRC=r'C:\Users\Admin\AppData\Local\Temp\claude\838757565bfd39b2\b0d033c1-421c-4137-872b-477e0e444840\images'
# 1) dark muscle: soften the painted shine spots, height from blurred brightness in alpha (like FleshMuscle.png)
m=np.asarray(Image.open(SRC+r'\2.png').convert('RGB'),float)/255
lum=m.mean(2)
hi=np.clip((lum-0.55)/0.35,0,1)[...,None]            # shine spots
med=np.asarray(Image.fromarray((m*255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(4)),float)/255
m2=m*(1-hi*0.75)+med*hi*0.75
h=np.asarray(Image.fromarray((lum*255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(3)),float)
h=(h-h.min())/(h.max()-h.min()+1e-6)*255
Image.fromarray(np.dstack([(np.clip(m2,0,1)*255).astype(np.uint8),h.astype(np.uint8)]),'RGBA').save(OUT+r'\FleshMuscleDark.png')
# 2) torn rim, unwrapped round its hole: x = angle (0..1 = full turn), y = radius from rA (y 0) to rB (y 1)
a=np.asarray(Image.open(SRC+r'\3.png').convert('RGBA'),float)/255
rgb,al=a[...,:3],a[...,3]
def s2l(x): return np.where(x<=0.04045,x/12.92,((x+0.055)/1.055)**2.4)
lin=s2l(rgb); L=lin@np.array((0.2126,0.7152,0.0722))
blood=np.clip((rgb[...,0]-rgb[...,1]*1.25-0.08)*4,0,1)
ref=np.percentile(L[al>0.5],70)
shade=np.clip(L/ref,0,1.6)/1.6
bhi=np.clip((rgb.mean(2)-0.45)/0.4,0,1)*blood            # wet shine on the blood
cx,cy,rA,rB=509.1,510.8,50.0,360.0
W,H=2048,320
u=(np.arange(W)+0.5)/W; v=(np.arange(H)+0.5)/H
th=u[None,:]*2*np.pi; r=rA+v[:,None]*(rB-rA)
X=cx+r*np.cos(th); Y=cy+r*np.sin(th)
def samp(img):
    x0=np.clip(np.floor(X).astype(int),0,1022); y0=np.clip(np.floor(Y).astype(int),0,1022); fx=X-x0; fy=Y-y0
    return img[y0,x0]*(1-fx)*(1-fy)+img[y0,x0+1]*fx*(1-fy)+img[y0+1,x0]*(1-fx)*fy+img[y0+1,x0+1]*fx*fy
ch=[samp(c) for c in (shade,blood,bhi,al)]
ch[3][-4:]=0
Image.fromarray((np.dstack(ch)*255).clip(0,255).astype(np.uint8),'RGBA').save(OUT+r'\RimTorn.png')
print("hole edge at v =",(88.3-rA)/(rB-rA))
