"""Grips for everything the game puts in the hands. Rods, net and tail are one family by thickness, so any handle between them works too."""
from grip2 import *
KN=(.0166,.019)
def walk(al,rs,start):
    R=start; o={}
    for r in rs: R=bargrip(r=r,al0=al,warm=R[4]); o[r]=R
    return o
def job(k):
    if k=='knob': return {('knob',):knobgrip(*KN)}
    S0_=bar_at(.65); o={('bar',.020):S0_}
    rs=[.018,.016,.014,.012] if k=='thin' else [.023,.026] if k=='thick' else [.024,.029,.035,.042,.050]
    al=.65 if k!='wide' else .5
    return {**o,**{('bar',r):v for r,v in walk(al,rs,S0_).items()}} if k!='wide' else {('cradle',r):v for r,v in walk(al,rs,S0_).items()}
def jobj(k):
    r={}
    for n,(o,q,c,M,x) in job(k).items():
        sd=o.pop('f'); r[n]=(o,q,c,x,inside(M),{a:round(float(sd(X).min())*1000,1) for a,X in zip(PAD,pads(list(PAD),M)) if a[:2] in('mp','dp','pa')})
    return r
if __name__=='__main__':
    from multiprocessing import Pool; import time
    with Pool(4) as P: R=P.map(jobj,['knob','thin','thick','wide'],1)
    out={}; [out.update(r) for r in R]
    for k in sorted(out,key=str): o,q,c,x,ins,gap=out[k]; print(k,round(c,1),'inside',ins,'gap',gap,{a:np.degrees(b).round().astype(int).tolist() for a,b in q.items()})
    pickle.dump(out,open('grips5.pkl','wb'))
