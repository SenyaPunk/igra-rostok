"""Offline lit PNG renders of shipped meshes, with baked warm defocus and alpha."""
from pathlib import Path
import struct,json
import numpy as np
from PIL import Image,ImageDraw,ImageFilter
ROOT=Path(__file__).resolve().parents[2]/'Assets/Rostok/Art/Models'
OUT=Path('/tmp/N3-colored-foreground');OUT.mkdir(exist_ok=True)
def load(rel):
 d=(ROOT/rel).read_bytes();n,_=struct.unpack_from('<II',d,12);g=json.loads(d[20:20+n]);b=d[28+n:]
 def acc(i):
  a=g['accessors'][i];v=g['bufferViews'][a['bufferView']];dt=np.dtype({5126:'<f4',5123:'<u2',5125:'<u4'}[a['componentType']]);w={'SCALAR':1,'VEC3':3}[a['type']]
  return np.ndarray((a['count'],w),dtype=dt,buffer=b,offset=v.get('byteOffset',0)+a.get('byteOffset',0),strides=(v.get('byteStride',dt.itemsize*w),dt.itemsize)).copy()
 def walk(i,parent):
  n=g['nodes'][i];m=np.eye(4)
  if 'matrix' in n:m=np.array(n['matrix']).reshape(4,4,order='F')
  else:
   x,y,z,w=n.get('rotation',[0,0,0,1]);m[:3,:3]=[[1-2*y*y-2*z*z,2*x*y-2*z*w,2*x*z+2*y*w],[2*x*y+2*z*w,1-2*x*x-2*z*z,2*y*z-2*x*w],[2*x*z-2*y*w,2*y*z+2*x*w,1-2*x*x-2*y*y]];m[:3,:3]=m[:3,:3]@np.diag(n.get('scale',[1,1,1]));m[:3,3]=n.get('translation',[0,0,0])
  m=parent@m
  if 'mesh' in n:
   for p in g['meshes'][n['mesh']]['primitives']:
    v=acc(p['attributes']['POSITION']);v=(np.c_[v,np.ones(len(v))]@m.T)[:,:3];mat=g.get('materials',[])[p.get('material',0)];color=mat.get('pbrMetallicRoughness',{}).get('baseColorFactor',[.5,.5,.5,1]);yield v,acc(p['indices']).reshape(-1,3),color
  for c in n.get('children',[]):yield from walk(c,m)
 for i in g['scenes'][g.get('scene',0)]['nodes']:yield from walk(i,np.eye(4))
def model(rel,height,at=(0,0,0)):
 a=list(load(rel));v=np.concatenate([x[0] for x in a]);lo=v.min(0);hi=v.max(0);c=np.array([(lo[0]+hi[0])/2,lo[1],(lo[2]+hi[2])/2]);return [((v-c)*(height/(hi[1]-lo[1]))+at,f,col) for v,f,col in a]
sources=[ [('Environment/32-seed-shelf.glb',2.6,(0,0,0))]+[('Environment/28-seed-jar.glb',.40,(x,y,-.28)) for y in [.27,1.39] for x in [-.36,.12,.52]], [('Environment/35-water-tank.glb',2.0,(0,0,0))], [('Plants/22-planter-round.glb',.7,(0,0,0)),('Plants/13-hosta-rosette.glb',1.6,(0,.5,0))], [('Plants/19-hanging-pot-ivy.glb',2.6,(0,0,0))] ]
atlas=Image.new('RGBA',(2048,2048))
for k,parts in enumerate(sources):
 tris=[]
 for rel,h,at in parts:
  for v,faces,col in model(rel,h,np.array(at)):
   angle=.28;rot=np.array([[np.cos(angle),0,np.sin(angle)],[0,1,0],[-np.sin(angle),0,np.cos(angle)]]);v=v@rot.T;v[:,1]+=v[:,2]*.08
   for f in faces:
    pts=v[f];normal=np.cross(pts[1]-pts[0],pts[2]-pts[0]);normal/=max(np.linalg.norm(normal),1e-6)
    shade=.55+.45*max(0,np.dot(normal,[-.35,.65,-.7]));rgb=np.clip(np.power(col[:3],1/2.2)*shade*np.array([.57,.45,.34])*255,0,255).astype(int)
    tris.append((pts[:,2].mean(),pts[:,:2],tuple(rgb)))
 allp=np.concatenate([v for _,v,_ in tris]);lo=allp.min(0);hi=allp.max(0);scale=900/max(hi-lo)
 tile=Image.new('RGBA',(1024,1024));draw=ImageDraw.Draw(tile)
 for _,pts,rgb in sorted(tris,key=lambda t:-t[0]):
  q=(pts-(lo+hi)/2)*scale;draw.polygon([(float(x+512),float(512-y)) for x,y in q],fill=(*rgb,255))
 # Blur premultiplied colour to avoid dark fringes, remove small shelf/jar detail at lens-close defocus.
 a=np.asarray(tile).astype(float)/255;alpha=a[:,:,3];prem=a[:,:,:3]*alpha[:,:,None]
 blur_alpha=np.asarray(Image.fromarray((alpha*255).astype('uint8')).filter(ImageFilter.GaussianBlur(128))).astype(float)/255
 rgb=[]
 for c in range(3):rgb.append(np.asarray(Image.fromarray((prem[:,:,c]*255).astype('uint8')).filter(ImageFilter.GaussianBlur(128))).astype(float)/255)
 rgb=np.stack(rgb,2)/np.maximum(.001,blur_alpha[:,:,None])
 # Zero-alpha tile borders keep the very broad baked blur from revealing quad edges.
 yy,xx=np.mgrid[:1024,:1024];border=np.minimum.reduce([xx,yy,1023-xx,1023-yy])/80
 border=np.clip(border,0,1);border=border*border*(3-2*border)
 blur_alpha=np.clip(blur_alpha*2.3,0,1)*border
 out=np.concatenate([rgb,blur_alpha[:,:,None]],2);tile=Image.fromarray((np.clip(out,0,1)*255).astype('uint8'),'RGBA')
 tile.save(OUT/(['shelf','tank','leaves','ivy'][k]+'.png'));atlas.paste(tile,((k%2)*1024,(k//2)*1024))
atlas.save(OUT/'ForegroundAtlas.png');print(OUT)
