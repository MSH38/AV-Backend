const test=require('node:test'),assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs');
const code=fs.readFileSync('src/AVSystem.Infrastructure/TimerContent/Assets/speaker.js','utf8');
test('public renderer safely renders Arabic, hides stale/background, clears and watchdogs',async()=>{
 const frame={hidden:true,style:{},children:[],replaceChildren(){this.children=[]},append(x){this.children.push(x)}};
 let data={speaker:{name:'د. أحمد <img src=x>',lecture:'محاضرة',session:'Session'},appearance:{width:1200,height:300,fontSize:36,foreground:'#FFFFFF',background:'#181E2A',transparent:false,direction:'rtl',language:'ar'},stale:false},now=0,fail=false;
 const tasks=[],intervals=[];const root={};
 vm.runInNewContext(code,{document:{getElementById:()=>frame,documentElement:root,createElement:()=>({})},location:{hash:'#token=fixture',pathname:'/speaker'},history:{replaceState(){}},URLSearchParams,AbortController,performance:{now:()=>now},setInterval:fn=>intervals.push(fn),setTimeout:(fn,ms)=>{tasks.push({fn,ms});return fn},clearTimeout:()=>{},fetch:async()=>{if(fail)throw Error();return {ok:true,json:async()=>data}}});
 const ready=()=>new Promise(setImmediate);await ready();assert.equal(frame.hidden,false);assert.equal(frame.children[0].textContent,'د. أحمد <img src=x>');assert.equal(frame.dir,'rtl');assert.equal(root.lang,'ar');assert.equal(frame.style.background,'#181E2A');
 async function poll(){const i=tasks.findIndex(x=>x.ms===200);tasks.splice(i,1)[0].fn();await ready();}
 data={...data,stale:true};await poll();assert.equal(frame.hidden,true);assert.equal(frame.children.length,0);
 data={...data,stale:false,speaker:null};await poll();assert.equal(frame.hidden,true);
 data={...data,speaker:{name:'English'}};await poll();assert.equal(frame.hidden,false);now=2100;intervals[0]();assert.equal(frame.hidden,true);
 fail=true;await poll();assert.equal(frame.hidden,true);
});
