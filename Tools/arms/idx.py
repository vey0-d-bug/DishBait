import glob,re,os,json
rows=[]
for f in sorted(glob.glob('bp3d/*.obj')):
    h={}
    with open(f,errors='replace') as fh:
        for l in fh:
            if not l.startswith('#'): break
            if ':' in l: k,v=l[1:].split(':',1); h[k.strip()]=v.strip()
    rows.append((os.path.basename(f)[:-4],h))
json.dump(rows,open('idx.json','w')); print(rows[0]); print(len(rows))
pat=re.compile(r'humer|radius|ulna|scapula|clavic|carpal|phalan|scaphoid|lunate|triquet|pisif|trapez|capitate|hamate|bicep|tricep|brachi|carpi|digit|pollic|anconeus|supinator|pronator|deltoid|pectoral|coraco|spinatus|teres|latissimus|subscap|palmar|lumbrical|inteross|indicis|digiti minimi|serratus|rhomb|thumb|finger',re.I)
for i,h in rows:
    n=h.get('English name','')
    if pat.search(n) and not re.search(r'arter|vein|nerve|foot|toe|hallucis|plantar|ligament of foot',n,re.I): print(i,h.get('Concept ID'),n,h.get('Bounds(mm)','')[:60])
