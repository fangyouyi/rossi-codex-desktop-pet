from pathlib import Path
from hashlib import sha256
from zipfile import ZipFile, ZIP_DEFLATED
import shutil, sys, json, re, os
if not __debug__:
    raise RuntimeError("Run without -O so that release validations are enabled.")
base=Path(__file__).resolve().parents[1]
review='--review' in sys.argv
media=json.loads((base/'media.json').read_text('utf-8-sig'))
version=re.search(r'AssemblyFileVersion\("(\d+\.\d+\.\d+)\.\d+"\)', (base/'src/Program.cs').read_text('utf-8-sig'))[1]
ocr_assets=['assets/OCR/rec.onnx','assets/OCR/det.onnx','assets/OCR/NOTICE.txt']
assert re.fullmatch(r'\d+\.\d+\.\d+',version)
dest=base.parent/'Rossi-Releases'/version/('Review' if review else '')
names=['Rossi-Atelier','Atelier-Heads','Atelier-Moods','Atelier-Gaze','rig','Work-Kit','Lap','Book','Nap','Palm','NestHands','RoundBook','LapLid','BookLid']
code=('ButtonTest.cs Audit.cs Bake.cs LapBake.cs ComfortBake.cs ComfortTest.cs ComfortReview.cs NapQA.cs WaitQA.cs StyleQA.cs LiquidTest.cs LapQA.cs StartCost.cs Export.cs InputTest.cs Installed.cs PreviewTest.cjs LayoutTest.cjs TypingTest.cjs DeskPerf.cs Probe.cs Resources.cs StateStress.cs Studio.cs WatchCheck.cs WindowCheck.cs DispatchTest.cs GazeTest.cs GlassTest.cs HeadContact.cs IntentTest.cs FollowTest.cs TravelTest.cs DeskSamples.cs DeskTest.cs StackTest.cs LibraryTest.cs BridgeTest.cs HandTest.cs CheckPreviews.py').split()
code += ['CompareDelay.cs','CardRefreshTest.cs','ConversationTest.cs','StatusTest.cs','CoverageTest.cs','ResultTest.cs','MonitorTest.cs']
code += ['TimerTest.cs','CycleTest.cs','TimerRealtime.cs','RuntimeCheck.cs','InstallTest.ps1','ReleaseTest.py','UpdateTest.cs','UpdateTest.ps1']
code += ['ReaderTest.cs','CaptureTest.cs','CaptureWindowTest.cs','CaptureDemo.cs','RenderCaptureDemo.ps1','ShotTargetTest.cs']
code += ['ShotLayersTest.cs','ShotWebTest.cs']
code += ['ShotMotionTest.cs','ShotListTest.cs','ShotControlTest.cs','ShotSurfaceTest.cs','ShotMotionPerf.cs','ShotMaskTest.cs','ShotFolderTest.cs']
code += ['ReaderQuality.cs','ReaderLayoutTest.cs','CapturePerf.cs','CaptureHostTest.cs','ScrollWindowTest.cs','TranslationTest.cs']
qa=('install-dry-run.txt gallery-check.json preview-validation.txt poses.png look.png steps.png interactions.png panel-white.png panel-black.png compact-white.png compact-black.png gallery.png mobile.png gallery-settings.png island-curve.png source-rebuild.txt work-gaze.png Follow.webp Follow.png hands.png activity.png gallery-desk.png soak-250.txt start-250.txt desktop-250.txt runtime-250.txt').split()
qa+=['browser-252.txt','source-251.txt','Buttons/chat-inbox.png','Buttons/chat-result.png','capture-260.txt','capture-261.txt']
qa+=['capture-262.txt','capture-263.txt']
qa+=['Buttons/ink-chats.png','Buttons/mist-chats.png','Buttons/chat-scroll.png','comparison-251.txt','soak-251.txt','runtime-251.txt','browser-251.txt']
qa+=['Buttons/ink-custom.png','Buttons/mist-custom.png','Buttons/settings-paused.png','Buttons/settings-auto.png']
qa+=['Buttons/ink-cycle.png','Buttons/mist-cycle.png','real-time-250.txt','release-test.txt','browser-250.txt','runtime-comparison.txt']
qa+=['buttons-test.txt','Buttons/motion.webp','Buttons/press-000.png','Buttons/verification.txt','Buttons/gallery.json','Buttons/overview.png','Buttons/small.png']+[f'Buttons/{mode}-{kind}.png' for mode in ('ink','mist') for kind in ('pair','timer','island')]
qa += [f"{a}-{b}.png" for a in ("ink","mist") for b in ("library","edit","notes","calendar","tasks","sticky","today","focus","fold","time")]
qa += ['typing.webm','typing-left.webm','typing-mist.png','typing-ink.png','typing-left.png','typing-mobile.png','typing-controls.json']
qa += ['layout-results.json','typing-380.png','typing-120.png','hands-whole.png','blink-ready.png']
qa += [f"plan-{a}-{b}.png" for a in "ABC" for b in ("ink","mist")]
code += ['StyleTest.cjs','ButtonGallery.cjs','ButtonReview.py','GestureBake.cs','GestureStudy.cs','CompareHands.cs','BlinkStudy.cs','HandsAudit.py','PackRelease.py']
qa+=['hand-consistency.json','style-checks.json','style-cream.png','style-coal.png','style-mobile.png','Style/thumbnails.png','hands-overview.png','hands-mobile.png']
qa+=['Liquid/tabs.webp','Wait/16-views.png','Wait/new-0.png','Wait/new-8.png','Nap/new-3.png']
qa+=[f"{group}/{p}.png" for group in ('Style','Compare') for p in "rest east west wave jump sad wait work check done nap tea snack pat look carry think".split()]
sample=[('Wait',28),('Nap',42),('Work',42),('Check',14),('Rest',0),('East',14),('West',14),('Wave',7),('Tea',42),('Snack',14)]
qa+=[f"Capture/{pose}.txt" for pose,_ in sample]
qa+=[f"Capture/{pose}/body-{k}.png" for pose,k in sample+[('Wait',119),('Nap',63),('Work',119)]]
# A review copy is staged separately with the same verified, non-private references.
def digest(p):
    with p.open('rb') as f:
        return sha256(f.read()).hexdigest()
