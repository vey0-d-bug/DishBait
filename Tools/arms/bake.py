"""Skin, nail and cloth maps in 4K for the game. Every mark is computed for the texel it lands on, not copied from a mesh."""
import sys, os, numpy as np, time, zlib, struct
import numba as nb
from sculpt import *; import sculpt, join
OUT='PlayerArms/'; os.makedirs(OUT,exist_ok=True); N_=4096
def png(fn,a):
    """8-bit PNG, first row at the top"""
    a=np.ascontiguousarray(a); h,w,c=a.shape; raw=np.zeros((h,1+w*c),np.uint8); raw[:,0]=2; f=a.reshape(h,-1); raw[1:,1:]=f[1:]-f[:-1]; raw[0,1:]=f[0]; ck=lambda t,d:struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d)); open(fn,'wb').write(b'\x89PNG\r\n\x1a\n'+ck(b'IHDR',struct.pack('>IIBBBBB',w,h,8,{3:2,4:6}[c],0,0,0))+ck(b'IDAT',zlib.compress(raw.tobytes(),6))+ck(b'IEND',b''))
u8=lambda x:(np.clip(x,0,1)*255+.5).astype(np.uint8); srgb=lambda c:np.where(c<=.0031308,c*12.92,1.055*np.maximum(c,1e-9)**(1/2.4)-.055)
def uvs(lv):
    """uvmap.py's unwrapping, a little inside the picture's edge, for every corner of the finer faces."""
    U=np.load('uv2.npy').astype(float); lo,hi=U.reshape(-1,2).min(0),U.reshape(-1,2).max(0); U=(U-lo)/(hi-lo).max()*.992+.004
    for _ in range(lv): m=(U+np.roll(U,-1,1))/2; U=np.stack([U,m,np.repeat(U.mean(1,keepdims=True),4,1),np.roll(m,1,1)],2).reshape(-1,4,2)
    return U
@nb.njit(cache=True)
def raster(U,n,ids,bar):
    cover=0
    for f in range(len(U)):
        for t in range(2):
            a=U[f,0]*n-.5; b=U[f,1+t]*n-.5; c=U[f,2+t]*n-.5; d=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
            if abs(d)<1e-12: continue
            x0=max(0,int(np.floor(min(a[0],b[0],c[0])))-1); x1=min(n-1,int(np.ceil(max(a[0],b[0],c[0])))+1); y0=max(0,int(np.floor(min(a[1],b[1],c[1])))-1); y1=min(n-1,int(np.ceil(max(a[1],b[1],c[1])))+1); 
            for y in range(y0,y1+1):
                for x in range(x0,x1+1):
                    v=((x-a[0])*(c[1]-a[1])-(y-a[1])*(c[0]-a[0]))/d; w=((b[0]-a[0])*(y-a[1])-(b[1]-a[1])*(x-a[0]))/d; e=-1e-4
                    if v>=e and w>=e and v+w<=1-e:
                        if ids[y,x]>=0: cover+=1
                        ids[y,x]=f*2+t; bar[y,x,0]=v; bar[y,x,1]=w
    return cover
@nb.njit(parallel=True,cache=True,fastmath=True)
def cells(P,s,seed):
    """Distance to the nearest border between skin cells, 0 on the border."""
    o=np.empty(len(P),np.float32)
    for i in nb.prange(len(P)):
        x,y,z=P[i,0]*s,P[i,1]*s,P[i,2]*s; ix,iy,iz=int(np.floor(x)),int(np.floor(y)),int(np.floor(z)); d1=9.; d2=9.
        for a in range(-1,2):
            for b in range(-1,2):
                for c in range(-1,2):
                    h=((ix+a)*73856093)^((iy+b)*19349663)^((iz+c)*83492791)^seed; h=(h*1103515245+12345)&0x7fffffff; r0=(h&1023)/1023.; h=(h*1103515245+12345)&0x7fffffff; r1=(h>>5&1023)/1023.; h=(h*1103515245+12345)&0x7fffffff; r2=(h>>9&1023)/1023.
                    d=np.sqrt((ix+a+r0-x)**2+(iy+b+r1-y)**2+(iz+c+r2-z)**2)
                    if d<d1: d2=d1; d1=d
                    elif d<d2: d2=d
        o[i]=d2-d1
    return o
