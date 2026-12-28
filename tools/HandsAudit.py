"""Measure the registered QA captures. No image is written or modified."""
from pathlib import Path
import json
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parents[1] / 'QA'
result = {'panels':{},'windows':{},'reference':[]}
for sheet in sorted((root / 'Compare').glob('*.png')):
    with Image.open(sheet) as image:
        assert image.mode=='RGBA' and image.size==(2000,920)
        a=np.asarray(image,dtype=np.int16)
    key=sheet.stem
    result['panels'][key]=[]
    for phase in range(4):
        x,y=(phase%2)*1000,(phase//2)*460
        before=a[y:y+460,x:x+500]
        after=a[y:y+460,x+500:x+1000]
        delta=np.abs(before-after).max(axis=2)
        count=int(np.count_nonzero(delta>10))
        assert count>150,(key,phase,count)
        result['panels'][key].append(count)
        if key in ('wait','think'):
            # The baseline goes through one more PNG round trip. Differences
            # of one value in a channel are normal premultiplication rounding.
            near=int(delta[235:310,140:223].max())
            far=int(delta[306:393,305:421].max())
            chin=int(np.count_nonzero(delta[205:238,227:308]>10))
            assert near<=1 and far<=1 and chin>90,(near,far,chin)
            result['reference'].append(dict(pose=key,phase=phase+1,near_hand_max=near,
                book_grip_max=far,chin_changed=chin))
            if key=='wait' and phase==0:
                def tip(im):
                    profile=[]
                    for col in range(230,307):
                        pix=im[193:258,col]
                        edge=np.flatnonzero((pix[:,0]<125)&(pix[:,1]<110))
                        assert len(edge)
                        profile.append(int(edge[0]))
                    # Center protrusion relative to points on either side.
                    return float(max(profile[k]-.5*(profile[k-13]+profile[k+13]) for k in range(24,57)))
                peak=[tip(before),tip(after)]
                assert peak[1] < peak[0] and peak[1]<=2,(peak,key)
                result['center_peak_px_at_5x']=peak
assert len(result['panels'])==17 and len(result['reference'])==8
for file in sorted((root/'Capture').glob('*.txt')):
    lines=file.read_text('utf-8-sig').splitlines()
    assert lines[0].endswith('777x906')
    data=np.array([list(map(int,s.split())) for s in lines[1:] if s.strip()])
    assert len(data)>=95 and data.shape[1]==4
    assert (np.diff(data[:,0])==1).all() and (np.diff(data[:,1])>0).all()
    assert data[:,2].min()>777*906*.15 and data[:,3].min()>777*906*.08
    assert data[-1,1]>7900
    result['windows'][file.stem]={'samples':len(data),'last_ms':int(data[-1,1])}
assert len(result['windows'])==10
result['sample_total']=sum(v['samples'] for v in result['windows'].values())
(root/'hand-consistency.json').write_text(json.dumps(result,indent=2)+'\n','utf-8')
print('PASS 17 states, 68 pair crops, 8 reference hand comparisons, 10 windows,',
      result['sample_total'],'samples. Mid-chin peak in 5x capture:',result['center_peak_px_at_5x'])
