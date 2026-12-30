import sys,re,statistics as S,collections
g=collections.OrderedDict()
for l in open(sys.argv[1]):
    if not l.startswith('R '): continue
    p=l.split(); key=(p[1],{'7':'flounder','8':'bass'}[p[2]],float(p[3])); g.setdefault(key,[])
    if p[5]=='nohook': continue
    d=dict(zip(p[6::2],p[7::2])) if 0 else {}
    m=lambda n: float(re.search(r'\b'+n+r' ([\d.]+)',l).group(1))
    g[key].append((p[5],m('up'),m('total'),m('runs'),m('last'),m('dull'),float(re.search(r'dull \d+ at (\d+)',l).group(1))))
for k,v in sorted(g.items()):
    L=[x for x in v if x[0]=='landed']; md=lambda a: f'{S.median(a):.0f}' if a else '-'
    print(f"{k[0]:8}{k[1]:9}{k[2]:>4} kg n={len(v):2} landed {len(L)} lost {sum(x[0]=='lost' for x in v)} open {sum(x[0]=='still-on' for x in v)} | up {md([x[1] for x in v if x[1]>0])} s, landed in {md([x[2] for x in L])} ({min([x[2] for x in L],default=0):.0f}-{max([x[2] for x in L],default=0):.0f}), lost at {sorted(int(x[2]) for x in v if x[0]=='lost')}, runs {md([x[3] for x in v])}, last {md([x[4] for x in v])}, longest quiet {md([x[5] for x in v])} max {max([x[5] for x in v],default=0):.0f}")