GEO=('tendon','knuckle','valley')
G5=pickle.load(open('grips5.pkl','rb')); QM={k:tuple(np.mean([G5['bar',.016][1][k],G5['knob',][1][k]],0)) for k in range(1,6)}
def weightof(key,q):
    if key[0] in('folds','crease'): k,i=key[1:]; fl=np.degrees(q[k][i] if k>1 else q[1][2+i]); return (1-.72*sm(15,75,fl)) if key[0]=='folds' else 1+.5*sm(10,60,fl)
    if key[0]=='knuckle': return .35+.9*sm(5,60,np.degrees(q[key[1]][1]))
    if key[0]=='tendon': return 1.15-.35*sm(20,70,np.degrees(q[key[1]][1]))
    return 1.
def marks(V,W,n,q,micro=True):
    """height of the broad shapes, height of the fine marks, colour, occlusion, smoothness, thickness"""
    _,L,C=layout(V,W,None,n); hg=np.zeros(len(V)); hd=np.zeros(len(V))
    for k,l in L.items():
        if k[0] in GEO: hg+=l*weightof(k,q)
        else: hd+=l*weightof(k,q)
    red=C['red']
    for k,(ct,s,tt,nb_,hw,v0,v1,low) in BED.items():
        u=V-ct; a,b_=u@s,u@tt; m=(W[:,SEGH.index(f'dp{k}')]>.6)&(n@nb_>-.1); r=(np.maximum(np.abs(a)/hw,np.abs((b_-(v0+v1)/2)/((v1-v0)/2)))-1)*hw; hd+=m*(b_<v1-.0015)*bump(r-.0011,.0009)*.00035; red=np.where(m,np.maximum(red,.45*bump(r-.001,.0015)),red)
    palm=C['palm']; pits=0
    if micro:
        c1=np.clip(cells(V,1450.,11)/.22,0,1); c2=np.clip(cells(V,610.,29)/.2,0,1); back=1-palm; hd+=(c1-1)*(.000030*back+.000010*palm)+(c2-1)*(.000042*back+.000012*palm)+wob(V,5200,51)*.000004; pits=(1-c1)*.5+(1-c2)*.5
        for k in range(1,6):                                     # the ridges of the fingertips and, wider apart, of the pads below them
            t=td[2] if k==1 else nrm(PT[k][3]-PT[k][2]); b=TB if k==1 else -N; b=nrm(b-t*(b@t)); s=np.cross(b,t); u=V-(PT[k][3]-t*.0125); x,y=u@s+wob(V,230,k+200)*.0007,u@t+wob(V,190,k+210)*.0008; rr=np.sqrt(x*x*1.25+np.maximum(y,0)**2+(np.minimum(y,0)*.32)**2+1e-9); m=sm(.55,.9,W[:,SEGH.index(f'dp{k}')])*sm(-.05,.45,-(n@b)); hd+=m*np.sin(rr*2*np.pi/.00050)*.000016
        d=W[:,1]*palm*sm(.2,.6,n@N); hd+=d*np.sin(((V-K0)@H_+wob(V,45,220)*.006)*2*np.pi/.00055)*.000009
    hd+=wob(V,900,3)*.00004+wob(V,330,4)*.00007
    base=np.array([.40,.205,.128]); pal=np.array([.52,.285,.200]); redc=np.array([.47,.165,.108]); f=lambda x:x[:,None]; mot=wob(V,95,11)*.5+wob(V,260,12)*.5; c=base*(1-f(palm))+pal*f(palm); r=f(red)*.55; c=c*(1-r)+redc*r; c=c*(1+.13*f(mot)*np.array([.5,1,1.1])); c=c*(1-f(C['vein'])*np.array([.22,.08,0])); c=c*(1-f(C['dark'])*np.array([.30,.42,.45]))
    if micro: fr=np.clip(wob(V,1900,61)-.75,0,1)*(1-palm)*(wob(V,60,62)>-.1); c=c*(1-f(fr)*np.array([.35,.5,.55])); c=c*(1-f(pits)*.10)
    occ=np.clip(1-.55*C['dark']-.10*pits,0,1); sm_=.47+.07*wob(V,420,71)-.06*palm+.05*red-.10*pits; return hg,hd,np.clip(c,0,1),occ,np.clip(sm_,0,1)
