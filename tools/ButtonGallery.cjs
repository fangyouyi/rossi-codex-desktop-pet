const {chromium}=require('playwright')
const {pathToFileURL}=require('node:url')
const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict')
;(async()=>{
 const root=path.resolve(__dirname,'..'), file=pathToFileURL(path.join(root,'Preview','buttons.html')).href
 const qa=path.join(root,'QA','Buttons')
 const b=await chromium.launch({headless:true,executablePath:process.argv[2]})
 try{
   const page=await b.newPage()
   const summary={sizes:[],viewed:0,issues:[],external:[],assets:[]}
   page.on('pageerror',e=>summary.issues.push(String(e)))
   page.on('console',e=>{if(e.type()==='error')summary.issues.push(e.text())})
   page.on('request',r=>{if(!r.url().startsWith("file:"))summary.external.push(r.url().split(':')[0])})
   const ready=async()=>page.evaluate(async()=>{for(const image of document.images){await image.decode();if(!image.naturalWidth)throw Error('image load')}})
   await page.goto(file);await ready()
   assert.equal(await page.locator('#pages button').count(),6,'includes the custom timer')
   for(const [width,height] of [[1260,850],[920,706],[690,790],[412,865],[390,844],[360,750],[320,670]]){
     await page.setViewportSize({width,height})
     for(let theme=0;theme<2;theme++){
       await page.locator('#theme button').nth(theme).click()
       for(let i=0;i<6;i++){
         await page.locator('#pages button').nth(i).click()
         await ready()
         const data=await page.evaluate(()=>{
            const frame=document.querySelector('#frame').getBoundingClientRect()
            const photo=document.querySelector('#picture')
            return [document.documentElement.scrollWidth,frame.x,frame.right,frame.width,photo.getAttribute('src'),document.querySelectorAll('.well button[aria-pressed=true]').length]
         })
         assert(data[0]<=width+1&&data[1]>=0&&data[2]<=width+1&&data[3]>140&&data[5]===2,JSON.stringify(data))
         if(!summary.assets.includes(data[4]))summary.assets.push(data[4])
         summary.viewed++
         if(i===3)assert(data[4].endsWith('-custom.png'),'shows timer editor')
         if(i===4)assert(data[4].endsWith('-chats.png'),'shows expanded conversations')
         if(i===0&&width===1260&&theme===0||i===5&&width===390&&theme===1){
             await page.waitForTimeout(450)
             await page.screenshot({path:path.join(qa,width===1260?'overview.png':'small.png')})
         }
         if(i===5){
           await page.locator('.play').click()
           await ready()
           assert((await page.locator('#picture').getAttribute('src')).endsWith('press-000.png'))
           await page.locator('.play').click()
           await ready()
         }
       }
     }
     summary.sizes.push(width)
   }
   await page.keyboard.press("ArrowRight")
   assert.equal(await page.locator('#stage').getAttribute('data-mode'),'pair')
   await page.keyboard.press("ArrowLeft")
   assert.equal(await page.locator('#stage').getAttribute('data-mode'),'animation')
   await page.goto(file+'#custom')
   await page.reload()
   await ready()
   assert.equal(await page.locator('#stage').getAttribute('data-mode'),'custom')
   await page.emulateMedia({reducedMotion:'reduce'})
   await page.reload()
   await page.locator('#pages button').last().click()
   await ready()
   assert((await page.locator('#picture').getAttribute('src')).endsWith('press-000.png'))
   assert.equal(summary.viewed,84);assert.equal(summary.assets.length,11)
   assert.deepEqual(summary.external,[]);assert.deepEqual(summary.issues,[])
   fs.writeFileSync(path.join(qa,'gallery.json'),JSON.stringify(summary,null,2))
   console.log('PASS 84 views, 7 widths, both themes, keyboard, custom timer link, reduced motion, all local.')
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