def native(key):
    directory=base/'Art'/key
    rec=json.loads((directory/'native.json').read_text('utf-8-sig'))
    assert rec['sha256']==digest(directory/'source.png'),key
    # Do not include prompt histories, local input paths or operator metadata.
    public={k:rec[k] for k in ('tool','transparent_background','file','sha256')}
    return (json.dumps(public,indent=2)+'\n').encode('utf-8')
def keep(mapping,key,file):
    if key in mapping: raise ValueError(key)
    mapping[key]=file if isinstance(file,bytes) else (base/file).read_bytes()
def guide_images():
    # CaptureWindowTest and CaptureDemo render only synthetic cards.
    reviewed=(base/'Guide'/'SHA256SUMS.txt').read_text('ascii')
    result={}
    for name in ('annotation','ink','numbers','pin','pin-actions','radius','reading','result','settings','shortcuts','typing','vertical'):
        path='Guide/'+name+'.png'
        keep(result,path,path)
    keep(result,'Guide/selection.webp','Guide/selection.webp')
    keep(result,'Guide/rows.webp','Guide/rows.webp')
    hashes=''.join(sha256(v).hexdigest()+'  '+k[6:]+'\n' for k,v in result.items())
    if hashes!=reviewed:
        raise ValueError('Review the screenshot examples before updating the Guide hashes.')
    return result
def portable():
    manifest=base/'build'/'Rossi.inputs.json'
    if not manifest.is_file():
        raise ValueError('Run Build.ps1 before packaging.')
    recorded=json.loads(manifest.read_text('utf-8-sig'))
    inputs=['Build.ps1','src/Rossi.manifest','assets/Rossi.ico','assets/rossi.sprites','build/Rossi.exe']
    inputs += ocr_assets+[p.relative_to(base).as_posix() for p in (base/'src').glob('*.cs')]
    if {name:digest(base/name).upper() for name in inputs} != recorded:
        raise ValueError('Source, resources or executable changed. Rebuild before packaging.')
    m={}
    for filename in ['Rossi.exe','Install.ps1','Rossi.sha256','使用说明.txt','OCR-NOTICE.txt']:
        keep(m,filename,'build/'+filename)
    if m['OCR-NOTICE.txt']!=(base/'assets/OCR/NOTICE.txt').read_bytes():
        raise ValueError('Model notices changed. Rebuild before packaging.')
    assert sha256(m['Rossi.exe']).hexdigest()==m['Rossi.sha256'].decode().split()[0].lower()
    template=base/('Windows' if (base/'Windows'/'Install.ps1').is_file() else 'bin')
    for name in ['Install.ps1','使用说明.txt']:
        if (template/name).read_bytes()!=m[name]:
            raise ValueError('Installation files changed. Rebuild before packaging.')
    return m
