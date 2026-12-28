'use strict'
const data=[{"name":"提交前检查","body":"检查这次改动是否遗漏边界条件。优先列出影响用户的错误，注明文件位置和最小修复方案。\n\n逐项验证空输入、重复点击、网络中断和撤销操作。每个问题附上可复现的步骤、预期结果与实际表现。\n\n最后单独列出尚未验证的部分。","tags":["开发","学习"],"fav":true,"id":0},{"name":"润色一段文字","body":"保留原意和事实，删去重复的表达。语气自然，句子要短，直接给出修改后的正文。","tags":["写作"],"fav":false,"id":1},{"name":"界面走查","body":"从第一次使用的角度检查页面。找出最容易误点的操作，给出更清楚的布局和交互方案。","tags":["设计"],"fav":true,"id":2},{"name":"读懂一个开源项目","body":"从入口开始，带我梳理模块之间的调用关系。用一个实际例子说明数据如何流动。","tags":["学习","开发"],"fav":false,"id":3},{"name":"整理会议纪要","body":"将记录整理为已确认的决定、待处理的问题和下一步行动。保留原始日期。","tags":["日常"],"fav":false,"id":4},{"name":"拆解今天的任务","body":"按优先级整理今天的工作，并给每项任务一个预计用时。","tags":["日常"],"fav":false,"id":5},{"name":"悬疑伏笔","body":"从场景里的普通物件选一个伏笔。让它先以自然的理由出现，再在结尾改变读者的判断。","tags":["写作"],"fav":false,"id":6},{"name":"科幻世界观","body":"从一个日常习惯出发，设想它在太空城市中会发生的变化，把原因写进行动与对白。","tags":["写作"],"fav":false,"id":7},{"name":"精读论文","body":"先说明论文在解决什么问题，然后用一个具体例子拆解方法和局限。","tags":["学习"],"fav":false,"id":8},{"name":"每周回顾","body":"按本周进展、待确认事项与下一步整理这份工作记录。删掉重复的事项。","tags":["日常"],"fav":false,"id":9},{"name":"接口边界","body":"列出请求超时、重复提交和输入为空时的预期行为，写成可直接运行的测试。","tags":["开发"],"fav":false,"id":10},{"name":"对白修改","body":"保留人物各自的口吻，删去对剧情的直接解释，让对白更像两个人真的在说话。","tags":["写作"],"fav":false,"id":11}]
const $=s=>document.querySelector(s),$$=s=>Array.from(document.querySelectorAll(s)),root=document.documentElement
const esc=v=>String(v).replace(/[&<>"']/g,x=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[x]))
const icons={
 sun:"M16.5 12A4.5 4.5 0 1 1 7.5 12A4.5 4.5 0 1 1 16.5 12M12 1V4M12 20V23M1 12H4M20 12H23M4.3 4.3L6.2 6.2M17.8 17.8L19.7 19.7M4.3 19.7L6.2 17.8M17.8 6.2L19.7 4.3",
 moon:"M20.4 14.2A9 9 0 0 1 9.8 3.6a9 9 0 0 0 10.6 10.6Z",
 add:"M5 12H19M12 5V19",copy:"M10 8H19Q21 8 21 10V19Q21 21 19 21H10Q8 21 8 19V10Q8 8 10 8M4 15Q3 15 3 13V5Q3 3 5 3H13Q15 3 15 5",
 check:"M4 12L10 18L20 6",down:"M5 9L12 16L19 9",up:"M5 15L12 8L19 15",x:"M6 6L18 18M18 6L6 18",
 star:"M12 2.5L15 8.6L22 9.6L17 14.4L18.2 21.2L12 18L5.8 21.2L7 14.4L2 9.6L9 8.6Z",
 edit:"M5 14L16 3Q17 2 18 3L21 6Q22 7 21 8L10 19L3 21Z M14 5L19 10",
 all:"M4 4H20V20H4Z M4 9H20M9 9V20",hash:"M10 4L7 20M17 4L14 20M4 9H21M3 15H20",
 find:"M17.6 10.5A7.1 7.1 0 1 1 3.4 10.5A7.1 7.1 0 1 1 17.6 10.5M15.8 15.8L21 21",
 cal:"M5 5H19Q21 5 21 7V19Q21 21 19 21H5Q3 21 3 19V7Q3 5 5 5ZM8 3V7M16 3V7M3 10H21M8 15H10",
 arrow:"M5 12H19M14 7L19 12L14 17",next:"M9 5L16 12L9 19",note:"M5 3H19Q21 3 21 5V14L14 21H5Q3 21 3 19V5Q3 3 5 3ZM14 21V14H21M8 8H16M8 12H12",
 paste:"M9 5H6Q4 5 4 7V19Q4 21 6 21H18Q20 21 20 19V7Q20 5 18 5H15 M9 2.8H15V7H9Z M8 12H16M8 16H13",
 pin:"M15 3L21 9M16 4L9 8L5 8L16 19L16 15L20 8M10 14L3 21",
 play:"M7 4L20 12L7 20Z",pause:"M8 5V19M16 5V19",stop:"M6 6H18V18H6Z",
 settings:"M4 6H10M15 6H20M4 12H6M11 12H20M4 18H14M19 18H20M15 6A2.5 2.5 0 1 0 10 6A2.5 2.5 0 0 0 15 6M11 12A2.5 2.5 0 1 0 6 12A2.5 2.5 0 0 0 11 12M19 18A2.5 2.5 0 1 0 14 18A2.5 2.5 0 0 0 19 18"
}
const icon=k=>'<svg viewBox="0 0 24 24" aria-hidden="true"><path d="'+icons[k]+'"/></svg>'
const tool=(id,key,label,cl='act')=>'<button class="'+cl+'" data-act="'+id+'" aria-label="'+label+'" title="'+label+'">'+icon(key)+'</button>'
const plans={A:["双列卡片 · 安装版布局","看一眼摘要就能复制，常用入口留在桌面。"],B:["聚焦搜索 · 新方案","输入关键词，按 ↑ ↓ 看完整内容，按回车复制。"],C:["经典清单 · 旧版改进","沿用左侧分类，标题和一行摘要紧凑排列，适合按名字快速查找。"]}
let plan='A',dark=location.hash==='#ink',filter='全部',phrase='',selection=0,items=[],noticeTimeout
const example='本页使用示例数据，更改仅在本次试用中有效。'
function inform(text){
 clearTimeout(noticeTimeout);$('#notice').textContent=text;$('#notice').classList.add('active')
 noticeTimeout=setTimeout(()=>$('#notice').classList.remove('active'),1750)
}
function theme(isDark){
 dark=isDark;root.dataset.theme=dark?'ink':'mist'
 $('#mist').setAttribute('aria-pressed',!dark);$('#ink').setAttribute('aria-pressed',dark)
 $('#movement').href='index.html'+(dark?'#ink':'')
 $('#actual').href='desk.html'+(dark?'#ink':'')
}
$('#mist').innerHTML=icon('sun');$('#ink').innerHTML=icon('moon')
$('#mist').onclick=()=>theme(false);$('#ink').onclick=()=>theme(true)
$('.pet').onclick=()=>location.href=$('#movement').href
const apps=withLibrary=>'<div class="apps">'+(withLibrary?'<button class="dark" data-act="prompts">提示词</button>':'')+
 ['Codex','ChatGPT'].map(s=>'<button data-lens data-act="'+s+'">'+icon('add')+s+'</button>').join('')+'</div>'
function categories(short=false) {
 const tags=['全部','收藏',...new Set(['开发','写作','设计','学习','日常',...data.flatMap(p=>p.tags)])]
 return tags.map((t,i)=>{
 const n=i===0?data.length:i===1?data.filter(p=>p.fav).length:data.filter(p=>p.tags.includes(t)).length
 return (i===2&&!short?'<div class="label">标签'+tool('addTag','add','添加标签')+'</div>':'')+
 '<button data-filter="'+esc(t)+'" data-lens class="category '+(filter===t?'active':'')+'" aria-pressed="'+(filter===t)+'">'+(short?'':icon(i===0?'all':i===1?'star':'hash'))+esc(!i&&!short?'全部提示词':t)+(short?'':'<em>'+n+'</em>')+'</button>'
 }).join('')
}
const field=wide=>'<label class="field" data-lens>'+icon('find')+'<input id="query" autocomplete="off" placeholder="'+(wide?'搜索提示词':'搜索标题、正文或 #标签')+'" value="'+esc(phrase)+'" aria-label="搜索提示词"></label>'
function design(choose,animate=true){
 plan=choose;selection=0;root.dataset.layout=plan
 for(let b of $$('[data-plan]'))b.setAttribute('aria-pressed',b.dataset.plan===plan)
 $('#name').textContent=plans[plan][0]
 $('#description').textContent=plans[plan][1]+' '+example
 const el=$('#workspace')
 if(plan==='B')el.innerHTML='<div class="bhead">'+field(true)+tool('new','add','新建提示词','dark')+'</div><div class="tags">'+categories(true)+'</div><div class="reader"><div id="entries"></div><div id="detail"></div></div><div class="bbar"><span class="tip"><kbd>↑</kbd> <kbd>↓</kbd> 切换　<kbd>Enter</kbd> 复制全文</span>'+apps(false)+'</div>'
 else el.innerHTML='<div class="head"><div class="brandMark"><img src="../assets/Rossi.ico" alt="">洛茜</div><div class="toggle">'+['提示词','便签','日历','每日任务'].map((text,i)=>'<button class="'+(!i?'active':'')+'" data-act="tab'+i+'">'+text+'</button>').join('')+'</div><div class="opts">'+tool('settings','settings','调整外观')+tool('pin','pin','置顶')+tool('close','x','收起提示词')+'</div></div><div class="inner"><div class="rail">'+categories()+'<div class="days">'+
 '<button class="category" data-act="today">'+icon('cal')+'今天<em id="progress"></em></button></div>'+apps(false)+'</div>'+
 '<section class="results"><div class="bar">'+field(false)+tool("paste","paste","从剪贴板新建","icon")+'<button class="dark" data-act="new">'+icon('add')+'新建</button></div><div id="entries"></div></section></div>'
 if(animate){el.classList.remove('launch');void el.offsetWidth;el.classList.add('launch')}
 $('#query').oninput=e=>{phrase=e.target.value;selection=0;fill()}
 $('#query').onkeydown=e=>{if(e.isComposing)return
 if(plan==='B' && (e.key==='ArrowDown'||e.key==='ArrowUp')){e.preventDefault();select(selection+(e.key==='ArrowDown'?1:-1),true)}
 if(e.key==='Enter'&&items.length){e.preventDefault();copy(items[selection])}
 if(e.key==='Escape'&&phrase){phrase=e.target.value='';fill()}
 }
 fill();countDone()
 if(plan==='B' && animate)$('#query').focus({preventScroll:true})
}
const labels=p=>'<span class="tagText">'+p.tags.map(t=>'#'+esc(t)).join('  ')+'</span>'
const actions=p=>'<div class="opts"><button class="saveStar" data-fav="'+p.id+'" title="'+(p.fav?'取消收藏':'收藏')+'" aria-pressed="'+p.fav+'">'+icon('star')+'</button>'+tool('edit'+p.id,'edit','编辑')+'</div>'
function fill(){
 let terms=phrase.toLowerCase().trim().split(/\s+/).filter(Boolean)
 items=data.filter(p=>(filter==='全部'||(filter==='收藏'?p.fav:p.tags.includes(filter)))&&terms.every(t=>
  /^[#＃].+/.test(t)?p.tags.some(tag=>tag.toLowerCase()===t.slice(1)):[p.name,p.body,...p.tags].some(v=>v.toLowerCase().includes(t))))
 let entries=$('#entries')
 selection=Math.min(Math.max(0,selection),Math.max(0,items.length-1))
 entries.innerHTML=items.map((p,i)=>plan==='B'?'<button data-lens class="pick" data-pick="'+i+'"><span class="order">'+String(i+1).padStart(2,'0')+'</span><strong>'+esc(p.name)+'</strong>'+icon('next')+'</button>':
  '<article data-lens class="unit"><button class="copy" data-copy="'+p.id+'" aria-label="复制 '+esc(p.name)+'"><strong>'+esc(p.name)+'</strong><span class="short">'+esc(p.body)+'</span><span class="foot">'+labels(p)+'<span class="hint">'+icon('copy')+'</span></span></button>'+actions(p)+'</article>').join('')||'<div class="empty">没有匹配的提示词</div>'
 if(plan==='B')select(selection)
}
function select(i,follow=false){
 selection=Math.min(Math.max(0,i),Math.max(0,items.length-1))
 $$('.pick').forEach((el,k)=>{el.classList.toggle('active',k===selection);el.setAttribute('aria-pressed',k===selection);if(k===selection&&follow)el.scrollIntoView({block:'nearest'})})
 const p=items[selection]
 $('#detail').innerHTML=p?'<div class="cap">'+labels(p)+actions(p)+'</div><h2 data-fade>'+esc(p.name)+'</h2><p data-fade>'+esc(p.body)+'</p><div class="foot"><small>'+p.body.length+' 字符</small><button data-lens class="dark" data-copy="'+p.id+'">'+icon('copy')+'复制全文</button></div>':''
}
async function copy(p){
 if(!p)return
 try{await navigator.clipboard.writeText(p.body)}
 catch{form('复制全文','<textarea readonly name="body">'+esc(p.body)+'</textarea><p>选中后按 Ctrl + C 复制</p>',null);$('dialog textarea').select();return}
 const button=$('[data-copy="'+p.id+'"]')
 if(!button)return
 const target=button.querySelector('.hint')||button
 const old=target.dataset.old||target.innerHTML
 target.dataset.old=old
 target.innerHTML=icon('check')+' 已复制';target.classList.add('good')
 clearTimeout(target.revert);target.revert=setTimeout(()=>{target.innerHTML=old;target.classList.remove('good')},1230)
}

const tasks=[
 {id:0,name:'检查编辑器快捷键',time:'11:30',done:false},
 {id:1,name:'散步十分钟',time:'13:30',done:false},
 {id:2,name:'备份项目文件',time:'15:30',done:false},
 {id:3,name:'整理昨天的反馈',time:'09:30',done:true}]
let folded=false,choosing=false,minutes=25,deadline=0,remaining=0,timer=0,pinned=true
const taskCount=()=>tasks.filter(t=>t.done).length+' / '+tasks.length
function countDone(){if($('#progress'))$('#progress').textContent=taskCount()}
const current=()=>deadline||remaining
function tick(){
 clearTimeout(timer)
 const el=$('#digits')
 if(!el)return
 if(!current()){el.textContent=minutes+' 分钟';return}
 let dur=deadline?Math.max(0,deadline-Date.now()):remaining
 if(!dur){inform(minutes===5?'休息结束':'专注完成');deadline=remaining=0;minutes=25;widget();return}
 let sec=Math.ceil(dur/1000)
 el.textContent=String(Math.floor(sec/60)).padStart(2,'0')+':'+String(sec%60).padStart(2,'0')
 $('#bar').style.width=90*(1-dur/(minutes*60000))+'%'
 if(!document.hidden&&deadline)timer=setTimeout(tick,(dur-1)%1000+13)
}
function widget(){
 const clock='<div class="clock" data-lens><button data-act="play" class="play '+(deadline?'running':'')+'" aria-label="'+(deadline?'暂停':remaining?'继续':'开始专注')+'">'+icon(deadline?'pause':'play')+'<span>'+(deadline?minutes===5?'休息':'专注':remaining?'继续':'番茄钟')+'</span><time id="digits"></time></button><i id="bar"></i>'+
 (folded?'':current()?tool('stop','stop','结束计时','mini'):tool('choose',choosing?'up':'down','选择时长','mini'))+'</div>'
 const widget=$('#widget')
 const last=Array.from(widget.querySelectorAll('.task')).reduce((m,node)=>{m[node.id]=node.getBoundingClientRect().top;return m},{})
 widget.classList.toggle('folded',folded)
 widget.innerHTML='<div class="top"><button class="title" data-act="today">今天<small>'+taskCount()+'</small></button>'+
 (folded?clock:tool('addTask','add','添加任务')+'<button title="置顶" data-act="pinWidget" style="color:'+(pinned?'var(--hot)':'var(--dim)')+'">'+icon('pin')+'</button>')+
 tool('fold',folded?'down':'up',folded?'展开':'折叠')+(folded?'':tool('hide','x','收起桌面卡'))+
 '</div>'+(folded?'':'<div class="tasks">'+tasks.slice().sort((a,b)=>a.done-b.done||(a.time||'99').localeCompare(b.time||'99')).map(t=>'<div id="t'+t.id+'" class="task '+(t.done?'done':'')+'"><button class="check" data-check="'+t.id+'" aria-label="切换任务完成状态" aria-pressed="'+t.done+'">'+(t.done?icon('check'):'')+'</button><button class="taskTitle" data-task="'+t.id+'">'+esc(t.name)+'</button><time>'+esc(t.time)+'</time></div>').join('')+'</div>'+clock+(choosing?'<div class="durations">'+[25,45,50,5].map(n=>'<button data-min="'+n+'">'+(n===5?'休息 ':'')+n+' 分</button>').join('')+'</div>':'')+apps(true))
 countDone();tick()
 if(matchMedia('(prefers-reduced-motion: reduce)').matches)return
 $$('.task').forEach(node=>{
  if(last[node.id]===undefined)return
  const d=last[node.id]-node.getBoundingClientRect().top
  if(d)node.animate([{transform:'translateY('+d+'px)',opacity:.42},{transform:'translateY(0)',opacity:1}],{duration:205,easing:'cubic-bezier(.17,.96,.33,1.04)'})
 })
}
const dialog=$('dialog')
function form(title,fields,save){
 dialog.querySelector('h2').textContent=title
 dialog.querySelector('.fields').innerHTML=fields
 $('#save').textContent=save?'保存':'知道了'
 dialog.returnValue=''
 dialog.onclose=()=>{if(save&&dialog.returnValue==='save')save(Object.fromEntries(new FormData(dialog.querySelector('form'))))}
 dialog.showModal();const input=dialog.querySelector('input,textarea');if(input)input.focus()
}
function edit(p){
 const source=p||{name:'',tags:filter!=='全部'&&filter!=='收藏'?[filter]:[],body:''}
 form(p?'编辑提示词':'新建提示词','<input name="title" maxlength="100" placeholder="标题" value="'+esc(source.name)+'"><textarea required maxlength="524288" name="body" placeholder="提示词内容">'+esc(source.body)+'</textarea><input name="tags" maxlength="80" placeholder="用空格分隔标签" value="'+esc(source.tags.join(' '))+'"><p>'+example+'</p>',values=>{
  if(!values.body.trim())return
  if(!p){p={id:data.length,fav:filter==='收藏'};data.unshift(p)}
  p.name=values.title.trim()||values.body.slice(0,18);p.body=values.body
  p.tags=Array.from(new Set(values.tags.split(/[\s,，]+/).map(t=>t.replace(/^#/,'')).filter(Boolean)))
  filter='全部';phrase='';design(plan,false)
 })
}
function taskEdit(t){
 form(t?'编辑任务':'添加任务','<input name="title" maxlength="160" required placeholder="任务名称" value="'+esc(t?t.name:'')+'"><input name="time" type="time" value="'+(t?t.time:'')+'"><p>此处仅试用布局，提醒请在桌面洛茜里设置。</p>',v=>{
  if(!v.title.trim())return
  if(!t){t={id:tasks.length,done:false};tasks.push(t)}
  t.name=v.title;t.time=v.time;widget()
 })
}
function pickPage(which){
 if(which===0)return design(plan)
 const key=['library','notes','calendar','tasks'][which]
 form(['提示词','便签','日历','每日任务'][which],'<img class="snapshot" src="../QA/'+(dark?'ink':'mist')+'-'+key+'.png" alt="实机界面"><p>安装版示例</p>',null)
}
function start(n){choosing=false;minutes=n;remaining=0;deadline=Date.now()+minutes*60000;widget()}
const act={
 focus(){if(plan==='B')$('#query').focus()},
 play(){
  if(deadline){remaining=Math.max(1,deadline-Date.now());deadline=0}
  else if(remaining){deadline=Date.now()+remaining;remaining=0}
  else return start(minutes)
  widget()
 },
 choose(){choosing=!choosing;widget()},
 stop(){deadline=remaining=0;minutes=25;widget()},
 fold(){folded=!folded;choosing=false;widget();bounce($('#widget'))},
 hide(){folded=true;widget();inform('试用页保留折叠入口')},
 pinWidget(){pinned=!pinned;widget();inform(pinned?'桌面卡已标记置顶':'已取消置顶标记')},
 new(){edit(null)},addTask(){taskEdit(null)},addTag(){edit(null);$('input[name=tags]').focus()},
 paste(){edit(null);$('textarea').focus();inform('按 Ctrl + V 粘贴示例')},
 today(){if(folded){folded=false;widget()}else pickPage(3)},
 close(){$('#workspace').classList.add('closed');$('#workspace').inert=true;inform('点桌面卡的提示词可重新打开')},
 prompts(){const w=$('#workspace');w.classList.remove('closed');w.inert=false;$('#query').focus({preventScroll:true});bounce(w)},
 settings(){theme(!dark)},pin(){inform('安装版可将窗口置顶')},
 Codex(){inform('安装版在此新建 Codex 对话')},ChatGPT(){inform('安装版在此打开 ChatGPT')}
}
$('#dismiss').formNoValidate=true
function bounce(el){if(!matchMedia('(prefers-reduced-motion: reduce)').matches)el.animate([{transform:'scale(.989)',opacity:.72},{transform:'scale(1.005)',offset:.72},{transform:'scale(1)',opacity:1}],{duration:218,easing:'cubic-bezier(.26,.8,.35,1)'})}
document.addEventListener('click',e=>{
 let btn=e.target.closest('button')
 if(!btn||dialog.contains(btn))return
 const d=btn.dataset
 if(d.plan){$('#workspace').inert=false;$('#workspace').classList.remove('closed');design(d.plan)}
 if('filter' in d){filter=d.filter;phrase='';design(plan,false)}
 if('copy' in d)copy(data.find(p=>p.id===Number(d.copy)))
 if('fav' in d){
  const p=data.find(p=>p.id===Number(d.fav));p.fav=!p.fav
  const y=$('#entries').scrollTop,idx=selection
  design(plan,false);if(plan==='B')select(idx)
  $('#entries').scrollTop=y
 }
 if('pick' in d)select(Number(d.pick),true)
 if('min' in d)start(Number(d.min))
 if('check' in d){const t=tasks.find(x=>x.id===Number(d.check));t.done=!t.done;widget()}
 if('task' in d)taskEdit(tasks.find(x=>x.id===Number(d.task)))
 if(d.act){
  if(d.act.startsWith('edit'))edit(data.find(p=>p.id===Number(d.act.slice(4))))
  else if(/^tab\d$/.test(d.act))pickPage(+d.act.slice(-1))
  else if(act[d.act])act[d.act]()
 }
})
document.addEventListener('keydown',e=>{
 if(dialog.open || e.isComposing)return
 if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='f'){e.preventDefault();act.prompts();$('#query').select()}
 if(e.key==='Escape')act.prompts()
})
document.addEventListener('visibilitychange',tick)
const reduce=window.matchMedia('(prefers-reduced-motion: reduce)')
let lit=[],frame=0,x=0,y=0
function clearLight(){lit.forEach(item=>item.classList.remove('lit'));lit=[]}
function renderLight(){
 frame=0;clearLight()
 for(const dx of [-19,0,19])for(const dy of [-19,0,19]){
  const el=document.elementFromPoint(x+dx,y+dy)?.closest('[data-lens]')
  if(!el||lit.includes(el))continue
  const b=el.getBoundingClientRect()
  el.style.setProperty('--x',x-b.x+'px');el.style.setProperty('--y',y-b.y+'px')
  el.classList.add('lit');lit.push(el)
 }
}
document.addEventListener('pointermove',e=>{if(reduce.matches||e.pointerType==='touch')return;x=e.clientX;y=e.clientY;if(!frame)frame=requestAnimationFrame(renderLight)},{passive:true})
document.addEventListener('pointerleave',clearLight)
document.addEventListener('scroll',clearLight,true)
document.addEventListener('pointerover',e=>{
 const result=e.target.closest('[data-pick]')
 if(result&&e.pointerType!=='touch'&&Number(result.dataset.pick)!==selection)select(Number(result.dataset.pick))
})
theme(dark)
const initial=new URLSearchParams(location.search).get('plan')
design(['A','B','C'].includes(initial)?initial:plan);widget()
