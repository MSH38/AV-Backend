import { writeFile } from 'node:fs/promises';
const [width='1360',height='820',name='reference-1360x820',state='expanded']=process.argv.slice(2);
const targets=await (await fetch('http://127.0.0.1:9322/json/list')).json();
const ws=new WebSocket(targets.find(t=>t.type==='page').webSocketDebuggerUrl);
await new Promise(r=>ws.addEventListener('open',r,{once:true}));
let id=0;const pending=new Map();const errors=[];
ws.addEventListener('message',({data})=>{const m=JSON.parse(data);if(m.method==='Runtime.exceptionThrown')errors.push(m.params.exceptionDetails);if(m.method==='Network.loadingFailed')errors.push(m.params);if(m.id){const p=pending.get(m.id);pending.delete(m.id);m.error?p.reject(m.error):p.resolve(m.result);}});
function send(method,params={}){return new Promise((resolve,reject)=>{pending.set(++id,{resolve,reject});ws.send(JSON.stringify({id,method,params}));});}
const evaluate=async expression=>{const r=await send('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});if(r.exceptionDetails)throw new Error(JSON.stringify(r.exceptionDetails));return r.result.value;};
await send('Page.enable');
await send('Runtime.enable');await send('Network.enable');
await send('Emulation.setDeviceMetricsOverride',{width:+width,height:+height,deviceScaleFactor:1,mobile:false});
await send('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'reduce'},{name:'prefers-color-scheme',value:'light'}]});
// Deterministic test clock: preserve initial live state and initial 754-second timer.
await send('Page.addScriptToEvaluateOnNewDocument',{source:'window.setInterval = () => 0;'});
await send('Page.navigate',{url:'http://127.0.0.1:4319/'});
for(let i=0;i<100;i++){if(await evaluate('document.readyState === "complete" && !!document.querySelector(".timer-digits")'))break;await new Promise(r=>setTimeout(r,100));}
await evaluate('document.fonts.ready.then(()=>Promise.all([...document.images].map(i=>i.decode().catch(()=>{}))))');
await new Promise(r=>setTimeout(r,1000));
await evaluate('scrollTo(0,0)');
if(state==='collapsed')await evaluate(`document.querySelector('[aria-label="Collapse sidebar"]').click()`);
if(state==='bottom')await evaluate('scrollTo(0,document.body.scrollHeight)');
if(state==='hover') { const r=await evaluate(`document.querySelector('.page-heading a[href="/live-control"]').getBoundingClientRect().toJSON()`);await send('Input.dispatchMouseEvent',{type:'mouseMoved',x:r.x+r.width/2,y:r.y+r.height/2}); }
await new Promise(r=>setTimeout(r,350));
const metrics=await evaluate(`(()=>{const keys=['.sidebar','.brand','.setup-box','.topbar','.page-heading','.event-strip','.summary-grid','.control-grid','.live-panel','.next-card','.timer-panel','.lower-grid','.bottom-grid','.app-footer'];return {width:innerWidth,height:innerHeight,dpr:devicePixelRatio,zoom:visualViewport.scale,timer:document.querySelector('.timer-digits').textContent,font:getComputedStyle(document.body).fontFamily,overflow:document.documentElement.scrollWidth>innerWidth,elements:Object.fromEntries(keys.map(k=>{const e=document.querySelector(k);return [k,e?e.getBoundingClientRect().toJSON():null]}))}})()`);
const shot=await send('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});
await writeFile(`testing/overview-visual/${name}.png`,Buffer.from(shot.data,'base64'));
metrics.browserErrors=errors;
metrics.navbar=await evaluate(`Array.from(document.querySelector('.topbar').children).map(e=>({tag:e.tagName,name:e.getAttribute('aria-label')||e.textContent,rect:e.getBoundingClientRect().toJSON()}))`);
metrics.hydration=await evaluate(`Object.keys(document.querySelector('[aria-label="${state==='collapsed'?'Expand':'Collapse'} sidebar"]') || {}).filter(k=>k.startsWith('__react'))`);
await writeFile(`testing/overview-visual/${name}.json`,JSON.stringify(metrics,null,2));
console.log(JSON.stringify(metrics));ws.close();
