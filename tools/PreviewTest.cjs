const {chromium}=require("playwright")
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict")
const {pathToFileURL}=require("node:url")
;(async()=>{
 const root=path.resolve(__dirname,".."),qa=path.join(root,"QA"),url=pathToFileURL(path.join(root,"Preview","index.html")).href
 const b=await chromium.launch({executablePath:process.argv[2],headless:true})
 try{
  const p=await b.newPage({viewport:{width:1120,height:800}}),errs=[],net=[],files=[]
  p.on("request",r=>{if(!r.url().startsWith("file:"))net.push(r.url())})
  p.on("pageerror",e=>errs.push(e.message))
  p.on("console",e=>{if(e.type()==='error')errs.push(e.text())})
  await p.goto(url)
  async function check(){
   await p.waitForFunction(()=>document.images[0].complete&&document.images[0].naturalWidth>0)
   const s=await p.evaluate(()=>{
    const img=document.images[0],r=img.getBoundingClientRect(),side=document.querySelector("aside").getBoundingClientRect()
    return [img.getAttribute("src"),img.naturalWidth,document.documentElement.scrollWidth<=innerWidth,side.left>r.right||side.top>=r.bottom-1]
   })
   files.push(s[0]);assert(s[1]>=288);assert(s[2]);assert(s[3])
  }
  await check()
  await p.waitForTimeout(1000)
  await p.screenshot({path:path.join(qa,"gallery.png")})
  await p.click("#black");await check()
  assert.equal(files[1],"Ink.webp")
  await p.click("#next");await check()
  for(const mode of ["white","black"]){
   await p.click("#"+mode)
   for(let tab=0;tab<3;tab++){
    await p.locator("#pages button").nth(tab).click()
    await check()
    assert.equal(files.at(-1),(mode==="white"?"mist-":"ink-")+tab+".png")
   }
  }
  await p.screenshot({path:path.join(qa,"gallery-settings.png")})
  for(let i=0;i<16;i++){await p.click("#next");await check()}
  await p.keyboard.press("ArrowRight");assert.equal(await p.locator("#n").textContent(),"01")
  await p.setViewportSize({width:390,height:844})
  await p.waitForTimeout(1300)
  await p.screenshot({path:path.join(qa,"mobile.png"),fullPage:true})
  await p.locator("nav button").nth(2).click()
  await p.locator(".labels button").nth(2).click()
  await check()
  await p.click("#white")
  await p.setViewportSize({width:320,height:746})
  await check()
  assert.equal(new Set(files).size,24)
  const workspaces=[]
  await p.click(".toolsLink")
  for(const width of [320,390,1120]){
   await p.setViewportSize({width,height:width===320?680:856})
   for(const mode of ["white","black"]){
    await p.click("#"+mode)
    for(let i=0;i<10;i++){
     await p.locator("#menu button").nth(i).click()
     await p.waitForFunction(()=>document.querySelector("#screen").complete && document.querySelector("#screen").naturalWidth>0)
     const current=await p.evaluate(()=>{
      const im=document.querySelector("#screen"),r=im.getBoundingClientRect()
      return [im.getAttribute("src"),document.documentElement.scrollWidth<=innerWidth,r.top>=document.querySelector("nav").getBoundingClientRect().bottom-1,r.bottom<=document.querySelector("footer").getBoundingClientRect().top+10]
     })
     const pathPart="../QA/"+(mode==="black"?"ink":"mist")+"-"+["library","edit","notes","sticky","calendar","tasks","today","focus","fold","time"][i]+".png"
     assert.equal(current[0],pathPart);assert(current[1] && current[2] && current[3],current.join(" "))
     workspaces.push(current[0])
    }
   }
  }
  await p.keyboard.press("ArrowRight")
  await p.waitForTimeout(240)
  assert.equal(await p.locator("#screen").getAttribute("src"),"../QA/ink-library.png")
  await p.locator("#menu button").first().click()
  await p.mouse.move(8,8)
  await p.waitForTimeout(210)
  await p.screenshot({path:path.join(qa,"gallery-desk.png")})
  await p.click("#go")
  await check()
  assert.equal(files.at(-1),"Ink.webp")
  assert.equal(new Set(workspaces).size,20)
  assert.deepEqual(errs,[]);assert.deepEqual(net,[])
  fs.writeFileSync(path.join(qa,"gallery-check.json"),JSON.stringify({verified:[...new Set(files)],desktop:[...new Set(workspaces)],external:net,errors:errs,mobile:true},null,2))
  console.log("18 animations, 6 preferences views and 20 desk views OK. Both styles OK. Keyboard, buttons and 320px to 1120px layouts OK. External requests 0.")
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
