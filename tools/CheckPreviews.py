from pathlib import Path
from PIL import Image
import hashlib,json
base=Path(__file__).resolve().parents[1]
qa=base/'QA'
qa.mkdir(exist_ok=True)
entries=[]
animations=list(sorted((base/'Preview').glob('*.webp')))+[qa/'TwoThemes.webp',qa/'Follow.webp']
screens=list(sorted((base/'Preview').glob('*.png')))
assert len(animations)==20 and len(screens)==6
for path in animations+screens:
    with Image.open(path) as im:
        animated=path.suffix=='.webp'
        assert (im.n_frames>1 and im.info['loop']==0) if animated else im.n_frames==1
        left=right=w=im.width
        top=bottom=h=im.height
        length=0
        for idx in range(im.n_frames):
            im.seek(idx)
            im.load()
            if animated:
                assert im.info.get('duration',0)>0
                length+=im.info['duration']
            assert 'A' in im.getbands(),(path,im.mode)
            alpha=im.getchannel('A')
            bounds=alpha.getbbox()
            assert bounds,(path.name,idx)
            x,y,r,b=bounds
            left=min(left,x);right=min(right,w-r)
            top=min(top,y);bottom=min(bottom,h-b)
            assert alpha.getextrema()[0]==0 and alpha.getextrema()[1]>190
            assert min(x,y,w-r,h-b)>0,(path.name,idx,bounds,'edge hit')
        entries.append(dict(path=path.relative_to(base).as_posix(),size=[w,h],frames=im.n_frames,duration_ms=length,
                            smallest_transparent_margins=[left,top,right,bottom],sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
(qa/'webp-audit.json').write_text(json.dumps(entries,indent=2),'utf-8')
description=('Offline preview validated. 18 gallery animations, 2 extra demos and 6 settings views.\n'
    +str(sum(e['frames'] for e in entries if e['duration_ms']))+' animated frames decoded. Duration > 0, infinite loop, alpha, nonempty content and transparent margins verified per frame.\n')
for e in entries:
    description+=e['path']+"   "+str(e['frames'])+" frames   "+str(e['duration_ms'])+" ms   margins "+str(e['smallest_transparent_margins'])+'\n'
(qa/'preview-validation.txt').write_text(description,'utf-8')
print(description.splitlines()[:2])
