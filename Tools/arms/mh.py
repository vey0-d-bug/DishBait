import numpy as np, gzip, json, re
D='mpfb2/src/mpfb/data/'
def target(p,v,w):
    for l in gzip.open(D+'targets/'+p,'rt'):
        if l[0] in '#"\n': continue
        i,x,y,z=l.split(); v[int(i)]+=w*np.array([float(x),float(y),float(z)])
def base(extra=()):
    v=[];uv=[];f=[];fu=[];g=[];cur=''
    for l in open(D+'3dobjs/base.obj'):
        if l.startswith('v '): v.append([float(q) for q in l.split()[1:4]])
        elif l.startswith('vt '): uv.append([float(q) for q in l.split()[1:3]])
        elif l.startswith('g '): cur=l[2:].strip()
        elif l.startswith('f '): q=[t.split('/') for t in l.split()[1:]]; f.append([int(t[0])-1 for t in q]); fu.append([int(t[1])-1 for t in q]); g.append(cur)
    v=np.array(v); 
    for p,w in (('macrodetails/caucasian-male-young.target.gz',1),('macrodetails/universal-male-young-averagemuscle-averageweight.target.gz',.45),('macrodetails/universal-male-young-maxmuscle-averageweight.target.gz',.55),*extra): target(p,v,w)
    return v,f,np.array(uv),fu,g
if __name__=='__main__':
    v,f,uv,fu,g=base(); import collections; print(collections.Counter(g).most_common(12)); k=[i for i,n in enumerate(g) if n=='body']; b=np.unique([q for i in k for q in f[i]]); print(v[b].min(0),v[b].max(0)); h=v[b][v[b][:,0]>v[b][:,0].max()-2.3]; print('hand verts',len(h),h.min(0),h.max(0))
    W=json.load(open(D+'rigs/standard/weights.default.json')); print(list(W)[:4],[k for k in W.get('weights',W) if k.endswith('.L') and ('finger' in k or 'wrist' in k or 'meta' in k)])
