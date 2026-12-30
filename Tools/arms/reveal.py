from gameview import *
w=int(sys.argv[1]); smp=int(sys.argv[2]); reset(smp,(w,w*9//16)); fp.sea(); n=sys.argv[4] if len(sys.argv)>4 else ''; L=1.05 if n=='big' else .55; arm('L_cradle'+n,'Cradle'); arm('R_tail'+n,'Bar'); a=np.radians(14); V=np.array([[1,0,0],[0,np.cos(a),-np.sin(a)],[0,np.sin(a),np.cos(a)]])
import trimesh; s=trimesh.creation.uv_sphere(count=[40,60]); X=s.vertices.copy(); t=(X[:,0]+1)/2; h=np.interp(t,[0,.1,.35,.7,.87,1],[.02,.07,.112,.075,.04,.04]); r=np.sqrt(np.maximum(1-X[:,0]**2,1e-6)); X=np.c_[(t-.5)*L*.98,X[:,1]/r*h*L*np.minimum(1,r*3),X[:,2]/r*h*L*.45*np.minimum(1,r*3)]
R14=rotm(np.array([1.,0,0]),a); at=R14@np.array([0,-.10,.48+.06*L]); add('fish',X@R14.T+at,s.faces,mat('f',(.25,.27,.28),.35,coat=.4)); sun2(); fp.eye(14); shot(sys.argv[3])
