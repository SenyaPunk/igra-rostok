#!/usr/bin/env python3
"""Verify level captures and build the 12-frame review sheet from the 2400x1080 set."""
from pathlib import Path
import argparse,json
from PIL import Image,ImageDraw,ImageFont
p=argparse.ArgumentParser()
p.add_argument('folders',nargs='+',type=Path)
p.add_argument('--sheet',type=Path)
a=p.parse_args()
levels=('seed-hall','water-channels','greenhouse-heart')
expected={f'{level}_{name}.png' for level in levels for name in ('01_start','02_mechanic','03_anchor','04_pause','05_finish','06_result')}
expected|={'seed-hall_00_selection.png','greenhouse-heart_05b_bloom.png'}
summary=[]
for folder in a.folders:
 m=json.loads((folder/'capture-manifest.json').read_text())
 assert m['status']=='passed',m.get('error',m['status'])
 assert m['developmentBuild'] is False,'Development player used'
 assert {s['file'] for s in m['shots']}==expected,'Missing or extra captures'
 size=(m['requestedWidth'],m['requestedHeight'])
 for s in m['shots']:
  with Image.open(folder/s['file']) as im:
   assert im.size==size== (s['width'],s['height']),(s['file'],im.size,size)
   im.verify()
  assert s['missingMaterials']==s['missingScripts']==0,s['file']
  assert 8<=s['seedsTotal']<=12,(s['file'],s['seedsTotal'])
  if '_03_anchor' in s['file']:
   assert s['anchored'],s['file']
   assert 0<=s['gripErrorMeters']<=.01,(s['file'],s['gripErrorMeters'])
  if '_04_pause' in s['file']: assert s['phase']=='Paused',s['file']
  if '_06_result' in s['file']: assert s['phase']=='Results' and s['completed'],s['file']
  if '_05b_bloom' in s['file']: assert s['finalCommandsCompleted']==s['finalCommandsTotal']==8 and s['phase']=='Playing',s['file']
 summary.append({'folder':str(folder),'size':size,'shots':len(m['shots']),'developmentBuild':m['developmentBuild'],'graphicsDevice':m['graphicsDevice'],'framing':[{'file':s['file'],'robotViewportHeight':s['robotViewportHeight'],'forwardFlightSeconds':s['forwardFlightSeconds']} for s in m['shots'] if '_01_start' in s['file']],'gripErrors':[s['gripErrorMeters'] for s in m['shots'] if s['anchored']]})
if a.sheet:
 source=a.folders[0]
 names=[f'{level}_{name}.png' for level in levels for name in ('01_start','02_mechanic','03_anchor','05b_bloom' if level=='greenhouse-heart' else '05_finish')]
 names_ru={'seed-hall':'Семенной зал','water-channels':'Водяные каналы','greenhouse-heart':'Сердце оранжереи'}
 labels={'01_start':'Старт','02_mechanic':'Механика','03_anchor':'Крюк','05_finish':'Финиш','05b_bloom':'В цвету'}
 w,h,label=600,270,34
 sheet=Image.new('RGB',(w*4,(h+label)*3),'#122d26')
 draw=ImageDraw.Draw(sheet)
 font=ImageFont.truetype('/usr/share/fonts/google-noto/NotoSans-Regular.ttf',16)
 for i,name in enumerate(names):
  row,col=divmod(i,4)
  with Image.open(source/name) as im:
   im=im.convert('RGB');im.thumbnail((w,h),Image.Resampling.LANCZOS)
   sheet.paste(im,(col*w,row*(h+label)+label))
  level=next(l for l in levels if name.startswith(l+'_'))
  stage=name[len(level)+1:-4]
  draw.text((col*w+12,row*(h+label)+7),f'{names_ru[level]} · {labels[stage]}',font=font,fill='#f0edda')
 a.sheet.parent.mkdir(parents=True,exist_ok=True)
 sheet.save(a.sheet)
 print('Sheet:',a.sheet)
print(json.dumps(summary,ensure_ascii=False,indent=2))