recorder_images=['预览/'+n+'.png' for n in ('camera','game','night','replay','host','scene')]
def recorder():
    folder=base/'build'/'Recorder'
    recorded=json.loads((folder/'Recorder.inputs.json').read_text('utf-8-sig'))
    inputs=['Recorder/Build.ps1','Recorder/BuildArt.ps1','Recorder/Recorder.manifest',
            'Recorder/Art/Camera.png','build/Recorder/Rossi.Recorder.exe']
    inputs+=['src/'+n+'.cs' for n in 'Surface WindowCoverage DeskSurface ButtonGlass DeskLight LensOptics Motion LaunchOptions RossiUpdate'.split()]
    inputs+=[p.relative_to(base).as_posix() for p in (base/'Recorder').glob('*.cs')]
    if {name:digest(base/name).upper() for name in inputs}!=recorded:
        raise ValueError('Rebuild the recorder with the current sources before packaging.')
    m={}
    for name in ['Rossi.Recorder.exe','Rossi.Recorder.sha256']:
        keep(m,name,folder/name)
    assert m['Rossi.Recorder.sha256'].decode('ascii').strip().lower()==sha256(m['Rossi.Recorder.exe']).hexdigest()+'  rossi.recorder.exe'
    for name in ['Rossi.exe','Rossi.sha256','OCR-NOTICE.txt','Rossi.Recorder.exe','Rossi.Recorder.sha256']:
        expected=folder/name if name.startswith('Rossi.Recorder.') else base/'build'/name
        assert digest(folder/'Together'/name)==digest(expected),'Rebuild and verify the paired release: '+name
    for name in ['使用指南.html']+recorder_images:
        keep(m,name,'Recorder/'+name)
    assert set(re.findall(r'<img [^>]*src="([^"]+)"',m['使用指南.html'].decode('utf-8-sig')))==set(recorder_images)
    return m

def complete(checks,rec=None):
    m={'Windows/'+k:v for k,v in portable().items()}
    if rec:
        for k,v in rec.items():keep(m,'Windows/'+k,v)
    for name in ['README.md','使用指南.html','Art/Camera.png','Recorder.manifest','Build.ps1',
                 'BuildArt.ps1','Pair.ps1','VerifyLink.ps1','CheckRelease.ps1']+recorder_images:
        keep(m,'Recorder/'+name,'Recorder/'+name)
    for sub in ['Recorder','Recorder/host','Recorder/tests']:
        for path in sorted((base/sub).glob('*.cs')):
            keep(m,path.relative_to(base).as_posix(),path)
    keep(m,'更新指南.md','更新指南.md')
    if (base/'.gitignore').is_file():
        keep(m,'.gitignore','.gitignore')
    for path in sorted(list((base/'src').glob('*.cs'))+[base/'src/Rossi.manifest']+list((base/'Preview').glob('style.html'))+list((base/'Preview').glob('*.webp'))+list((base/'Preview').glob('*.png'))+[base/'Preview/buttons.html',base/'Preview/hands.html',base/'Preview/index.html',base/'Preview/desk.html',base/'Preview/typing.html',base/'Preview/layouts.html',base/'Preview/layouts.css',base/'Preview/layouts.js',base/'assets/Rossi.ico',base/'assets/rossi.sprites',base/'Build.ps1']):
        keep(m,path.relative_to(base).as_posix(),path)
    assert len([f for f in m if f.endswith('.webp')])==18
    assert len([f for f in m if f.startswith('Preview/') and f.endswith('.png')])==6
    for key in names:
        keep(m,'Art/'+key+'/source.png','Art/'+key+'/source.png')
        keep(m,'Art/'+key+'/native.json',native(key))
    for name in ocr_assets:keep(m,name,name)
    for name in code:
        keep(m,'tools/'+name,'tools/'+name)
    m.update(guide_images())
    keep(m,'Guide/SHA256SUMS.txt','Guide/SHA256SUMS.txt')
    if checks:
        keep(m,'Art/素材说明.md','Art/素材说明.md')
        for extra in ['README.md','.gitattributes','Restore-Media.ps1','media.json']:
            keep(m,extra,extra)
        for name in qa+['webp-audit.json','TwoThemes.webp','TwoThemes.png']:keep(m,'QA/'+name,'QA/'+name)
        for name in ['验收记录.md','项目说明.md','重新构建.txt','架构评估.md','截图使用指南.md','截图验收.md']:keep(m,name,name)
        pins={i['path']:i['sha256'] for i in media['files']}
        binary={k:sha256(v).hexdigest() for k,v in m.items() if k.startswith(('QA/','Preview/')) and k.endswith(('.png','.webp','.webm'))}
        if binary!=pins:
            raise ValueError('Reviewed media differ from media.json. Verify the artwork before updating the manifest.')
        for key in ('项目说明.md','验收记录.md','架构评估.md','README.md','截图使用指南.md','截图验收.md','更新指南.md'):
            for link in re.findall(r'\]\(([^)]+)\)',m[key].decode('utf-8')):
                assert link.startswith('https://') or link in m,(key,link)
        for key,v in m.items():
            if key.endswith(('.txt','.md','.json','.html','.css','.js','.cs','.cjs','.ps1')):
                data=v.decode('utf-8-sig') if not v.startswith(b'\xff\xfe') else v.decode('utf-16')
                assert not re.search(r'(?i)(?:[a-z]:[\\/]+Users[\\/]|[a-f0-9]{8}-[a-f0-9]{4}-7[a-f0-9]{3}-[a-f0-9]{4}-[a-f0-9]{12}|codex[-]clipboard[-]|rollout[-]2026[-]|\.codex[\\/]visualizations)',data),key
                if v.startswith(b'\xff\xfe'):m[key]=data.encode('utf-8-sig')
        for mode in ("ink","mist"):
            for key in ("library","edit","notes","calendar","tasks","sticky","today","focus","fold","time"):
                assert f'QA/{mode}-{key}.png' in m
        assert set(json.loads(m['QA/gallery-check.json'])['desktop'])==set(f"../QA/{theme}-{key}.png" for theme in ("ink","mist") for key in ("library","edit","notes","calendar","tasks","sticky","today","focus","fold","time"))
        for name,content in m.items():
            assert not name.endswith(('desk.json','desk.json.bak','desk-view.json','preferences.json','preferences.json.bak','recorder.json','translation.dat','.lnk','errors.txt','.pending','.jsonl','.tmp')),name
        manifest=''.join(sha256(m[k]).hexdigest()+'  '+k+'\n' for k in sorted(m))
        keep(m,'SHA256SUMS.txt',manifest.encode('utf-8'))
    return m
