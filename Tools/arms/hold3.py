"""The separate hands on the arms: new grips in the arm's own hand space, arms solved again."""
from hand2 import K0,H_,N,RA; import posehold as ph; from posehold import *
R_=frame(h0,n0)@frame(H_,N).T; G2=pickle.load(open('grips2.pkl','rb'))
def conv(k): g_=G2[k]; return W0+R_@(g_['p']-K0),R_@g_['a'],g_['q']
ph.GR=GR=dict(bar=conv('bar'),knob=conv('knob'))
if __name__=='__main__':
    from multiprocessing import Pool; print('thumb side agrees',(R_@RA)@ra); f=lambda a:{k:np.round(v,2).tolist() for k,v in a.items()}
    with Pool(4) as Po:
        L=[Po.apply_async(solve_left,(l,)) for l in (15,43,78)]; Rr=[[Po.apply_async(solve_right,(l,t)) for t in (0,1.57,3.14,4.71)] for l in (15,43,78)]; res={}
        for l,a,rs in zip((15,43,78),L,Rr):
            o,q,x,c=a.get(); print(l,'L',round(c,2),f(o[2]),x.round(2)); res[l,'L']=(o,q)
            for t,b in zip((0,90,180,270),rs): o,q,x,c=b.get(); print('  R',t,round(c,2),f(o[2]),x.round(2)); res[l,t]=(o,q)
    pickle.dump(res,open('poses3.pkl','wb'))
