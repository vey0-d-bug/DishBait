import numpy as np, json
D='bp3d/'
def obj(i):
    v=[];f=[]
    for l in open(D+i+'.obj',errors='replace'):
        if l.startswith('v '): v.append([float(q) for q in l.split()[1:4]])
        elif l.startswith('f '):
            q=[int(t.split('/')[0])-1 for t in l.split()[1:]]
            for k in range(1,len(q)-1): f.append((q[0],q[k],q[k+1]))
    v=np.array(v)/1000; v=np.stack([v[:,0],v[:,2],-v[:,1]],1); f=np.array(f)   # x right, y up, z forward: a turn plus a mirror
    v,ix=np.unique(v.round(7),axis=0,return_inverse=True); f=ix.ravel()[f]; f=f[(f[:,0]!=f[:,1])&(f[:,1]!=f[:,2])&(f[:,0]!=f[:,2])]
    return v,f
idx={h['English name']:i for i,h in json.load(open('idx.json')) if 'English name' in h}
FING=['thumb','index finger','middle finger','ring finger','little finger']
BONES={'scapula':'FJ3384','clavicle':'FJ3362','humerus':'FJ3368','ulna':'FJ3391','radius':'FJ3349','capitate':'FJ3361','hamate':'FJ3367','lunate':'FJ3374','pisiform':'FJ3382','scaphoid':'FJ3383','trapezium':'FJ3388','trapezoid':'FJ3389','triquetral':'FJ3390','mc1':'FJ3350','mc2':'FJ3352','mc3':'FJ3354','mc4':'FJ3356','mc5':'FJ3358'}
for k,f in enumerate(FING,1):
    BONES[f'pp{k}']=idx[f'Proximal phalanx of right {f}']; BONES[f'dp{k}']=idx[f'Distal phalanx of right {f}']
    if k>1: BONES[f'mp{k}']=idx[f'Middle phalanx of right {f}']
MUS=[f'FJ{i}' for i in list(range(1466,1519)) if i!=1471 and i!=1476]+['FJ1446','FJ1447','FJ1464']
EXTRA=['FJ1471','FJ1476']
if __name__=='__main__':
    out={}
    for n,i in BONES.items(): out['b_'+n]=obj(i)
    for i in MUS+EXTRA: out['m_'+i]=obj(i)
    v,f=obj('FJ2810'); out['skin']=(v,f)
    np.savez('raw.npz',**{k+s:a for k,(v,f) in out.items() for s,a in(('_v',v),('_f',f))})
    # which way do faces wind, and how fine are they
    for k in ('b_humerus','b_radius','b_mc3','m_FJ1478','m_FJ1486','m_FJ1492','skin'):
        v,f=out[k]; t=v[f]; vol=(np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0])*t[:,0]).sum()/6; e={}
        print(k,len(v),len(f),'vol cm3',round(vol*1e6,1),'edge mm',round(np.linalg.norm(t[:,1]-t[:,0],axis=1).mean()*1000,2),v.min(0).round(3),v.max(0).round(3))
