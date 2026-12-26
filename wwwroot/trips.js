/* المشاوير والأماكن: حسابات مشتركة بين صفحة الطالب وصفحة الأهل */
const TRIPS=(()=>{const R=Math.PI/180,dist=(a,b)=>{const x=Math.sin((b.lat-a.lat)*R/2)**2+Math.cos(a.lat*R)*Math.cos(b.lat*R)*Math.sin((b.lng-a.lng)*R/2)**2;return 12742000*Math.asin(Math.min(1,Math.sqrt(x)))};
const near=(l,P)=>l?.lat==null?null:P.map(p=>({p,d:dist(l,p)})).filter(x=>x.d<=200).sort((a,b)=>a.d-b.d)[0]?.p.name||null;
// المشوار من «نزل» لحد «رجع»، والمسافة تقريبية لأن المكان بيتبعت كل فترة
const list=(locs,P)=>{const T=[];let t=null;for(const l of[...locs].sort((a,b)=>a.id-b.id)){if(l.kind==="out"){if(t)T.push(t);t={start:l.at,end:null,pts:[],stops:[]}}if(!t)continue;if(l.lat!=null){t.pts.push(l);const n=near(l,P);if(n&&t.stops.at(-1)!==n)t.stops.push(n)}t.last=l.at;if(l.kind==="home"){t.end=l.at;T.push(t);t=null}}if(t)T.push(t);
  return T.map(t=>({...t,km:t.pts.reduce((s,p,i)=>i?s+(dist(t.pts[i-1],p)>60?dist(t.pts[i-1],p):0):0,0)/1000,mins:Math.max(0,Math.round((new Date(t.end||t.last)-new Date(t.start))/6e4))})).reverse()};
return{dist,near,list}})();
