const {chromium}=require("playwright")
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict")
const {pathToFileURL}=require("node:url")
;(async()=>{
 const root=path.resolve(__dirname,".."),qa=path.join(root,"QA"),url=pathToFileURL(path.join(root,"Preview","layouts.html")).href
 const b=await chromium.launch({executablePath:process.argv[2],headless:true})
 try{
  const p=await b.newPage({viewport:{width:1272,height:822}}),errors=[],net=[],shots=[],results=[]
  p.on("request",r=>{if(!r.url().startsWith("file:"))net.push(r.url())})
  p.on("pageerror",e=>errors.push(e.message))
  p.on("console",e=>{if(e.type()==='error')errors.push(e.text())})
  await p.addInitScript(()=>{Object.defineProperty(navigator,'clipboard',{value:{writeText:async t=>{window.last=t}}})})
  await p.goto(url)
  await p.waitForTimeout(380)
  assert.deepEqual(errors,[])
  const button=async sel=>p.locator(sel).first().click({timeout:3600})
  for(const variant of ['mist','ink']){
   const panels=[]
   await button('#'+variant)
   for(const key of ['A','B','C']){
    await button('[data-plan="'+key+'"]');await p.mouse.move(5,5);await p.waitForTimeout(400)
    let name='plan-'+key+'-'+variant+'.png'
    await p.screenshot({path:path.join(qa,name),fullPage:true});shots.push(name)
    const tile=await p.locator('#workspace').screenshot({animations:'disabled'})
    panels.push(tile.toString('base64'))
    const outcome=await p.evaluate(()=>{
      const area=document.querySelector('#entries').getBoundingClientRect()
      let visible=Array.from(document.querySelectorAll('.unit,.pick')).filter(t=>t.getBoundingClientRect().bottom<=area.bottom+.5).length
      return {visible,ok:[...document.images].every(im=>im.complete&&im.naturalWidth>0),w:innerWidth,scrollWidth:document.documentElement.scrollWidth}
    })
    console.log(key,variant,outcome);results.push(outcome)
    assert(outcome.ok&&outcome.visible>=5&&outcome.scrollWidth<=outcome.w)
    await p.fill('#query','#写作 伏笔')
    assert.equal(await p.locator('.copy,.pick').count(),1)
    await p.press('#query','Enter')
    assert((await p.evaluate(()=>window.last)).includes('伏笔'))
    await p.fill('#query','')
    if(key==='B'){
     await p.press('#query','ArrowDown')
     assert.equal(await p.locator('#detail h2').textContent(),'润色一段文字')
     await button('#detail [data-copy]')
    }else await button('[data-copy="1"]')
    assert((await p.evaluate(()=>window.last)).includes('原意'))
    await button('[data-filter="设计"]')
    assert.equal(await p.locator('.copy,.pick').count(),1)
    await button('[data-filter="全部"]')
   }
   const view=await b.newPage({viewport:{width:1776,height:548}})
   const dark=variant==='ink'
   let cards=['双列卡片','聚焦搜索','经典清单'].map((title,i)=>'<article><div><b>'+['A','B','C'][i]+'</b><h2>'+title+'</h2><span>'+['已安装','新方案','旧版改进'][i]+'</span></div><figure><img src="data:image/png;base64,'+panels[i]+'"></figure><p>'+['按标签浏览，点卡片复制','上下键切换，先读全文再复制','一行摘要，快速扫过更多标题'][i]+'</p></article>').join('')
   await view.setContent('<!doctype html><meta charset=utf-8><style>*{box-sizing:border-box}body{margin:0;display:grid;padding:32px 36px;grid-template-columns:repeat(3,1fr);gap:27px;font-family:"Microsoft YaHei UI",sans-serif;background:'+(dark?'#232322;color:#f7f6f3':'#efeeeb;color:#302e2b')+'}figure{height:400px;display:grid;place-items:center;margin:5px 0}article div{display:flex;align-items:center;gap:14px;padding:0 4px}h2,b{font-size:21px;font-weight:600;margin:0}b{font-size:17px;display:grid;place-items:center;border-radius:50%;width:34px;height:34px;background:'+(dark?'#eeeae5;color:#262522':'#373532;color:#fafaf7')+'}span{margin-left:auto;opacity:.75;font-size:15px}img{width:550px;border-radius:18px;box-shadow:0 15px 32px -11px #14121035;display:block}p{font-size:16px;opacity:.8;margin:9px 0 0;text-align:center}</style>'+cards)
   await view.evaluate(()=>Promise.all(Array.from(document.images,x=>x.decode())))
   await view.screenshot({path:path.join(qa,'compare-'+variant+'.png')})
   await view.close()
  }
  await button('[data-check="0"]');assert.equal(await p.locator('#progress').textContent(),'2 / 4')
  await button('[data-act=play]');await button('[data-act=fold]');await button('[data-act=play]')
  const paused=await p.locator('#digits').textContent()
  await p.waitForTimeout(1080)
  assert.equal(await p.locator('#digits').textContent(),paused)
  await button('[data-act=fold]');await button('[data-act=stop]');await button('[data-act=choose]');await button('[data-min="45"]')
  assert((await p.locator('#digits').textContent()).match(/^(44|45):/))
  await button('[data-act=addTask]');await p.fill('dialog input[name=title]','试用任务');await button('#save')
  await p.waitForSelector('#t4',{state:'attached'})
  await button('[data-plan=A]');await button('[data-act=new]');await p.fill('dialog input[name=title]','试用文案');await p.fill('dialog textarea','隔离复制');await button('#save')
  await p.waitForSelector('[data-copy="12"]',{timeout:2000});await button('[data-copy="12"]')
  assert.equal(await p.evaluate(()=>window.last),'隔离复制')
  for(const width of [320,390,650,820,985,1120,1440]){
   await p.setViewportSize({width,height:820})
   for(const key of ['A','B','C']){
    await button('[data-plan="'+key+'"]')
    await p.waitForTimeout(110)
    const dims=await p.evaluate(()=>({w:innerWidth,actual:document.documentElement.scrollWidth,height:document.querySelector('#entries').clientHeight,clip:document.querySelector('#workspace').scrollWidth-document.querySelector('#workspace').clientWidth}))
    if(dims.w<dims.actual||dims.height<45||dims.clip>2)console.log(key,dims)
    assert(dims.actual<=dims.w&&dims.height>=45&&dims.clip<=2,key+JSON.stringify(dims))
   }
  }
  assert.deepEqual(net,[]);assert.deepEqual(errors,[])
  fs.writeFileSync(path.join(qa,'layout-results.json'),JSON.stringify({shots,results,errors,net,tests:'Three plans, both themes, 320–1440px, filter, exact tag+text, copy through stub, keyboard reading, Pomodoro pause/resume, quick tasks and prompt draft.'},null,2))
  console.log("PASS 3 plans / 2 themes. No external requests. Clipboard receiver isolated.")
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
