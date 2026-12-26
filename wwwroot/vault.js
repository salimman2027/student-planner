/* خزنة الباسوردات: مفتاح عشوائي متشفر بباسورد الدخول. السيرفر بيخزن المتشفر بس. */
const VAULT=(()=>{const E=new TextEncoder(),b64=b=>btoa(String.fromCharCode(...new Uint8Array(b))),un=s=>Uint8Array.from(atob(s),c=>c.charCodeAt(0)),IT=310000,S=crypto.subtle,rnd=n=>crypto.getRandomValues(new Uint8Array(n));
const kdf=async(p,salt,it)=>S.deriveKey({name:"PBKDF2",salt,iterations:it,hash:"SHA-256"},await S.importKey("raw",E.encode(p),"PBKDF2",false,["deriveKey"]),{name:"AES-GCM",length:256},false,["encrypt","decrypt"]);
const wrap=async(raw,p)=>{const salt=rnd(16),iv=rnd(12);return{salt:b64(salt),iv:b64(iv),it:IT,key:b64(await S.encrypt({name:"AES-GCM",iv},await kdf(p,salt,IT),raw))}};
const unwrap=async(m,p)=>new Uint8Array(await S.decrypt({name:"AES-GCM",iv:un(m.iv)},await kdf(p,un(m.salt),m.it),un(m.key)));
const use=raw=>S.importKey("raw",raw,"AES-GCM",false,["encrypt","decrypt"]);
return{create:()=>rnd(32),wrap,unwrap,use,seal:async(k,o)=>{const iv=rnd(12);return{iv:b64(iv),ct:b64(await S.encrypt({name:"AES-GCM",iv},k,E.encode(JSON.stringify(o))))}},open:async(k,d)=>JSON.parse(new TextDecoder().decode(await S.decrypt({name:"AES-GCM",iv:un(d.iv)},k,un(d.ct))))}})();
