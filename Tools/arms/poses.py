"""The game's own arm poses, read back into the workshop's scan frame."""
from hold3 import *
def _q(x): a,b,c,d=x; return np.array([[1-2*(b*b+c*c),2*(a*b-c*d),2*(a*c+b*d)],[2*(a*b+c*d),1-2*(a*a+c*c),2*(b*c-a*d)],[2*(a*c-b*d),2*(b*c+a*d),1-2*(a*a+b*b)]])
NAMES=['humerus','ulna','radius','hand']+[f'{b}{k}' for k in range(1,6) for b in CH_[k]] if (CH_:={1:['mc','pp','dp'],**{k:['pp','mp','dp'] for k in range(2,6)}}) else 0
def load(fn='poses.txt'):
    """name -> (rest-metres poses {bone:(R,t)}, always as a left arm)"""
    o={}
    for l in open(fn):
        if l[0]==" ": continue
        p=l.split(); v=np.array(list(map(float,p[1:]))).reshape(-1,7); r=p[0][0]=='R'
        if r: v=v*[1,-1,-1,1,-1,1,1]
        o[p[0]]={n:(_q(x[:4]),x[4:]) for n,x in zip(NAMES,v)}
    return o
def scanM(P):
    """as matrices for the scan's own coordinates, for skin()"""
    M={}
    for n,(Q,t) in P.items(): A=np.eye(4); A[:3,:3]=Q; A[:3,3]=t/S0-Q@Wr; M[n]=A
    T=np.eye(4); T[:3,3]=(M['humerus']@np.r_[S,1])[:3]-S; M['torso']=T; return np.diag([S0,S0,S0,1.]),M
