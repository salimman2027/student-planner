/* موسيقى وأصوات هادية للمذاكرة: بتتولّد على الجهاز، من غير ملفات ولا نت */
const MUSIC=(()=>{const K={calm:"موسيقى هادية",rain:"مطر",sea:"بحر"},cache={};let ac=null,src=null,gain=null,now=null,vol=.5,seq=0;
const ctx=()=>{ac??=new(window.AudioContext||window.webkitAudioContext)();if(ac.state==="suspended")ac.resume();return ac};
// ضوضاء ناعمة، وبندمج آخرها في أولها عشان التكرار ما يبانش
function noise(sec,sr,f){const n=sec*sr,x=sr*2,b=new AudioBuffer({numberOfChannels:2,length:n,sampleRate:sr});for(let c=0;c<2;c++){const t=new Float32Array(n+x),d=b.getChannelData(c);f(t,sr,c);for(let i=0;i<n;i++)d[i]=i<x?t[i]*Math.sqrt(i/x)+t[n+i]*Math.sqrt(1-i/x):t[i]}return b}
const make={
rain:sr=>noise(20,sr,(t,r)=>{let a=0,b=0,c=0,l=0;for(let i=0;i<t.length;i++){const w=Math.random()*2-1;a=.99*a+w*.08;b=.95*b+w*.14;c=.6*c+w*.25;const p=a+b+c;l+=(p-l)*.35;t[i]=l*.22}
  for(let k=0;k<t.length/r*14;k++){const s=Math.floor(Math.random()*(t.length-900)),f=1200+Math.random()*2200,g=.02+Math.random()*.035;for(let i=0;i<900;i++)t[s+i]+=Math.sin(i/r*f*6.283)*g*Math.exp(-i/140)}}),
sea:sr=>noise(36,sr,(t,r,ch)=>{let a=0,l=0;for(let i=0;i<t.length;i++){const w=Math.random()*2-1,s=i/r,m=.5-.5*Math.cos(6.283*s/12+ch*.35),e=.12+.88*m*m;a=.985*a+w*.06;l+=((a+w*.12*m)-l)*.18;t[i]=l*e*.75}}),
// 8 كوردات في 64 ثانية: نغمات طويلة ناعمة وفوقها نوت خفيفة. بنرسمها مرتين وناخد التانية عشان اللفة تكون سلسة
calm:async()=>{const sr=32000,L=64,o=new OfflineAudioContext(2,sr*L*2,sr),lp=o.createBiquadFilter(),dl=o.createDelay(1),fb=o.createGain(),wet=o.createGain();lp.type="lowpass";lp.frequency.value=1500;dl.delayTime.value=.42;fb.gain.value=.35;wet.gain.value=.4;lp.connect(o.destination);lp.connect(dl);dl.connect(fb);fb.connect(dl);dl.connect(wet);wet.connect(o.destination);
  const hz=m=>440*2**((m-69)/12),note=(m,t,d,g,at,type,pan)=>{if(t>=L*2)return;const v=o.createOscillator(),e=o.createGain(),p=o.createStereoPanner();v.type=type;v.frequency.value=hz(m);v.detune.value=pan*6;p.pan.value=pan;e.gain.setValueAtTime(0,t);e.gain.linearRampToValueAtTime(g,t+at);e.gain.setTargetAtTime(0,t+at+(at>1?d-at*2:0),at>1?1.4:.9);v.connect(e).connect(p).connect(lp);v.start(t);v.stop(t+d+7)};
  const C=[[48,55,60,64],[45,52,60,64],[41,53,57,60],[43,50,59,62],[48,55,60,67],[40,52,59,64],[41,53,60,64],[43,55,59,62]],M=[72,76,79,76,69,72,76,79,69,72,77,76,71,74,79,74,72,79,84,79,71,76,79,76,72,77,81,79,71,74,76,74];
  for(let r=0;r<2;r++){C.forEach((c,i)=>c.forEach((m,j)=>note(m,r*L+i*8,8,.055,2.4,j?"triangle":"sine",(j-1.5)*.35)));M.forEach((m,i)=>{if(i%4!==3)note(m,r*L+i*2+(i%3)*.12,2,.06,.03,"sine",i%2?.4:-.4)})}
  const b=await o.startRendering(),n=sr*L,z=new AudioBuffer({numberOfChannels:2,length:n,sampleRate:sr});for(let c=0;c<2;c++)z.copyToChannel(b.getChannelData(c).subarray(n,n*2).map(v=>v*2.4),c);return z}};
const stop=(f=.8)=>{seq++;now=null;if(!src)return;const s=src,g=gain;src=null;try{g.gain.cancelScheduledValues(ac.currentTime);g.gain.setTargetAtTime(0,ac.currentTime,f/4);s.stop(ac.currentTime+f)}catch(e){}};
async function play(k){const c=ctx();if(now===k)return;stop();if(!K[k])return;now=k;const q=seq,b=cache[k]??=await make[k](32000);if(q!==seq)return;src=c.createBufferSource();src.buffer=b;src.loop=true;gain=c.createGain();gain.gain.value=0;gain.gain.setTargetAtTime(vol*vol*1.6,c.currentTime,.7);src.connect(gain).connect(c.destination);src.start()}
return{K,ctx,play,stop,make,get now(){return now},set vol(v){vol=v;if(gain&&src)gain.gain.setTargetAtTime(v*v*1.6,ac.currentTime,.1)},get vol(){return vol}}})();
