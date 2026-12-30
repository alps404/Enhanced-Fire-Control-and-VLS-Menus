# Draws the console textures and makes the sounds. All original, procedural.
import numpy as np, wave, os
from PIL import Image, ImageDraw, ImageFilter, ImageFont
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','src','assets'); rng=np.random.default_rng(7)
def premul(im):   # the UI blends premultiplied colours
    a=np.asarray(im.convert('RGBA')).astype(float); a[...,:3]*=a[...,3:]/255; return Image.fromarray(a.round().astype('uint8'),'RGBA')
def blur(a,s):   # wraps, so the tile has no seams
    n=a.shape[0]; f=np.fft.fftfreq(n); g=np.exp(-2*(np.pi*s)**2*(f[:,None]**2+f[None,:]**2)); return np.real(np.fft.ifft2(np.fft.fft2(a)*g))
def norm(a): return (a-a.mean())/a.std()
# --- hammered naval enamel, grey-green
n=512; bumps=norm(blur(rng.normal(size=(n,n)),3.2)); fine=norm(blur(rng.normal(size=(n,n)),.7)); wide=norm(blur(rng.normal(size=(n,n)),60))
light=np.roll(bumps,1,0)-np.roll(bumps,-1,0)+.6*(np.roll(bumps,1,1)-np.roll(bumps,-1,1)); v=norm(light)*3.4+fine*1.1+wide*2.2
img=np.stack([62+v,71+v,69+v],-1)
im=Image.fromarray(np.clip(img,0,255).astype('uint8')); d=ImageDraw.Draw(im,'RGBA')
for _ in range(16):
    x,y=rng.integers(0,n,2); l=rng.integers(8,46); a=rng.uniform(0,3.14); d.line([(x,y),(x+l*np.cos(a),y+l*np.sin(a))],fill=(190,200,196,int(rng.integers(14,38))),width=1)
