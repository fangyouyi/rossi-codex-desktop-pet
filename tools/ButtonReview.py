from pathlib import Path
from hashlib import sha256
from PIL import Image
import numpy as np

qa=Path(__file__).resolve().parents[1]/'QA'
folder=qa/'Buttons'
details=[]
def passed(label):
    details.append('PASS '+label)

with Image.open(folder/'motion.webp') as clip:
    assert 180<=clip.n_frames<=240 and clip.size==(1146,826) and clip.info.get('loop')==0
    runtime=0
    changed=[0,0]
    last=None
    peak=0
    compared=0
    for i in range(clip.n_frames):
        clip.seek(i)
        frame=np.asarray(clip.convert('RGBA'))
        assert frame[0,0,3]==frame[-1,-1,3]==0
        assert frame[412,245,3]>160 and frame[412,865,3]>160
        runtime+=clip.info['duration']
        if last is not None:
            for j in range(2):
                a,b=573*j,573*(j+1)
                if not np.array_equal(frame[:,a:b],last[:,a:b]): changed[j]+=1
        # An unchanged frame is encoded as a longer hold. Check each
        # original sample at the center of its 1/60 s interval.
        start=clip.info['timestamp']
        for source in range(240):
            ms=(source+.5)*1000/60
            if not start<=ms<runtime: continue
            path=folder/f'press-{source:03}.png'
            if not path.is_file(): continue
            with Image.open(path) as png: ref=np.asarray(png.convert('RGBA'))
            if not np.array_equal(ref,frame):
                assert np.array_equal(ref[:,:,3],frame[:,:,3]),(source,i,start)
                valid=ref[:,:,3]>0
                difference=np.max(np.abs(ref[valid].astype('int16')-frame[valid].astype('int16')))
                peak=max(peak,int(difference))
            compared+=1
        if i==0:first=frame.copy()
        last=frame
    assert abs(runtime-4000)<15 and min(changed)>100 and peak==0
    # WebP can store a different invisible RGB under zero alpha.
    # Require identical alpha everywhere and exact RGB at alpha >= 1.
    assert np.array_equal(first[:,:,3],last[:,:,3])
    diff=np.any(first!=last,axis=2)
    assert not np.any(diff & (first[:,:,3]>0))
    passed(f'{clip.n_frames} encoded frames with identical holds merged, {runtime} ms, two themes, transparent margins. First and final frames have identical alpha and visible colors.')
    passed(f'Adjacent frames with visible changes, ink {changed[0]}, mist {changed[1]}.')
    passed(f'Visible pixel difference versus {compared} available lossless snapshots, max {peak}.')
for prefix in ['ink','mist']:
    for suffix in ['pair','timer','island','custom','cycle']:
        with Image.open(folder/f'{prefix}-{suffix}.png') as im:
            assert im.width>=500 and im.height>=130 and im.mode=='RGBA'
            assert im.getchannel('A').getextrema()[1]>230
    passed(prefix+' preview for desktop, timer, cycle, custom duration editor and conversations.')
digest=sha256((qa/'Liquid/tabs.webp').read_bytes()).hexdigest()
assert digest=='1c7350a147d04e7e6ab224861ce72eb09157041448cc96deb5c4aa82877131f7'
if (qa/'Liquid/newtabs.webp').is_file():
    assert digest==sha256((qa/'Liquid/newtabs.webp').read_bytes()).hexdigest()
    passed('Newly rendered main tabs match the previously approved animation byte for byte. SHA256 '+digest)
else:
    passed('Main tabs reference SHA256 '+digest)
(folder/'verification.txt').write_text('\n'.join(details)+'\n',encoding='utf-8')
print(*details,sep='\n')