def surface4():
    V,W,F=refine(4); V=join.eased(4); return V,W,F,normals(V,F)
def hand():
    t0=time.time(); nails(chain(FREE)); V,W,F,n=surface4(); U=uvs(4); ids=np.full((N_,N_),-1,np.int32); bar=np.zeros((N_,N_,2),np.float32); over=raster(U,N_,ids,bar); ys,xs=np.nonzero(ids>=0); print('texels used %.0f%%'%(100*len(ys)/N_**2),'overlap',over,'faces',len(F),round(time.time()-t0)); 
    K=len(ys); P=np.empty((K,3),np.float32); h=np.empty(K,np.float32); col=np.empty((K,3),np.float32); occ=np.empty(K,np.float32); smo=np.empty(K,np.float32)
    def part(sl):
        i=ids[ys[sl],xs[sl]]; f,t=i//2,i%2; b=bar[ys[sl],xs[sl]].astype(float); v0,v1,v2=F[f,0],F[f,1+t],F[f,2+t]; w0,w1,w2=1-b.sum(1),b[:,0],b[:,1]; mix=lambda A:A[v0]*w0[:,None]+A[v1]*w1[:,None]+A[v2]*w2[:,None]; p=mix(V); nn=mix(n); nn/=ln(nn)[:,None]; P[sl]=p; hg,hd,c,o,s=marks(p,mix(W),nn,QM); h[sl]=hd; col[sl]=c; occ[sl]=o; smo[sl]=s
    from concurrent.futures import ThreadPoolExecutor
    sl=[slice(a,min(K,a+300000)) for a in range(0,K,300000)]; part(sl[0])
    with ThreadPoolExecutor(int(os.environ.get('BT','3'))) as ex: list(ex.map(part,sl[1:]))
    print('marks',round(time.time()-t0)); mask=ids>=0; PI=np.zeros((N_,N_,3),np.float32); PI[ys,xs]=P; HI=np.zeros((N_,N_),np.float32); HI[ys,xs]=h
    def grad(A,ax):
        f=np.roll(A,-1,ax)-A; b=A-np.roll(A,1,ax); mf=mask&np.roll(mask,-1,ax); mb=mask&np.roll(mask,1,ax); e=(lambda m:m[...,None]) if A.ndim==3 else (lambda m:m); c=mf.astype(np.float32)+mb; return (f*e(mf)+b*e(mb))/e(np.maximum(c,1))
    Pu,Pv=grad(PI,1)[ys,xs],grad(PI,0)[ys,xs]; hu,hv=grad(HI,1)[ys,xs],grad(HI,0)[ys,xs]; lu=np.maximum(ln(Pu),1e-7); T=Pu/lu[:,None]; a=(Pv*T).sum(1); b=np.maximum(ln(Pv-T*a[:,None]),1e-7); gT=hu/lu; gB=(hv-a*gT)/b; bad=(lu<2e-6)|(b<2e-6); gT[bad]=gB[bad]=0; g_=np.hypot(gT,gB); lim=np.minimum(1,1.6/np.maximum(g_,1e-6)); nt=np.stack([-gT*lim,-gB*lim,np.ones(K)],1); nt/=ln(nt)[:,None]; print('texel mm',(np.median(lu)*1000).round(3),(np.median(b)*1000).round(3),'steep',(g_>1.6).mean().round(4))
    from scipy.ndimage import distance_transform_edt
    near=distance_transform_edt(~mask,return_distances=False,return_indices=True)     # colours run on past the edge of the unwrapping
    def out(nm,X): I=np.zeros((N_,N_,X.shape[1]),np.uint8); I[ys,xs]=u8(X); I=I[near[0],near[1]]; png(OUT+f'ArmSkin_{nm}.png',I[::-1])
    out('BaseColor',srgb(col)); out('Normal',nt*.5+.5); out('Mask',np.stack([np.zeros(K),occ,np.ones(K),smo],1)); np.savez_compressed('texelsize.npz',lu=lu[::50],b=b[::50]); print('hand',round(time.time()-t0),'s')
