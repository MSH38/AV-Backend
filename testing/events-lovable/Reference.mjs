import {writeFile} from 'node:fs/promises';
const targets=await (await fetch('http://127.0.0.1:9322/json/list',{signal:AbortSignal.timeout(5000)})).json();
const target=targets.find(t=>t.type==='page' && /localhost:5173|127.0.0.1:4319/.test(t.url));
if(!target)throw Error('No reference browser target; do not repurpose unrelated tabs');
const ws=new WebSocket(target.webSocketDebuggerUrl);await new Promise(r=>ws.addEventListener('open',r,{once:true}));
let id=0;const pending=new Map();ws.addEventListener('message',({data})=>{const m=JSON.parse(data);if(m.id){const p=pending.get(m.id);m.error?p.reject(m.error):p.resolve(m.result);}});
const send=(method,params={})=>new Promise((resolve,reject)=>{pending.set(++id,{resolve,reject});ws.send(JSON.stringify({id,method,params}));});
const evaluate=async expression=>{const r=await send('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});if(r.exceptionDetails)throw Error(JSON.stringify(r.exceptionDetails));return r.result.value;};
const [width='1360',height='820',scale='1']=process.argv.slice(2);
await send('Page.enable');await send('Emulation.setDeviceMetricsOverride',{width:+width,height:+height,deviceScaleFactor:+scale,mobile:false});
for(const [route,name] of [['/events','reference-list'],['/events/EVT-2026-042','reference-details']]){
 await send('Page.navigate',{url:'http://localhost:5173'+route});
 for(let i=0;i<60;i++){if(await evaluate('document.readyState==="complete" && !!document.querySelector(".page-heading")'))break;await new Promise(r=>setTimeout(r,100));}
 await evaluate('document.fonts.ready');await new Promise(r=>setTimeout(r,500));
 const screenshot=await send('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});
 await writeFile(`testing/events-lovable/${name}.png`,Buffer.from(screenshot.data,'base64'));
}
ws.close();
