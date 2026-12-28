const {chromium}=require('playwright')
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict'),{pathToFileURL}=require('node:url')
;(async()=>{
 const base=path.resolve(__dirname,'..'),qa=path.join(base,'QA')
 const result={checked:[],errors:[],external:[],sizes:[],count:0}
 const browser=await chromium.launch({headless:true,executablePath:process.argv[2]})
 try{
  const page=await browser.newPage({viewport:{width:1180,height:850}})
  page.on('pageerror',e=>result.errors.push(e.message))
  page.on('console',e=>{if(e.type()==='error')result.errors.push(e.text())})
  page.on('request',q=>{if(!q.url().startsWith('file:'))result.external.push(q.url())})
  await page.goto(pathToFileURL(path.join(base,'Preview','style.html')).href)
  const read=async()=>{
    await page.waitForFunction(()=>Array.from(document.images).every(i=>i.naturalWidth>0&&i.complete),null,{timeout:4800})
    const ref=await page.locator('#hero').getAttribute('src')
    const a=await page.locator('#large').getAttribute('href')
    assert.equal(a,ref)
    if(!result.checked.includes(a))result.checked.push(a)
    result.count++
  }
  await read()
  await page.waitForTimeout(420)
  await page.screenshot({path:path.join(qa,'style-cream.png'),fullPage:true})
  await page.click('#theme')
  await page.locator('.track button').nth(2).click()
  await read()
  await page.waitForTimeout(400)
  await page.screenshot({path:path.join(qa,'style-coal.png'),fullPage:true})
  await page.click('#magnify')
  assert.equal(await page.locator('#art').getAttribute('aria-pressed'),'true')
  await page.keyboard.press('Escape')
  assert.equal(await page.locator('#art').getAttribute('aria-pressed'),'false')
  assert.equal(await page.locator('#catalog button').count(),16)
  for(let k=0;k<16;k++){
   await page.locator('#catalog button').nth(k).click()
   await read()
   const n=await page.locator('.track button').count()
   for(let j=0;j<n;j++){
     await page.locator('.track button').nth(j).click()
     await read()
     if(j===1||j===2){
       const before=await page.locator('#phases button[aria-pressed=true]').innerText()
       await page.keyboard.press('ArrowRight')
       assert.notEqual(await page.locator('#phases button[aria-pressed=true]').innerText(),before)
       await page.keyboard.press('ArrowLeft')
       assert.equal(await page.locator('#phases button[aria-pressed=true]').count(),1)
     }
   }
  }
  await page.click('#next')
  await page.getByRole('button',{name:'对照',exact:true}).click()
  await read()
  assert.equal(await page.locator('#label').textContent(),'等你回复')
  for(const width of [1280,1024,822,781,700,430,375,320]){
    await page.setViewportSize({width,height:820})
    await page.waitForTimeout(335)
    await page.getByRole('button',{name:'动作',exact:true}).click()
    await read()
    const full=await page.locator('.frame').boundingBox()
    assert(full.height>248)
    await page.getByRole('button',{name:'对照',exact:true}).click()
    await read()
    const info=await page.evaluate(()=>{
       const r=sel=>document.querySelector(sel).getBoundingClientRect(),stage=r('.studio'),track=r('.track'),clip=r('.frame'),select=r('#catalog')
       return {width:innerWidth,flow:document.documentElement.scrollWidth<=innerWidth,buttons:track.left>=stage.left&&track.right<=stage.right,
        parts:clip.width>stage.width*.88&&Math.abs(clip.height/clip.width-.46)<.005&&clip.top>=r('.duo').bottom-1&&clip.bottom<=r('#phases').top+1,blocks:stage.right<=select.left||stage.bottom<=select.top}
    })
    result.sizes.push(info)
    if(width===375)await page.screenshot({path:path.join(qa,'style-mobile.png')})
  }
  await page.setViewportSize({width:1160,height:1060})
  await page.getByRole('link',{name:'手势一览'}).click()
  const ready=async()=>await page.waitForFunction(()=>Array.from(document.images).every(i=>i.naturalWidth>0&&i.complete),null,{timeout:4800})
  await ready()
  if(await page.locator('html').getAttribute('data-ink')!==null)await page.click('#theme')
  await page.mouse.move(1,1)
  await page.screenshot({path:path.join(qa,'hands-overview.png'),fullPage:true})
  await page.click('#theme')
  await page.setViewportSize({width:375,height:805})
  await page.screenshot({path:path.join(qa,'hands-mobile.png'),fullPage:true})
  for(const width of [1360,928,740,551,412,375,320]){
    await page.setViewportSize({width,height:805})
    assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
  }
  const links=await page.locator('main a').evaluateAll(as=>as.map(a=>a.href))
  result.linked=[]
  for(const url of links){
    await page.goto(url)
    await read()
    const key=new URL(url).searchParams.get('pose')
    const source=await page.locator('#hero').getAttribute('src')
    assert(source.includes(key+'.'))
    if(url.includes('play=1'))assert.equal(source,key+'.webp')
    result.linked.push(source)
  }
  fs.writeFileSync(path.join(qa,'style-checks.json'),JSON.stringify(result,null,2))
  assert.deepEqual(result.external,[])
  assert.deepEqual(result.errors,[])
  for(const x of result.sizes)assert(x.flow&&x.buttons&&x.parts&&x.blocks,JSON.stringify(x))
  console.log('Passed',result.count,'media selections',result.checked.length,'assets',result.sizes.length,'widths. Zero remote requests.')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
