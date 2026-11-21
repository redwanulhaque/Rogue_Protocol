# Poses Fighter 1's unrigged model sitting (hips and knees bent, fists on thighs) and renders it.
# The joint heights below are measured from Assets/Art/Characters/Fighter1/superhero.fbx; re-check
# them if the model changes. Run with Blender, then crop the result into Portrait_Seated.png:
#   blender -b --factory-startup -P Tools/fighter1_seated_pose.py -- <model.fbx> <out_prefix> -60
import bpy,sys,math,mathutils,numpy as np
fbx,out,angles=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=fbx)
o=[x for x in bpy.data.objects if x.type=='MESH'][0]
bpy.context.view_layer.objects.active=o; o.select_set(True); bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
me=o.data; n=len(me.vertices); v=np.empty(n*3); me.vertices.foreach_get('co',v); v=v.reshape(-1,3)
def ss(e0,e1,x):
    t=np.clip((x-e0)/(e1-e0),0,1); return t*t*(3-2*t)
x,y,z=v[:,0],v[:,1],v[:,2]
legmask=(np.abs(x)<0.236)|(z<0.86)          # keep hands out of the legs
wleg=ss(1.0,0.80,z)*legmask
wshin=ss(0.64,0.48,z)
side={'L':ss(-0.03,0.03,x),'R':1-ss(-0.03,0.03,x)}
joints={'L':(np.array([0,0.0,0.94]),np.array([0,0.02,0.56])),'R':(np.array([0,0.0,0.94]),np.array([0,0.02,0.56]))}
def rotx(p,c,deg):
    a=math.radians(deg); q=p-c; return np.stack([q[:,0], q[:,1]*math.cos(a)-q[:,2]*math.sin(a), q[:,1]*math.sin(a)+q[:,2]*math.cos(a)],1)+c
HIP,KNEE=-88,82
ARM=-38
res=v*(1-wleg)[:,None]
for s in 'LR':
    H,K=joints[s]
    thigh=rotx(v,H,HIP)
    shin=rotx(rotx(v,K,KNEE),H,HIP)
    w=(wleg*side[s])[:,None]
    res+=w*((1-wshin)[:,None]*thigh+wshin[:,None]*shin)
# arms swing forward from the shoulders so the fists rest on the thighs
ax=np.abs(x)
warm=np.where(z<1.22,((ax>0.229)&(z>0.86)).astype(float),ss(0.19,0.24,ax))*ss(1.42,1.24,z)
arm=rotx(v,np.array([0,0.0,1.42]),ARM)
res=res+warm[:,None]*(arm-v)
me.vertices.foreach_set('co',res.ravel()); me.update()
# drop triangles that the pose stretched badly (places where the AI mesh fuses the wrist to the hip)
import bmesh
bm=bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
bad=[]
for f in bm.faces:
    idx=[vv.index for vv in f.verts]
    for a,b in zip(idx,idx[1:]+idx[:1]):
        l0=np.linalg.norm(v[a]-v[b]); l1=np.linalg.norm(res[a]-res[b])
        if l1>0.03 and l1>3*max(l0,1e-4): bad.append(f); break
print("REMOVED",len(bad))
bmesh.ops.delete(bm,geom=bad,context='FACES'); bm.to_mesh(me); bm.free(); me.update()
pts=res; mn=pts.min(0); mx=pts.max(0); ctr=(mn+mx)/2; size=max(mx-mn)
sc=bpy.context.scene; sc.render.engine='BLENDER_EEVEE'; sc.render.film_transparent=True
sc.render.resolution_x=1200; sc.render.resolution_y=1200; sc.view_settings.view_transform='Standard'
w=bpy.data.worlds.new("w"); sc.world=w; w.use_nodes=True
bg=w.node_tree.nodes['Background']; bg.inputs[0].default_value=(0.10,0.10,0.16,1); bg.inputs[1].default_value=0.8
def light(e,c,r):
    l=bpy.data.objects.new("L",bpy.data.lights.new("L",'SUN')); l.data.energy=e; l.data.color=c; l.rotation_euler=[math.radians(a) for a in r]; sc.collection.objects.link(l)
light(2.4,(1,0.95,0.9),(55,0,-60)); light(3.0,(1.0,0.25,0.75),(75,0,150)); light(2.2,(0.2,0.8,1.0),(75,0,-150))
cam=bpy.data.objects.new("C",bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type='ORTHO'; cam.data.ortho_scale=size*1.15
for ang in [float(a) for a in angles.split(',')]:
    a=math.radians(ang); d=size*3; c=mathutils.Vector(ctr)
    cam.location=c+mathutils.Vector((math.sin(a)*d,-math.cos(a)*d,0.25)); cam.rotation_euler=(math.radians(85),0,a)
    sc.render.filepath=f"{out}_{int(ang)}.png"; bpy.ops.render.render(write_still=True)
