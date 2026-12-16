'use strict';
const frame = document.getElementById('speaker');
const token = new URLSearchParams(location.hash.slice(1)).get('token') || '';
history.replaceState(null, '', location.pathname);
let last = -Infinity;
function hide(){frame.hidden=true;frame.replaceChildren();}
setInterval(()=>{if(performance.now()-last>=2000)hide();},100);
async function poll(){
 const abort=new AbortController();const timeout=setTimeout(()=>abort.abort(),1500);
 try{
  const response=await fetch('/speaker/state',{headers:{Authorization:'Bearer '+token},cache:'no-store',signal:abort.signal});
  if(!response.ok)throw new Error('Unavailable');
  const data=await response.json();last=performance.now();
  if(data.stale||!data.speaker){hide();return;}
  const a=data.appearance;frame.replaceChildren();frame.dir=a.direction;document.documentElement.lang=a.language;
  Object.assign(frame.style,{width:a.width+'px',height:a.height+'px',fontSize:a.fontSize+'px',color:a.foreground,background:a.transparent?'transparent':a.background});
  for(const field of ['name','title','affiliation','specialty','lecture','session']){
   const text=data.speaker[field];if(!text)continue;
   const row=document.createElement('div');row.className=field;row.dir=a.direction;row.textContent=text;frame.append(row);
  }
  frame.hidden=false;
 }catch{hide();}finally{clearTimeout(timeout);setTimeout(poll,200);}
}
poll();
