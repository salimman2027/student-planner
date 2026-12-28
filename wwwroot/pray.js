/* مواقيت الصلاة: بتتحسب على الموبايل من مكان الشمس، من غير نت. الطريقة حسب البلد */
const PRAY=(()=>{const r=Math.PI/180,sin=d=>Math.sin(d*r),cos=d=>Math.cos(d*r),acos=x=>Math.acos(x)/r,fix=(a,b)=>((a%b)+b)%b;
// زاوية الفجر، زاوية العشا أو دقايق بعد المغرب، دقايق احتياط للضهر والمغرب
const M={EG:{f:19.5,i:17.5},SA:{f:18.5,im:90},AE:{f:18.2,i:18.2,d:3,m:3},KW:{f:18,i:17.5},QA:{f:18,im:90},W:{f:18,i:17}},ZM={"Africa/Cairo":"EG","Asia/Riyadh":"SA","Asia/Dubai":"AE","Asia/Kuwait":"KW","Asia/Qatar":"QA"};
const z=(tz,o)=>Object.fromEntries(Object.entries(o).map(([k,v])=>[k,{n:v[0],lat:v[1],lng:v[2],tz}]));
const C={...z("Africa/Cairo",{cairo:["القاهرة",30.0444,31.2357],giza:["الجيزة",30.0131,31.2089],alex:["الإسكندرية",31.2001,29.9187],mans:["المنصورة",31.0409,31.3785],tanta:["طنطا",30.7865,31.0004],zag:["الزقازيق",30.5877,31.502],port:["بورسعيد",31.2653,32.3019],suez:["السويس",29.9668,32.5498],ism:["الإسماعيلية",30.5965,32.2715],fay:["الفيوم",29.3084,30.8428],minya:["المنيا",28.1099,30.7503],asyut:["أسيوط",27.1809,31.1837],sohag:["سوهاج",26.5591,31.6957],luxor:["الأقصر",25.6872,32.6396],aswan:["أسوان",24.0889,32.8998],hurg:["الغردقة",27.2579,33.8116]}),
...z("Asia/Riyadh",{riyadh:["الرياض",24.7136,46.6753],jeddah:["جدة",21.4858,39.1925],makkah:["مكة",21.3891,39.8579],madinah:["المدينة المنورة",24.5247,39.5692],dammam:["الدمام",26.4207,50.0888]}),
...z("Asia/Dubai",{dubai:["دبي",25.2048,55.2708],abudhabi:["أبوظبي",24.4539,54.3773]}),...z("Asia/Kuwait",{kuwait:["مدينة الكويت",29.3759,47.9774]}),...z("Asia/Qatar",{doha:["الدوحة",25.2854,51.531]})};
const N=["الفجر","الشروق","الظهر","العصر","المغرب","العشاء"],TZ=Intl.DateTimeFormat().resolvedOptions().timeZone;
function sun(jd){const D=jd-2451545,g=fix(357.529+.98560028*D,360),q=fix(280.459+.98564736*D,360),L=fix(q+1.915*sin(g)+.02*sin(2*g),360),e=23.439-.00000036*D;let ra=Math.atan2(cos(e)*sin(L),cos(L))/r/15;return{d:Math.asin(sin(e)*sin(L))/r,e:q/15-fix(ra,24)}}
const ramadan=t=>{try{return new Intl.DateTimeFormat("en-u-ca-islamic-umalqura",{month:"numeric"}).format(t)==="9"}catch(e){return false}};
// بترجع 6 أوقات بالملي ثانية ليوم y-m-d في المكان ده
function times(y,m,d,p){const k=M[ZM[p.tz]||"W"],u0=Date.UTC(y,m-1,d),j0=u0/864e5+2440587.5,at=(h,f)=>{let t=h;for(let i=0;i<4;i++)t=f(sun(j0+(t-p.lng/15)/24));return t};
  const noon=s=>12-((s.e+12)%24-12),ha=(a,s)=>acos((-sin(a)-sin(p.lat)*sin(s.d))/(cos(p.lat)*cos(s.d)))/15;
  const T=[at(5,s=>noon(s)-ha(k.f,s)),at(6,s=>noon(s)-ha(.833,s)),at(12,noon),at(15,s=>noon(s)+ha(-Math.atan(1/(1+Math.tan(Math.abs(p.lat-s.d)*r)))/r,s)),at(18,s=>noon(s)+ha(.833,s)),0];
  T[5]=k.im?T[4]+(ramadan(u0+432e5)&&ZM[p.tz]==="SA"?120:k.im)/60:at(20,s=>noon(s)+ha(k.i,s));
  const night=24-(T[4]-T[1]);if(isNaN(T[0]))T[0]=T[1]-night*k.f/60;if(isNaN(T[5]))T[5]=T[4]+night*k.i/60;
  T[2]+=(k.d||0)/60;T[4]+=(k.m||0)/60;return T.map(h=>Math.round((u0+(h-p.lng/15)*36e5)/6e4)*6e4)}
const hm=(t,tz)=>new Intl.DateTimeFormat("en-GB",{hour:"2-digit",minute:"2-digit",hourCycle:"h23",timeZone:tz}).format(t);
const def=()=>Object.keys(C).find(k=>C[k].tz===TZ)||"cairo";
const place=p=>p?.city==="gps"&&p.lat!=null?{n:"مكاني بالـGPS",lat:+p.lat,lng:+p.lng,tz:TZ}:C[p?.city]||C[def()];
return{C,N,times,hm,place,def}})();
