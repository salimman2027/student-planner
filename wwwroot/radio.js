/* لاسلكي: بنبعت الصوت حتت صغيرة وانت بتتكلم (16kHz mu-law)، وبنشغّلها أول ما توصل */
const RADIO=(()=>{const SR=16000,HEARD=new Set(),IN=new Map(),wait=t=>new Promise(r=>setTimeout(r,t));let mod=null;
const enc=x=>{let s=Math.max(-1,Math.min(1,x))*32635,g=0;if(s<0){s=-s;g=128}s+=132;let e=7;for(let m=16384;e>0&&!(s&m);m>>=1)e--;return~(g|e<<4|(s>>e+3)&15)&255},
DEC=Float32Array.from({length:256},(_,b)=>{b=~b&255;const e=b>>4&7,v=(((b&15)<<3)+132<<e)-132;return(b&128?-v:v)/32768});
async function capture(stream,out){const c=MUSIC.ctx(),src=c.createMediaStreamSource(stream),mute=c.createGain(),k=c.sampleRate/SR;mute.gain.value=0;mute.connect(c.destination);let pos=0,sum=0,n=0,node;
  const feed=f=>{const o=[];for(const v of f){sum+=v;n++;if(++pos>=k){o.push(enc(sum/n));pos-=k;sum=n=0}}if(o.length)out(o)};
  if(c.audioWorklet){const u=URL.createObjectURL(new Blob(['registerProcessor("sp-mic",class extends AudioWorkletProcessor{process(i){if(i[0][0])this.port.postMessage(i[0][0].slice());return true}})'],{type:"text/javascript"}));await(mod??=c.audioWorklet.addModule(u));node=new AudioWorkletNode(c,"sp-mic");node.port.onmessage=e=>feed(e.data)}
  else{node=c.createScriptProcessor(2048,1,1);node.onaudioprocess=e=>feed(e.inputBuffer.getChannelData(0))}
  src.connect(node).connect(mute);return()=>{src.disconnect();node.disconnect();mute.disconnect()}}
// بترجع {id,finish}: finish بتستنى لحد ما آخر حتة تتبعت
function send(stream,chat,onCount){const id=Date.now().toString(36)+Math.random().toString(36).slice(2,8);let buf=[],done=false,bad=false,i=0,off=null;
  const post=async(b,e)=>{const a=new AbortController(),t=setTimeout(()=>a.abort(),6000);try{const r=await fetch(`api/talk/chat/${chat}/live?s=${id}&i=${i++}${e?"&e=1":""}`,{method:"POST",headers:{"Content-Type":"application/octet-stream"},body:b,signal:a.signal});if(!r.ok)throw 0;onCount?.((await r.json()).n)}finally{clearTimeout(t)}};
  capture(stream,o=>buf.push(...o)).then(f=>{off=f;if(done)f()}).catch(()=>bad=true);
  const run=(async()=>{try{while(!bad&&(!done||buf.length)){if(!done&&buf.length<3200){await wait(40);continue}await post(new Uint8Array(buf.splice(0,32000)))}if(i&&!bad)await post(new Uint8Array(0),1)}catch(e){bad=true}})();
  return{id,finish(){done=true;off?.();return Promise.race([run,wait(4000)])}}}
function play(e){const c=MUSIC.ctx();let s=IN.get(e.s);if(!s){s={n:0,at:0,ok:true};IN.set(e.s,s);if(IN.size>50)IN.delete(IN.keys().next().value)}if(e.i!==s.n||c.state!=="running")s.ok=false;s.n=e.i+1;
  if(e.d){const r=atob(e.d),b=c.createBuffer(1,r.length,SR),d=b.getChannelData(0);for(let j=0;j<r.length;j++)d[j]=DEC[r.charCodeAt(j)];const q=c.createBufferSource();q.buffer=b;q.connect(c.destination);if(s.at<c.currentTime+.02)s.at=c.currentTime+.22;q.start(s.at);s.at+=b.duration}
  if(e.e&&s.ok&&s.n>1)HEARD.add(e.s);return Math.max(0,s.at-c.currentTime)}
return{send,play,heard:s=>!!s&&HEARD.has(s),enc,DEC}})();
