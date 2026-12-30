"""Where a real arm can be. Frame: x right, y up, z forward, metres, origin between the eyes of a 1.78 m man."""
import numpy as np
from scipy.optimize import minimize
H=1.78; S0=1.035; J=dict(np.load('joints.npz')); dist=lambda a,b:float(np.linalg.norm(J[a]-J[b])*S0); UA,FA,HA=dist('shoulder','elbow'),dist('elbow','wrist'),dist('wrist','pp3')   # the scan, scaled from 1.72 to 1.78 m
SH=np.array([.168,-.190,-.085])                                     # centre of the right shoulder joint, standing eye 1.63
LIM=dict(elbow=(0,145),pron=(-80,80),flex=(-65,75),dev=(-20,32))    # degrees; pron + is palm down, flex + toward palm, dev + toward little finger
R=np.radians; D=np.degrees
def nrm(v): return v/max(np.linalg.norm(v),1e-9)
def rot(v,a,t): a=nrm(a); return v*np.cos(t)+np.cross(a,v)*np.sin(t)+a*(a@v)*(1-np.cos(t))
def solve(side,W,h,n,sw,sho=None):
    """side +1 right, -1 left. W wrist, h wrist->knuckles, n out of the palm, sw elbow swing in radians (0 hangs straight down, + outward)."""
    S=SH*[side,1,1] if sho is None else sho; d=W-S; L=np.linalg.norm(d); over=max(0,L-(UA+FA)*.995); L=min(L,(UA+FA)*.995); u=nrm(d)
    a=(UA**2-FA**2+L*L)/(2*L); r=np.sqrt(max(UA**2-a*a,0)); dn=nrm(np.array([0,-1.,0])-u*(-u[1])); E=S+u*a+rot(dn,u,sw*np.sign(rot(dn,u,.01)[0]-dn[0])*side)*r
    f=nrm(W-E); up=nrm(E-S); el=D(np.arccos(np.clip(up@f,-1,1)))
    bend=nrm(-up+f*(up@f)); ant=bend                       # front of the forearm when supinated 90
    nn=nrm(n-h*(n@h)); p=nrm(nn-f*(nn@f)) if abs(nn@f)<.95 else nrm(-h+f*(h@f))   # palm as the forearm carries it
    ang=D(np.arctan2(p@np.cross(f,bend),p@bend))*side; pron=((ang+90)%360)-90-90    # 0 is thumb up at a bent elbow, + is palm down
    lp=nrm(np.cross(p,f))*side; flex=D(np.arctan2(h@p,h@f)); dev=-D(np.arcsin(np.clip(h@lp,-1,1)))
    return dict(E=E,S=S,W=W,elbow=el,twist=pron,flex=flex,dev=dev,over=over,f=f,up=up,h=h,n=nn)
PREF=dict(elbow=(85,45),twist=(5,38),flex=(-18,28),dev=(6,14))
def ache(q):
    """0 is effortless. Climbs steeply past a joint's real limit."""
    c=sum(((q[k]-a)/b)**2 for k,(a,b) in PREF.items()); lim=dict(elbow=LIM['elbow'],twist=LIM['pron'],flex=LIM['flex'],dev=LIM['dev'])
    c+=sum(20*(max(0,lo+5-q[k],q[k]-hi+5)/10)**2 for k,(lo,hi) in lim.items())
    lift=D(np.arccos(np.clip(-q['up'][1],-1,1))); out=D(np.arctan2((q['E']-q['S'])[0]*np.sign(q['S'][0]),-(q['E']-q['S'])[1]))
    return c+(max(0,lift-25)/30)**2+(max(0,abs(out-15)-15)/20)**2+(q['over']/.01)**2*4
def rodgrip(P,ax,phi,al,side,off):
    """Hand closed round a bar: P on the bar, ax toward the thumb side, phi where the palm sits round the bar, al how obliquely the bar crosses the palm."""
    ref=nrm(np.array([0,1.,0])-ax*ax[1]); out=rot(ref,ax,phi); n=-out                     # out: from bar to palm
    h=nrm(np.cross(ax,n)*side); h=nrm(rot(h,n,al*side)); W=P+out*off-h*HA*.80; return W,h,n