im.save(f'{OUT}/panel.png')
# --- display glass
n=128; g=np.zeros((n,n,3)); g[:]=(9,19,18); g[::4]+=(4,8,7); g+=norm(blur(rng.normal(size=(n,n)),.8))[...,None]*.7
Image.fromarray(np.clip(g,0,255).astype('uint8')).save(f'{OUT}/glass.png')
# --- hazard stripes
n=48; yy,xx=np.mgrid[0:n,0:n]; s=((xx+yy)//12)%2
h=np.where(s[...,None]==0,np.array([196,152,32]),np.array([24,24,22])).astype(float)+norm(blur(rng.normal(size=(n,n)),.8))[...,None]*3
Image.fromarray(np.clip(h,0,255).astype('uint8')).save(f'{OUT}/hazard.png')
# --- slotted screw
S=8; c=Image.new('RGBA',(24*S,24*S)); d=ImageDraw.Draw(c)
d.ellipse([1*S,1.6*S,23*S,23.6*S],fill=(0,0,0,130)); d.ellipse([1.6*S,1.4*S,22.4*S,22.2*S],fill=(58,62,62,255)); d.ellipse([2.4*S,2*S,21.6*S,21*S],fill=(134,140,138,255)); d.ellipse([3.4*S,3.4*S,20.8*S,20.8*S],fill=(112,118,116,255))
d.line([(6*S,16.6*S),(18*S,7*S)],fill=(28,30,30,255),width=int(2.6*S)); d.line([(6.6*S,17.6*S),(18.6*S,8*S)],fill=(170,176,174,255),width=int(.6*S))
premul(c.resize((24,24),Image.LANCZOS)).save(f'{OUT}/screw.png')
# --- three-way lever switch: 0 automatic (left), 1 semi-automatic (middle), 2 hold (right)
W,H,S=300,116,3
F=lambda z:ImageFont.truetype('/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf',int(z*S))
for file,title,third,pos in [(*k,p) for k in (('switch','VLS DEFENSE MODE','HOLD'),('ciws','CIWS MODE','OFF'),('decoy','COUNTERMEASURES','OFF'),('arm','ARM LAUNCHERS','MANUAL'),('gun','NAVAL GUNS','HOLD')) for p in range(3)]:
    im=Image.new('RGBA',(W*S,H*S)); d=ImageDraw.Draw(im)
    d.rounded_rectangle([0,0,W*S-1,H*S-1],7*S,fill=(10,11,11,255)); d.rounded_rectangle([1*S,1*S,(W-1)*S,(H-1)*S],6*S,fill=(27,29,29,255)); d.rounded_rectangle([1*S,1*S,(W-1)*S,3*S],2*S,fill=(66,70,70,255))
    d.text((W*S/2,11*S),title,font=F(10),fill=(226,226,214,255),anchor='mm')
    xs=[52,150,248]; names=['AUTOMATIC','SEMI-AUTO',third]; cols=[(92,226,120),(255,186,62),(246,74,58)]
    glow=Image.new('RGBA',im.size); gd=ImageDraw.Draw(glow)
    for i,x in enumerate(xs):
        on=i==pos; k=cols[i] if on else tuple(int(q*.22+10) for q in cols[i])
        if on: gd.ellipse([(x-13)*S,(29-13)*S,(x+13)*S,(29+13)*S],fill=k+(150,))
        d.ellipse([(x-7.5)*S,(29-7.5)*S,(x+7.5)*S,(29+7.5)*S],fill=(92,96,95,255)); d.ellipse([(x-6)*S,(29-6)*S,(x+6)*S,(29+6)*S],fill=(12,12,12,255)); d.ellipse([(x-5)*S,(29-5)*S,(x+5)*S,(29+5)*S],fill=k+(255,))
        d.ellipse([(x-3)*S,(29-4)*S,(x+.4)*S,(29-1.4)*S],fill=(255,255,255,170 if on else 45))
        d.text((x*S,45*S),names[i],font=F(9),fill=(240,240,228,255) if on else (150,154,150,255),anchor='mm')
    im=Image.alpha_composite(im,glow.filter(ImageFilter.GaussianBlur(5*S))); d=ImageDraw.Draw(im)
    cx,cy=150,88
    d.arc([(cx-62)*S,(cy-26)*S,(cx+62)*S,(cy+40)*S],200,340,fill=(120,124,120,255),width=S)
    d.ellipse([(cx-23)*S,(cy-19)*S,(cx+23)*S,(cy+23)*S],fill=(0,0,0,255)); d.ellipse([(cx-22)*S,(cy-20)*S,(cx+22)*S,(cy+20)*S],fill=(72,77,76,255)); d.ellipse([(cx-19)*S,(cy-18)*S,(cx+19)*S,(cy+17)*S],fill=(104,110,108,255)); d.ellipse([(cx-14)*S,(cy-13)*S,(cx+14)*S,(cy+13)*S],fill=(20,21,21,255))
    ex,ey=[(cx-66,cy-10),(cx,cy-22),(cx+66,cy-10)][pos]
    sh=Image.new('RGBA',im.size); sd=ImageDraw.Draw(sh)
    def lever(dr,ox,oy,cs):
        a=np.array([cx,cy],float); b=np.array([ex,ey],float); u=(b-a)/np.linalg.norm(b-a); p=np.array([-u[1],u[0]])
        for w0,w1,col,off in cs:
            q=[a+p*w0+off,b+p*w1+off,b-p*w1+off,a-p*w0+off]; dr.polygon([((x+ox)*S,(y+oy)*S) for x,y in q],fill=col); e=b+off; dr.ellipse([(e[0]+ox-w1)*S,(e[1]+oy-w1)*S,(e[0]+ox+w1)*S,(e[1]+oy+w1)*S],fill=col); e=a+off; dr.ellipse([(e[0]+ox-w0)*S,(e[1]+oy-w0)*S,(e[0]+ox+w0)*S,(e[1]+oy+w0)*S],fill=col)
    lever(sd,3,6,[(6,10,(0,0,0,170),np.zeros(2))]); im=Image.alpha_composite(im,sh.filter(ImageFilter.GaussianBlur(2.5*S))); d=ImageDraw.Draw(im)
    lever(d,0,0,[(5.5,9.5,(70,74,73,255),np.zeros(2)),(4.6,8.4,(150,156,153,255),np.array([-.4,-.6])),(2.6,5.2,(196,201,198,255),np.array([-1.0,-1.8])),(1.0,2.2,(236,240,238,255),np.array([-1.6,-3.0]))])
    premul(im.resize((W*2,H*2),Image.LANCZOS)).save(f'{OUT}/{file}{pos}.png')
# --- small two-way switch with a lamp at the right
for on in (0,1):
    q=8; im=Image.new('RGBA',(44*q,22*q)); d=ImageDraw.Draw(im)
    d.rounded_rectangle([0,0,44*q-1,22*q-1],4*q,fill=(8,9,9,255)); d.rounded_rectangle([q,q,43*q,21*q],3*q,fill=(38,41,41,255))
    d.rounded_rectangle([5*q,6*q,29*q,16*q],5*q,fill=(6,7,7,255)); d.rounded_rectangle([5*q,6*q,29*q,16*q],5*q,outline=(104,110,108,255),width=q)
    x=23 if on else 11; d.ellipse([(x-7)*q,4.6*q,(x+7)*q,18.6*q],fill=(0,0,0,150)); d.ellipse([(x-6.5)*q,4.5*q,(x+6.5)*q,17.5*q],fill=(120,126,123,255)); d.ellipse([(x-5)*q,5.4*q,(x+4.4)*q,14.8*q],fill=(196,201,198,255)); d.ellipse([(x-3.4)*q,6.4*q,(x+1)*q,10.4*q],fill=(240,243,241,255))
    k=(92,226,120) if on else (34,58,40); g=Image.new('RGBA',im.size); gd=ImageDraw.Draw(g)
    if on: gd.ellipse([30*q,4*q,44*q,18*q],fill=k+(150,))
    im=Image.alpha_composite(im,g.filter(ImageFilter.GaussianBlur(2*q))); d=ImageDraw.Draw(im); d.ellipse([33*q,7*q,41*q,15*q],fill=(12,12,12,255)); d.ellipse([34*q,8*q,40*q,14*q],fill=k+(255,))
    premul(im.resize((88,44),Image.LANCZOS)).save(f'{OUT}/toggle{on}.png')
# --- sounds: 44.1 kHz mono. Short resonances struck by a click, like a key, a console push-button and a toggle.
R=44100
def hit(t0,length,modes,noise,decay):
    t=np.arange(int(length*R))/R; x=sum(a*np.sin(2*np.pi*f*t+p)*np.exp(-t/d) for f,a,d,p in modes)
    e=rng.normal(size=t.size)*np.exp(-t/decay)*noise; e=np.convolve(e,[.3,.4,.3],'same'); y=(x+e)*np.minimum(1,t/.0004); return np.concatenate([np.zeros(int(t0*R)),y])
def mix(*p):
    y=np.zeros(max(map(len,p)))
    for q in p: y[:len(q)]+=q
    return y
def save(name,y,peak):
    y=y/np.abs(y).max()*peak; k=int(.004*R); y[-k:]*=np.linspace(1,0,k)
    with wave.open(f'{OUT}/{name}.wav','wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((y*32767).astype('<i2').tobytes())
save('select',hit(0,.045,[(3100,.5,.004,0),(1750,.4,.006,1)],.55,.0022),.42)
save('button',mix(hit(0,.10,[(420,.9,.012,0),(1180,.45,.007,1),(2600,.2,.004,2)],.6,.004),.55*hit(.062,.07,[(620,.6,.008,0),(1900,.4,.005,1)],.5,.003)),.6)
save('switch',mix(.5*hit(0,.05,[(900,.5,.006,0),(2400,.3,.004,1)],.5,.003),hit(.034,.16,[(260,1,.020,0),(760,.7,.014,1),(1650,.5,.010,2),(3400,.25,.006,0)],.9,.006)),.8)
