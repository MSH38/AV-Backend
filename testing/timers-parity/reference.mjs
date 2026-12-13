import {writeFile} from 'node:fs/promises';
const targets=await (await fetch('http://127.0.0.1:9323/json/list')).json();
const ws=new WebSocket(targets.find(t=>t.type==='page').webSocketDebuggerUrl);
await new Promise(r=>ws.addEventListener('open',r,{once:true}));
let id=0;const pending=new Map();
ws.addEventListener('message',({data})=>{const m=JSON.parse(data);if(m.id){const p=pending.get(m.id);m.error?p.reject(m.error):p.resolve(m.result);}});
const send=(method,params={})=>new Promise((resolve,reject)=>{pending.set(++id,{resolve,reject});ws.send(JSON.stringify({id,method,params}));});
const evaluate=async expression=>{const r=await send('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});if(r.exceptionDetails)throw Error(JSON.stringify(r.exceptionDetails));return r.result.value;};
await send('Page.enable');
await send('Page.addScriptToEvaluateOnNewDocument',{source:'window.setInterval=()=>0;'});
for(const width of [1360,600]) {
 await send('Emulation.setDeviceMetricsOverride',{width,height:1000,deviceScaleFactor:1,mobile:false});
 await send('Page.navigate',{url:'http://localhost:5173/timers'});
 for(let i=0;i<80;i++){if(await evaluate('document.readyState==="complete" && !!document.querySelector(".timer-digits")'))break;await new Promise(r=>setTimeout(r,100));}
 await evaluate('document.fonts.ready');await new Promise(r=>setTimeout(r,500));
 const metrics=await evaluate(`(()=>{const selectors=['.page-heading','.control-grid','.panel','.panel-heading','.panel-body','.timer-panel','.timer-digits','.timer-label','.timer-controls','.field'];return {width:innerWidth,height:innerHeight,dpr:devicePixelRatio,elements:Object.fromEntries(selectors.map(s=>[s,[...document.querySelectorAll(s)].map(e=>{let c=getComputedStyle(e);return {text:e.textContent,rect:e.getBoundingClientRect().toJSON(),color:c.color,background:c.backgroundColor,font:c.font,padding:c.padding,gap:c.gap}})])),colors:Object.fromEntries(['--timer','--sidebar-foreground','--sidebar-muted','--sidebar-accent','--primary','--foreground','--muted-foreground','--border','--warning','--success'].map(k=>{const c=document.createElement('canvas').getContext('2d');c.fillStyle=getComputedStyle(document.documentElement).getPropertyValue(k).trim();return [k,c.fillStyle]}))}})()`);
 await writeFile(`testing/timers-parity/reference-${width}.json`,JSON.stringify(metrics,null,2));
 const shot=await send('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});
 await writeFile(`testing/timers-parity/reference-${width}.png`,Buffer.from(shot.data,'base64'));
}
ws.close();