def package(name,m):
    out=dest/name
    if out.is_file():
        try:
            with ZipFile(out) as z:
                if list(m)==z.namelist() and all(z.read(k)==v for k,v in m.items()):
                    print(name,"unchanged",digest(out))
                    return digest(out)+'  '+name+'\n'
        except (OSError, ValueError):
            pass
    staged=out.with_name(out.name+'.pending')
    with ZipFile(staged,'w',compression=ZIP_DEFLATED,compresslevel=6) as z:
        for k,v in m.items():z.writestr(k,v)
    with ZipFile(staged) as z:
        assert z.testzip() is None
        assert len(z.namelist())==len(set(k.casefold() for k in m))
        for k,v in m.items():
            assert z.read(k)==v
            assert not any(t in k for t in ('..','\\',':')) and not k.startswith('/')
    staged.replace(out)
    print(name,len(m),'files',out.stat().st_size,'bytes',digest(out))
    return digest(out)+'  '+name+'\n'
if __name__=='__main__':
    if '--refresh-media' in sys.argv:
        for f in media['files']:
            assert re.fullmatch(r'(QA|Preview)/([A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.(png|webp|webm)',f['path'])
            f['sha256']=digest(base/f['path'])
        (base/'media.json').write_bytes((json.dumps(media,indent=2,ensure_ascii=False)+'\n').encode('utf-8'))
        print('Updated local media hashes. Check git diff before releasing.')
    elif 'testbuild' in sys.argv:
        root=dest/'Rebuild'
        for k,v in complete(False).items():
            path=root/k
            path.parent.mkdir(parents=True,exist_ok=True)
            path.write_bytes(v)
        print('Rebuild staging ready')
    else:
        dest.mkdir(parents=True,exist_ok=True)
        rec=recorder() if '--recorder' in sys.argv else None
        payload=complete(True,rec)
        desktop={k[8:]:v for k,v in payload.items() if k.startswith('Windows/') and k[8:] not in (rec or {})}
        desktop['更新指南.md']=payload['更新指南.md']
        lines=package('Rossi-Windows.zip',desktop)
        if rec:
            rec['更新指南.md']=payload['更新指南.md']
            lines+=package('Rossi-Recorder-Windows.zip',rec)
            suite={**desktop,**rec}
            del suite['Install.ps1']  # This installer only handles the desktop app.
            lines+=package('Rossi-Suite-Windows.zip',suite)
            feed={key:re.search(r'AssemblyFileVersion\("(\d+\.\d+\.\d+\.\d+)"\)',(base/path).read_text('utf-8-sig'))[1]
                  for key,path in [('desktop','src/Program.cs'),('recorder','Recorder/App.cs')]}
            for line in lines.splitlines():
                checksum,filename=line.split('  ',1)
                feed[filename]=checksum
            manifest=dest/'Rossi-Update.json'
            manifest.write_bytes((json.dumps(feed,indent=2)+'\n').encode('ascii'))
            lines+=digest(manifest)+'  Rossi-Update.json\n'
        lines+=package('Rossi-Full.zip',payload)
        (dest/'SHA256SUMS.txt').write_text(lines,'utf-8')
        print('ZIP, CRC, payload, duplicate name, path and privacy checks passed.')
