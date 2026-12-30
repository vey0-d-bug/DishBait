from grip import *
ra=nrm(acr-h0*(acr@h0)); ra=nrm(ra-n0*(ra@n0)); W0=Wr*S0; g=np.radians
def bargrip(rad=.0200,al=.62,along=.066,deep=.0215):
    a=nrm(ra*np.cos(al)+h0*np.sin(al)); p=W0+h0*along*S0+n0*(deep*S0+rad)+ra*.017; sd=bar(p,a,rad)
    q=close(sd,{**{k:(0,g(48),g(50),g(30)) for k in range(2,6)},1:(g(25),g(20),g(0),g(10),g(15))},1.5,{**{k:(1,1.4,1) for k in range(2,6)},1:(0,.8,1.2)}); return p,a,q,sd
def knobgrip(rad=.0185,long=.021):
    a=nrm(ra*.93+h0*.30-n0*.2); p=W0+h0*.092*S0+n0*(.030*S0+rad*.75)+ra*.024; sd=egg(p,a,rad,long)
    q=close(sd,{2:(0,g(38),g(48),g(28)),3:(0,g(45),g(52),g(30)),4:(.05,g(27),g(66),g(38)),5:(.08,g(36),g(66),g(38)),1:(g(30),g(25),0,g(5),g(15))},3,{2:(.3,1.2,1.2),3:(.3,1.2,1.1),4:(0,.25,.1),5:(0,0,0),1:(0,.6,1.4)}); return p,a,q,sd
if __name__=='__main__':
    import time; t=time.time(); o={}
    for nm,f in (('bar',bargrip),('knob',knobgrip)):
        p,a,q,sd=f(); print(nm,round(time.time()-t),{k:np.degrees(v).round() for k,v in q.items()}); print('   gap mm',report(sd,q)); o[nm]=(p,a,q)
    pickle.dump(o,open('grips.pkl','wb'))
