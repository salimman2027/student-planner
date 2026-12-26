/* رسومات أصلية للبرنامج: الشخصيات والميداليات والأيقونات */
const ART=(()=>{
const SKIN=["#ffd9b3","#e0a878","#a86b43"],INK="#1b1f4b";
const KINDS={
 hero:["البطل الخارق","البطلة الخارقة","#8b5cf6"],driver:["سواق السباقات","سواقة السباقات","#ff7a1a"],basket:["نجم السلة","نجمة السلة","#14b8c4"],foot:["نجم الكورة","نجمة الكورة","#22c55e"],
 gamer:["الجيمر","الجيمر","#ec4899"],astro:["رائد الفضاء","رائدة الفضاء","#3b82f6"],genius:["العبقري","العبقرية","#facc15"],artist:["الفنان","الفنانة","#f43f5e"]};
const HAIR={b:[["short","قصير"],["curly","كيرلي"],["spiky","سبايكي"]],g:[["long","طويل"],["pony","ديل حصان"],["hijab","حجاب"]]};
const starPath=(x,y,r)=>{let p="";for(let i=0;i<10;i++){const a=-Math.PI/2+i*Math.PI/5,q=i%2?r*.48:r;p+=(i?"L":"M")+(x+q*Math.cos(a)).toFixed(1)+" "+(y+q*Math.sin(a)).toFixed(1)}return p+"Z"};
const S=`stroke="${INK}" stroke-width="4" stroke-linejoin="round" stroke-linecap="round"`;
function avatar(a={},mood="happy"){
  const k=KINDS[a.k]?a.k:"hero",g=a.g==="g"?"g":"b",h=HAIR[g].some(x=>x[0]===a.h)?a.h:HAIR[g][0][0],sk=SKIN[a.s]||SKIN[0],hc=g==="g"?"#5b2c1a":"#2c2140",hj="#ff8fb8";
  const BODY="M34 204Q34 146 84 140L116 140Q166 146 166 204Z",body=c=>`<path d="${BODY}" fill="${c}" ${S}/>`;
  let back="",suit="",prop="",top="";
  if(k==="hero"){back=`<path d="M52 146Q6 180 14 206L186 206Q194 180 148 146Z" fill="#ff7a1a" ${S}/>`;suit=body("#16b981")+`<circle cx="100" cy="176" r="19" fill="#fff" ${S}/><path d="${starPath(100,177,14)}" fill="#ff7a1a"/>`;
    top=`<path d="M62 80Q80 68 100 78Q120 68 138 80Q136 100 118 98Q106 96 100 88Q94 96 82 98Q64 100 62 80Z" fill="#16b981" ${S}/>`}
  if(k==="driver"){suit=body("#ff7a1a")+`<path d="M86 141L86 202M114 141L114 202" stroke="#fff" stroke-width="9"/><path d="M80 140Q100 156 120 140" fill="none" stroke="${INK}" stroke-width="7"/>`;
    top=`<path d="M52 92Q46 30 100 30Q154 30 148 92L136 92Q138 62 100 62Q62 62 64 92Z" fill="#14b8c4" ${S}/><path d="M88 31L88 61M112 31L112 61" stroke="#fff" stroke-width="8"/>`}
  if(k==="basket"){suit=`<path d="M34 204Q34 146 84 140L116 140Q166 146 166 204Z" fill="${sk}" ${S}/><path d="M62 204L66 143L84 140Q100 160 116 140L134 143L138 204Z" fill="#14b8c4" ${S}/><path d="${starPath(100,182,13)}" fill="#fff"/>`;
    prop=`<circle cx="164" cy="170" r="25" fill="#ff8a2b" ${S}/><path d="M139 170H189M164 145V195M147 152Q164 170 147 188M181 152Q164 170 181 188" fill="none" stroke="${INK}" stroke-width="3"/>`;
    if(h!=="hijab")top=`<path d="M61 66Q100 52 139 66L140 76Q100 62 60 76Z" fill="#facc15" ${S}/>`}
  if(k==="foot"){suit=body("#22c55e")+`<path d="M68 146V202M100 158V202M132 146V202" stroke="#fff" stroke-width="10"/><path d="M82 140L100 160L118 140" fill="#fff" ${S}/>`;
    prop=`<circle cx="164" cy="172" r="24" fill="#fff" ${S}/><path d="M164 161L174 168L170 180H158L154 168Z" fill="${INK}"/><path d="M164 161V149M174 168L186 164M170 180L177 190M158 180L151 190M154 168L142 164" stroke="${INK}" stroke-width="3"/>`}
  if(k==="gamer"){suit=body("#ec4899")+`<path d="M72 142Q100 172 128 142" fill="none" stroke="#fff" stroke-width="7"/>`;
    top=`<path d="M56 86Q50 30 100 30Q150 30 144 86" fill="none" stroke="${INK}" stroke-width="13"/><path d="M56 86Q50 30 100 30Q150 30 144 86" fill="none" stroke="#facc15" stroke-width="6"/><rect x="46" y="72" width="17" height="30" rx="8" fill="#facc15" ${S}/><rect x="137" y="72" width="17" height="30" rx="8" fill="#facc15" ${S}/>`;
    prop=`<path d="M68 176Q100 166 132 176Q146 200 130 202Q120 202 114 192H86Q80 202 70 202Q54 200 68 176Z" fill="#3b82f6" ${S}/><path d="M80 178V188M75 183H85" stroke="#fff" stroke-width="4"/><circle cx="117" cy="180" r="3.5" fill="#facc15"/><circle cx="124" cy="186" r="3.5" fill="#fff"/>`}
  if(k==="astro"){suit=body("#f5f7ff")+`<rect x="78" y="164" width="44" height="28" rx="6" fill="#3b82f6" ${S}/><circle cx="90" cy="178" r="4" fill="#facc15"/><circle cx="104" cy="178" r="4" fill="#ff5a5f"/><path d="M62 140Q100 164 138 140" fill="none" stroke="#ff7a1a" stroke-width="9"/>`;
    top=`<circle cx="100" cy="82" r="57" fill="#bfe9ff" fill-opacity=".28" ${S}/><path d="M62 58Q70 42 86 36" fill="none" stroke="#fff" stroke-width="6" stroke-linecap="round"/>`}
  if(k==="genius"){suit=body("#fff")+`<path d="M84 140L100 172L116 140Z" fill="#8b5cf6" ${S}/><path d="M100 172V204" ${S}/>`;
    top=`<g fill="#d9f3ff" fill-opacity=".75" ${S}><circle cx="83" cy="86" r="15"/><circle cx="117" cy="86" r="15"/></g><path d="M98 86H102" ${S}/>`;
    prop=`<path d="M154 138V156L138 190Q136 200 146 200H178Q188 200 186 190L170 156V138Z" fill="#fff" ${S}/><path d="M147 178H177L184 192Q184 197 178 197H146Q140 197 141 191Z" fill="#22c55e"/><circle cx="158" cy="170" r="4" fill="#22c55e"/><path d="M150 138H174" ${S}/>`}
  if(k==="artist"){suit=body("#f43f5e")+`<path d="M46 170H154M42 188H158" stroke="#fff" stroke-width="7"/>`;
    top=`<path d="M52 58Q56 24 106 26Q158 30 146 58Q100 44 52 58Z" fill="#3b82f6" ${S}/><path d="M104 26V16" ${S}/>`;
    prop=`<path d="M136 172Q140 146 168 150Q192 156 186 180Q178 202 154 198Q158 184 148 184Q134 186 136 172Z" fill="#ffe0b0" ${S}/><circle cx="152" cy="166" r="5" fill="#ff5a5f"/><circle cx="168" cy="163" r="5" fill="#22c55e"/><circle cx="176" cy="177" r="5" fill="#3b82f6"/>`}
  let hb="",hf="",face=`<circle cx="60" cy="88" r="9" fill="${sk}" ${S}/><circle cx="140" cy="88" r="9" fill="${sk}" ${S}/><rect x="86" y="116" width="28" height="32" fill="${sk}" ${S}/><path d="M60 80Q60 42 100 42Q140 42 140 80Q140 126 100 126Q60 126 60 80Z" fill="${sk}" ${S}/>`;
  if(h==="short")hf=`<path d="M58 80Q52 34 100 34Q148 34 142 80Q138 62 124 58Q96 66 78 56Q64 62 58 80Z" fill="${hc}" ${S}/>`;
  if(h==="spiky")hf=`<path d="M58 78L52 50L68 52L70 30L88 42L100 22L112 42L130 30L132 52L148 50L142 78Q132 60 100 60Q68 60 58 78Z" fill="${hc}" ${S}/>`;
  if(h==="curly")hf=`<g fill="${hc}" ${S}><circle cx="62" cy="62" r="13"/><circle cx="138" cy="62" r="13"/><circle cx="76" cy="44" r="15"/><circle cx="124" cy="44" r="15"/><circle cx="100" cy="38" r="17"/></g><path d="M66 62Q100 40 134 62L128 46H72Z" fill="${hc}"/>`;
  if(h==="long"){hb=`<path d="M52 80Q46 32 100 32Q154 32 148 80L154 152Q128 162 100 156Q72 162 46 152Z" fill="${hc}" ${S}/>`;hf=`<path d="M58 84Q54 38 100 38Q146 38 142 84Q138 62 108 54Q86 72 58 84Z" fill="${hc}" ${S}/>`}
  if(h==="pony"){hb=`<path d="M128 44Q176 34 174 88Q172 120 156 130Q160 92 134 70Z" fill="${hc}" ${S}/>`;hf=`<path d="M58 82Q52 36 100 36Q148 36 142 82Q136 60 100 58Q66 60 58 82Z" fill="${hc}" ${S}/><circle cx="142" cy="48" r="8" fill="#ff5a5f" ${S}/>`}
  if(h==="hijab")face=`<path d="M50 86Q46 30 100 30Q154 30 150 86Q152 130 146 158Q100 184 54 158Q48 130 50 86Z" fill="${hj}" ${S}/><path d="M66 82Q66 50 100 50Q134 50 134 82Q134 122 100 122Q66 122 66 82Z" fill="${sk}" ${S}/><path d="M76 132Q104 150 138 128" fill="none" stroke="#e0608f" stroke-width="4" stroke-linecap="round"/>`;
  const eye=mood==="sleep"?`<path d="M76 88Q83 95 90 88M110 88Q117 95 124 88" fill="none" ${S}/>`:`<circle cx="83" cy="87" r="6.5" fill="${INK}"/><circle cx="117" cy="87" r="6.5" fill="${INK}"/><circle cx="85.500" cy="84.500" r="2.200" fill="#fff"/><circle cx="119.500" cy="84.500" r="2.200" fill="#fff"/>`;
  const mouth=mood==="wow"?`<path d="M84 101H116Q114 119 100 119Q86 119 84 101Z" fill="#8a1c3b" ${S}/>`:mood==="sleep"?`<path d="M94 106H106" ${S}/>`:`<path d="M87 103Q100 116 113 103" fill="none" ${S}/>`;
  const cheeks=`<g fill="#ff6b81" fill-opacity=".4"><circle cx="73" cy="101" r="6"/><circle cx="127" cy="101" r="6"/></g>`;
  // ماسك البطل تحت العين، وباقي الإكسسوارات فوق
  const under=k==="hero"?top:"",over=k==="hero"?"":top;
  const order=h==="hijab"?back+suit+face:back+hb+suit+face;
  return`<svg viewBox="0 0 200 204" class="av" role="img" aria-label="${KINDS[k][g==="g"?1:0]}">${order}${cheeks}${under}${eye}${mouth}${hf}${over}${prop}</svg>`}
const star=(on=true,c="")=>`<svg viewBox="0 0 24 24" class="star ${c}" aria-hidden="true"><path d="${starPath(12,12.8,11)}" fill="${on?"#ffc800":"#cfd6e6"}" stroke="${on?"#c77800":"#a5afc6"}" stroke-width="1.500" stroke-linejoin="round"/></svg>`;
const TIER=[["#cfd6e6","#a5afc6"],["#e39a5b","#9a5520"],["#dbe4f0","#7f8da6"],["#ffd23f","#b87900"],["#7ee7ff","#1787b8"]];
const PIC={lock:"M7 10V7Q7 2 12 2Q17 2 17 7V10H20V22H4V10ZM10 10H14V7Q14 5 12 5Q10 5 10 7ZM12 13A2 2 0 0 0 11 17V19H13V17A2 2 0 0 0 12 13Z",mic:"M12 2Q16 2 16 6V11Q16 15 12 15Q8 15 8 11V6Q8 2 12 2ZM5 10H7Q7 16 12 16Q17 16 17 10H19Q19 17 13 18V20H16V22H8V20H11V18Q5 17 5 10Z",coin:"M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM10.500 6H13.500V18H10.500ZM8 9H16V11H8Z",id:"M2 5H22V19H2ZM8 8A2.500 2.500 0 1 0 8 13A2.500 2.500 0 1 0 8 8ZM4 17H12Q12 14 8 14Q4 14 4 17ZM14 9H20V11H14ZM14 13H20V15H14Z",flame:"M12 3Q18 9 17 14Q16 20 12 20Q7 20 7 14Q7 11 9 9Q10 12 12 12Q14 8 12 3Z",book:"M4 6Q8 4 12 7Q16 4 20 6V18Q16 16 12 19Q8 16 4 18Z",cap:"M2 10L12 5L22 10L12 15ZM6 13V17Q12 21 18 17V13L12 16.500Z",up:"M12 3L20 12H15V20H9V12H4Z",bag:"M6 9Q6 6 9 6V5Q9 3 12 3Q15 3 15 5V6Q18 6 18 9V20H6ZM9 13V16H15V13Z",
 pencil:"M4 20L5 15L16 4L20 8L9 19Z",game:"M7 8H17Q22 8 22 15Q22 19 19 18L16 15H8L5 18Q2 19 2 15Q2 8 7 8Z",film:"M3 5H21V19H3ZM10 9V15L15 12Z",out:"M12 2Q19 2 19 9Q19 14 12 22Q5 14 5 9Q5 2 12 2ZM12 6A3 3 0 1 0 12 12A3 3 0 1 0 12 6Z",ice:"M12 2Q18 2 18 9H6Q6 2 12 2ZM7 11H17L12 22Z",ball:"M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM12 8L16 11L14.500 15.500H9.500L8 11Z",gift:"M3 8H11V12H3ZM13 8H21V12H13ZM4 13H11V21H4ZM13 13H20V21H13ZM12 7Q6 7 7 4Q9 1 12 7Q15 1 17 4Q18 7 12 7Z"};
const pic=(n,c="currentColor")=>`<svg viewBox="0 0 24 24" class="pic" aria-hidden="true"><path d="${PIC[n]||PIC.gift}" fill="${c}" fill-rule="evenodd"/></svg>`;
const medal=(t,n)=>{const[c,d]=TIER[t];return`<svg viewBox="0 0 80 100" class="medal" aria-hidden="true"><path d="M20 2H36L46 38L32 44Z" fill="${t?"#ff5a5f":"#cfd6e6"}"/><path d="M60 2H44L34 38L48 44Z" fill="${t?"#3b82f6":"#b9c2d6"}"/><circle cx="40" cy="66" r="30" fill="${c}" stroke="${d}" stroke-width="4"/><circle cx="40" cy="66" r="22" fill="none" stroke="${d}" stroke-width="2" stroke-dasharray="3 4"/><g transform="translate(24 50) scale(1.330)"><path d="${PIC[n]}" fill="${d}" fill-rule="evenodd"/></g></svg>`};
const eagle=()=>`<svg viewBox="0 0 120 110" class="eagle" aria-hidden="true"><g ${S}><path d="M34 50Q8 34 4 58Q14 58 12 68Q22 66 22 76Q32 74 38 84Z" fill="#c98a1b"/><path d="M86 50Q112 34 116 58Q106 58 108 68Q98 66 98 76Q88 74 82 84Z" fill="#c98a1b"/><path d="M34 60Q34 14 60 14Q86 14 86 60Q86 98 60 98Q34 98 34 60Z" fill="#f2b632"/><path d="M44 66Q60 56 76 66Q76 92 60 92Q44 92 44 66Z" fill="#fff3cf"/><path d="M48 98V106M56 98V106M64 98V106M72 98V106" fill="none"/><path d="M52 46L68 46L60 60Z" fill="#ff7a1a"/></g><circle cx="48" cy="38" r="9" fill="#fff" ${S}/><circle cx="72" cy="38" r="9" fill="#fff" ${S}/><circle cx="50" cy="39" r="4" fill="${INK}"/><circle cx="70" cy="39" r="4" fill="${INK}"/><path d="${starPath(60,78,9)}" fill="#ff5a5f"/></svg>`;
return{eagle,avatar,star,medal,pic,KINDS,HAIR,SKIN,PIC}})();