def nail():
    n=1024; Y,X=np.mgrid[0:n,0:n]/n; k=(X*5).astype(int); u=(X*5-k)*2-1; v=Y; lun=1-sm(.75,1.,np.hypot(u/.62,(v-.02)/.24)); fr=sm(.90,.93,v+.02*u*u); st=np.sin(u*47+k*2+1.5*np.sin(u*13+k)); c=np.array([.58,.30,.225])*np.ones((n,n,1))*(1+.03*st[...,None]); e=lambda a:a[...,None]; c=c*(1-e(lun)*.6)+np.array([.68,.50,.42])*e(lun)*.6; c=c*(1-e(fr))+np.array([.72,.58,.46])*e(fr); g=np.gradient(st,axis=1)*.6; nt=np.stack([-g,0*g,np.ones_like(g)],-1); nt/=np.linalg.norm(nt,axis=-1,keepdims=True)
    png(OUT+'ArmNail_BaseColor.png',u8(srgb(c))[::-1]); png(OUT+'ArmNail_Normal.png',u8(nt*.5+.5)[::-1]); png(OUT+'ArmNail_Mask.png',u8(np.stack([0*u,np.ones_like(u),np.ones_like(u),.66+.03*st],-1))[::-1])
def cloth():
    """A twill, 12 cm to the tile, 5 threads to 3 mm, that meets itself at every edge."""
    n=N_; t0=time.time(); y,x=np.mgrid[0:n,0:n].astype(np.float32)/n; Y=200; r=np.random.RandomState(4); from scipy.ndimage import gaussian_filter
    def noise(s,seed): a=np.random.RandomState(seed).randn(n//4,n//4).astype(np.float32); a=gaussian_filter(a,s/4,mode='wrap'); a/=a.std(); from scipy.ndimage import zoom; return np.kron(a,np.ones((4,4),np.float32)) if s<16 else gaussian_filter(np.kron(a,np.ones((4,4),np.float32)),3,mode='wrap')
    wx,wy=noise(70,1)*.0011,noise(70,2)*.0011; a,b=(x+wx)*Y,(y+wy)*Y; ia,ib=np.floor(a).astype(int)%Y,np.floor(b).astype(int)%Y; fa,fb=a-np.floor(a)-.5,b-np.floor(b)-.5; up=((ia+ib)%4)<2
    round_=lambda f:np.sqrt(np.maximum(0,1-(f/.54)**2)); wt=r.normal(1,.06,(2,Y)).astype(np.float32)
    # each thread rises over two and dives under two
    pa=((ib+ia)%4+fb+.5)/4; pb=((ia+ib)%4+fa+.5)/4; A=round_(fa)*wt[0][ia]*.62+.42*np.sin((pa)*2*np.pi); B=round_(fb)*wt[1][ib]*.62-.42*np.sin((pb)*2*np.pi); top=A>B; h=np.maximum(A,B); tw=np.where(top,np.sin((b*5+fa*3.4)*2*np.pi/1.),np.sin((a*5+fb*3.4)*2*np.pi/1.)); h=h+.10*tw; fz=noise(4,7); h=h+.05*fz; hm=h*.00013; px=.12/n
    gx=(np.roll(hm,-1,1)-np.roll(hm,1,1))/(2*px); gy=(np.roll(hm,-1,0)-np.roll(hm,1,0))/(2*px); nt=np.stack([-gx,-gy,np.ones_like(gx)],-1); nt/=np.linalg.norm(nt,axis=-1,keepdims=True); dep=np.clip((h-h.min())/(np.percentile(h,99)-h.min()),0,1); fade=noise(150,8)*.06+noise(40,9)*.04
    tone=np.where(top,wt[0][ia],wt[1][ib]); c=np.where(top[...,None],np.array([.074,.080,.041]),np.array([.063,.070,.036]))*(tone*(.62+.5*dep)*(1+fade)*(1+.05*fz))[...,None]
    png(OUT+'ArmCloth_BaseColor.png',u8(srgb(c))[::-1]); png(OUT+'ArmCloth_Normal.png',u8(nt*.5+.5)[::-1]); png(OUT+'ArmCloth_Mask.png',u8(np.stack([0*dep,.55+.45*dep,np.ones_like(dep),.20+.10*dep],-1))[::-1]); print('cloth',round(time.time()-t0),'s')
if __name__=='__main__': {'hand':hand,'nail':nail,'cloth':cloth}[sys.argv[1]]()
