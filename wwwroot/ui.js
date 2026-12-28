/* اللغة والإضاءة وشكل البرنامج: بيتحمّل أول حاجة عشان الصفحة ما ترمش */
const UI=(()=>{const R=document.documentElement,get=k=>{try{return localStorage.getItem("sp-"+k)||""}catch(e){return""}},put=(k,v)=>{try{v?localStorage.setItem("sp-"+k,v):localStorage.removeItem("sp-"+k)}catch(e){}};
const en=get("lang")==="en";
const light=v=>{put("light",v);R.style.colorScheme=v==="light"||v==="dark"?v:""},mode=v=>{put("mode",v);v?R.dataset.mode=v:delete R.dataset.mode},lang=v=>{put("lang",v==="en"?"en":"");window.SPNative?.setLang?.(v==="en"?"en":"ar");location.reload()};
light(get("light"));mode(get("mode"));window.SPNative?.setLang?.(en?"en":"ar");
let t=s=>s;
if(en){R.lang="en";R.dir="ltr";R.style.setProperty("--al","left");document.write('<script src="en.js"><\/script>');
  const A=/[\u0621-\u064a]/;let X=null;
  const prep=()=>{for(const k of Object.keys(EN))if(k.startsWith("، ")&&!(k.slice(2)in EN))EN[k.slice(2)]=EN[k].replace(/^, ?/,"");X=Object.entries(EN).filter(([k])=>k.includes("{}")).map(([k,v])=>{const lit=k.replace(/[^\u0621-\u064a]/g,"").length;return{n:lit,v,re:new RegExp("^"+k.split("{}").map(p=>p.trim().replace(/[.*+?^${}()|[\]\\]/g,"\\$&").replace(/\s+/g,"\\s+")).join("\\s*(.*?)\\s*")+"$","s")}}).sort((a,b)=>b.n-a.n)};
  const word=w=>!A.test(w)?w:EN[w]??null;
  const go=(s,d)=>{if(!A.test(s)||d>5)return s;const m=s.match(/^(\s*)(.*?)(\s*)$/s),k=m[2].replace(/\s+/g," "),w=x=>m[1]+x+m[3];if(Object.hasOwn(EN,k))return w(EN[k]);
    let r=k.match(/^([\d.,]+) (نجوم|نجمة)$/);if(r)return w(r[1]+(r[1]==="1"?" star":" stars"));
    if(r=k.match(/^(\d+\.) (.+)$/)){const q=EN["سورة "+r[2]];return w(r[1]+" "+(q?q.replace("Surah ",""):go(r[2],d+1)))}
    if(r=k.match(/^([\d.,%]+) (.+)$/)){const q=go(r[2],d+1);if(!A.test(q))return w(r[1]+" "+q)}
    const T=k.split(" ").map(word);if(T.every(x=>x!==null))return w(T.join(" "));
    const p=k.split(/(?<=[.!؟?:])\s+/);if(p.length>1&&p.every(y=>Object.hasOwn(EN,y)))return w(p.map(y=>EN[y]).join(" "));
    for(const x of X){const c=k.match(x.re);if(!c)continue;const g=c.slice(1).map(y=>go(y,d+1));if(x.n<3&&g.some(y=>A.test(y)))continue;let i=0;return w(x.v.replace(/\{\}/g,()=>g[i++]).replace(/ +/g," ").replace(/ ([,.])/g,"$1").trim())}
    if(k.includes("،")){const p=k.split(/\s*،\s*/);return w(p.map(y=>go(y,d+1)).join(", "))}
    if(p.length>1)return w(p.map(y=>go(y,d+1)).join(" "));return s};
  const memo=new Map();t=s=>{if(typeof s!=="string"||!A.test(s))return s;if(!window.EN)return s;X??prep();let r=memo.get(s);if(r===undefined){r=go(s,0);if(memo.size>4000)memo.clear();memo.set(s,r)}return r};
  // كلام الناس (الرسايل) ما بيتترجمش
  const skip=e=>!e||/^(SCRIPT|STYLE|TEXTAREA)$/.test(e.tagName)||(e.closest?.(".ms")&&!/^(I|BUTTON)$/.test(e.tagName))||!!e.closest?.("[translate=no]"),AT=["placeholder","aria-label","label","alt"];
  const node=n=>{if(n.nodeType===3){if(skip(n.parentElement))return;const r=t(n.data);if(r!==n.data)n.data=r}else if(n.nodeType===1){for(const a of AT){const v=n.getAttribute(a);if(v){const r=t(v);if(r!==v)n.setAttribute(a,r)}}n.childNodes.forEach(node)}};
  new MutationObserver(L=>{if(!window.EN)return;for(const m of L){if(m.type==="childList")m.addedNodes.forEach(node);else node(m.target)}}).observe(R,{subtree:true,childList:true,characterData:true,attributes:true,attributeFilter:AT});
  document.addEventListener("DOMContentLoaded",()=>node(R))}
/* زراير اللغة والإضاءة لأي صفحة فيها data-ui */
const seg=(k,now,o)=>`<div class="ui-seg">${o.map(([v,n])=>`<button type="button" data-uk="${k}" data-uv="${v}" aria-pressed="${v===now}">${n}</button>`).join("")}</div>`;
const bar=()=>`<style>.ui-seg{display:flex;gap:6px;margin:6px 0}.ui-seg button{flex:1}.ui-seg [aria-pressed=true]{background:#ffd23f;color:#1b1f4b;border-color:#1b1f4b}</style>${seg("lang",en?"en":"ar",[["ar","\u0639\u0631\u0628\u064a\u200c"],["en","English"]])}${seg("light",get("light"),[["","زي الموبايل"],["light","فاتح"],["dark","غامق"]])}`;
document.addEventListener("DOMContentLoaded",()=>document.querySelectorAll("[data-ui]").forEach(e=>e.innerHTML=bar()));
document.addEventListener("click",e=>{const b=e.target.closest?.("[data-uk]");if(!b)return;const{uk,uv}=b.dataset;if(uk==="lang"){if((uv==="en")!==en)lang(uv);return}light(uv);b.parentElement.querySelectorAll("button").forEach(x=>x.setAttribute("aria-pressed",x===b))});
return{en,get,mode,bar,t:s=>t(s),loc:en?"en-GB":"ar-EG-u-nu-latn"}})();
const T=UI.t,LOC=UI.loc;
