# BootPrints.png: 8 x 2 cells of 256 x 512; row 0 (bottom) = tread A, row 1 = tread B; columns: wet x2, half dry x3, nearly dry x3
import os,numpy as np
from PIL import Image
from boot import stage
out=np.zeros((1024,2048),np.uint8)
for kind in (0,1):
    for c,k in enumerate((0,0,1,1,1,2,2,2)):
        m=stage(kind,k,1000*kind+37*c+5); m[:4]=m[-4:]=0; m[:,:4]=m[:,-4:]=0
        y=512 if kind==0 else 0            # v up: row 0 at the bottom of the picture
        out[y:y+512,c*256:c*256+256]=(m*255).astype(np.uint8)
Image.merge('RGB',[Image.fromarray(out)]*3).save(os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../unity/BloodFlowAssets/Assets/Textures/BootPrints.png'))
