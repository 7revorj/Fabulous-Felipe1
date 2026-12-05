import re,json,sys,numpy as np
from PIL import Image
from scipy import ndimage
ROOT='/Users/teachertrevor/Ghastly/'
SRC=ROOT+'Assets/Sprites/FabulousFelipe_Sheet.png'
OUT=sys.argv[1]
a=np.array(Image.open(SRC).convert('RGBA')); H=a.shape[0]
meta=open(SRC+'.meta').read()
rects={n:tuple(map(int,r)) for n,*r in re.findall(r'name: (\S+)\n\s+rect:\n\s+serializedVersion: 2\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)',meta)}
TARGET=172
SCALE={'Idle':TARGET/205,'CelebrateAlt':TARGET/188}
def scale_for(n):
    base=n.split('_')[0]
    return SCALE.get(base,1.0)

# shared palette from all original character frames
chars=[n for n in rects if not n.startswith(('UI_','Extra_'))]
def raw(n):
    x,y,w,h=rects[n]; t=H-y-h; return a[t:t+h,x:x+w].copy()
allpx=np.concatenate([raw(n)[raw(n)[...,3]>0][:,:3] for n in chars])
pal_img=Image.fromarray(allpx.reshape(-1,1,3).astype(np.uint8)).quantize(colors=96,method=Image.Quantize.MEDIANCUT)

def clean(f):
    al=f[...,3]>0
    lab,k=ndimage.label(al); sz=np.bincount(lab.ravel()); 
    drop=np.isin(lab,np.nonzero(sz<6)[0]); drop&=lab>0
    f[drop,3]=0; f[f[...,3]==0]=0
    ys,xs=np.nonzero(f[...,3]); return f[ys.min():ys.max()+1, xs.min():xs.max()+1]

def resize(f,sx,sy):
    if abs(sx-1)<1e-3 and abs(sy-1)<1e-3: return f
    h,w=f.shape[:2]; nw,nh=max(1,round(w*sx)),max(1,round(h*sy))
    pm=f.astype(float); pm[...,:3]*=pm[...,3:4]/255
    im=Image.fromarray(pm.clip(0,255).astype(np.uint8)) # premultiplied
    r=np.array(im.resize((nw,nh),Image.LANCZOS)).astype(float)
    al=r[...,3]; out=np.zeros_like(r)
    m=al>=110
    out[m,:3]=(r[m,:3]*255/np.maximum(al[m,None],1)).clip(0,255); out[m,3]=255
    return out.astype(np.uint8)

def requant(f):
    m=f[...,3]>0
    rgb=Image.fromarray(f[...,:3]).quantize(palette=pal_img,dither=Image.Dither.NONE).convert('RGB')
    o=f.copy(); o[m,:3]=np.array(rgb)[m]; return o

def anchor_x(f):
    lab,k=ndimage.label(f[...,3]>0); sz=np.bincount(lab.ravel()); sz[0]=0
    ys,xs=np.nonzero(lab==sz.argmax()); return xs.mean()

base={}
for n in chars:
    if n.startswith('Celebrate_') and n in ('Celebrate_2','Celebrate_3'): key='CelebrateAlt'
    else: key=n.split('_')[0]
    f=clean(raw(n)); s=SCALE.get(key,1.0)
    f=resize(f,s,s); f=clean(requant(f)); base[n]=f

# frame recipes: (name, source, dx, dy_up, sx, sy)
def seq(anim,items): return [(f'{anim}_{i:02d}',)+it for i,it in enumerate(items)]
rows=[
 ('Idle', seq('Idle',[(f'Idle_{i}',0,0,1,1) for i in range(5)])),
 ('Walk', seq('Walk',sum([[(f'Walk_{i}',0,0,1,1),(f'Walk_{i}',1,3,1,1)] for i in range(4)],[]))),
 ('Run',  seq('Run', sum([[(f'Run_{i}',0,0,1,1),(f'Run_{i}',2,6,1,1)] for i in range(4)],[]))),
 ('Jump', seq('Jump',[('Jump_0',0,0,1.06,0.90),('Jump_0',0,0,1,1),('Jump_1',0,0,0.96,1.07),('Jump_1',0,0,1,1),
                      ('Jump_2',0,0,1,1),('Jump_3',0,0,1,1),('Jump_3',0,0,1.04,0.95),('Jump_0',0,0,1.08,0.88)])),
 ('Attack',seq('Attack',[('Attack_0',-6,0,1.03,0.96),('Attack_0',0,0,1,1),('Attack_1',0,0,1,1),('Attack_1',4,0,1,1),
                      ('Attack_2',0,0,1,1),('Attack_2',5,0,1,1)])),
 ('Hurt', seq('Hurt',[('Hurt_0',0,0,1,1),('Hurt_0',-8,2,1,1),('Hurt_1',-4,0,1,1),('Hurt_2',0,0,1,1)])),
 ('Die',  seq('Die', [(f'Die_{i}',0,0,1,1) for i in range(4)])),
 ('Celebrate',seq('Celebrate',[('Celebrate_0',0,0,1.05,0.93),('Celebrate_0',0,6,0.98,1.04),('Celebrate_0',0,12,1,1),('Celebrate_0',0,6,1,1),
                      ('Celebrate_1',0,0,1.05,0.93),('Celebrate_1',0,6,0.98,1.04),('Celebrate_1',0,12,1,1),('Celebrate_1',0,6,1,1)])),
 ('CelebrateAlt',seq('CelebrateAlt',[('Celebrate_2',0,0,1,1),('Celebrate_2',0,8,1,1),('Celebrate_3',0,0,1,1),('Celebrate_3',0,8,1,1)])),
]
frames=[]
for anim,items in rows:
    out=[]
    for name,src,dx,up,sx,sy in items:
        f=base[src]
        if (sx,sy)!=(1,1): f=clean(requant(resize(f,sx,sy)))
        ax=anchor_x(base[src])*f.shape[1]/base[src].shape[1]
        out.append((name,f,dx,up,ax))
    frames.append((anim,out))
PAD=4
cw=max(int(max(ax,f.shape[1]-ax)+abs(dx))*2 for _,o in frames for _,f,dx,up,ax in o)+2*PAD
ch=max(f.shape[0]+up for _,o in frames for _,f,dx,up,ax in o)+2*PAD
cw+=cw%2; ch+=ch%2
cols=max(len(o) for _,o in frames)
W,Hs=cols*cw,len(frames)*ch
sheet=np.zeros((Hs,W,4),np.uint8); slices=[]
for r,(anim,o) in enumerate(frames):
    for c,(name,f,dx,up,ax) in enumerate(o):
        x0=c*cw+cw//2-int(round(ax))+dx; y1=(r+1)*ch-PAD-up; y0=y1-f.shape[0]
        reg=sheet[y0:y1,x0:x0+f.shape[1]]; m=f[...,3]>0; reg[m]=f[m]
        slices.append(dict(name=name,anim=anim,x=c*cw,y=Hs-(r+1)*ch,w=cw,h=ch))
Image.fromarray(sheet).save(OUT,optimize=True)
json.dump(dict(cell=[cw,ch],pad=PAD,size=[W,Hs],slices=slices),open(OUT.replace('.png','.json'),'w'),indent=1)
print('cell',cw,ch,'sheet',W,Hs,'frames',len(slices))
