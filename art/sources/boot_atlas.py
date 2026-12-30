import os,numpy as np
from PIL import Image
from boot import stage
out=np.zeros((1024,2048),np.uint8)
for kind in (0,1):
    for c,k in enumerate((0,0,1,1,1,2,2,2)):
        m=stage(kind,k,1000*kind+37*c+5); m[:4]=m[-4:]=0; m[:,:4]=m[:,-4:]=0
        y=512 if kind==0 else 0
        out[y:y+512,c*256:c*256+256]=(m*255).astype(np.uint8)
Image.merge('RGB',[Image.fromarray(out)]*3).save(os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../unity/BloodFlowAssets/Assets/Textures/BootPrints.png'))
