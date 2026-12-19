// u2f lô live → Figma qua use_figma. Code gửi = `const D=<nội dung batches/bN.json>;` + file này (tổng <= 50k ký tự).
// Đổi theo project (giá trị ví dụ): PAGE = page Screens · HOLDER = frame giữ ảnh đã upload (Tmp-ScreenImages, tên con = tên ảnh;
// GIỮ frame này — dựng lại cần imageHash của nó) · GRID = layout grid style của frame màn ('' = không) · F = font theo kiểu chữ Unity.
// Chạy lại an toàn: frame cũ (theo id mapping, rồi theo tên) bị thay TẠI CHỖ; màn own=figma không bị đụng. Trả {out:[[tên, id, số node]], miss:[ảnh/component thiếu], conflict:[[tên, id, lý do]]}.
const PAGE='0:1',HOLDER='19:2',GRID=''; // user 2026-10-09: không gắn layout grid vào frame màn
// SW_K: UIShadow Outline8 (8 bản sao lệch ±d) phủ vành ~1.2·d quanh nét chữ (đo 2026-10-09: d=3 → 3.7 px, d=6 → 7.1 px); OUTSIDE stroke Figma = đúng w mỗi phía.
// S.own==='figma' (mapping repo AI/FigmaUI/figma_mapping.json): màn do Figma quản lý → KHÔNG dựng, báo vào conflict. Frame cũ tìm theo S.fid rồi theo tên (cả trong group/section), dựng lại đúng chỗ + đúng cha.
const SW_K=1.2;
// Tên layer PascalCase nối '-' ngay lúc dựng (cùng luật tidy.js): bỏ '(Clone)', 'bg.1' → 'Bg-2', giữ Slice-/Tile-.
const PC=s=>{if(/^(Slice|Tile)-\d+-\d+$/.test(s))return s;let m=String(s).replace(/\(Clone\)/g,'').trim().replace(/^fil$/,'fill');let suf='';const d=m.match(/\.(\d+)$/);if(d){suf='-'+(+d[1]+1);m=m.slice(0,-d[0].length)}if(/^[A-Z][A-Za-z0-9]*(-[A-Za-z0-9]+)*$/.test(m))return m+suf;return m.split(/[_\s.]+/).filter(Boolean).map(p=>p[0].toUpperCase()+p.slice(1)).join('')+suf};
const pg=await figma.getNodeByIdAsync(PAGE);await figma.setCurrentPageAsync(pg);
const H={};for(const c of (await figma.getNodeByIdAsync(HOLDER)).children)if(c.fills&&c.fills[0]&&c.fills[0].imageHash)H[c.name]=c.fills[0].imageHash;
const F={Normal:{family:'Fredoka',style:'SemiBold'},Italic:{family:'Fredoka',style:'SemiBold'},Bold:{family:'Fredoka',style:'Bold'},BoldAndItalic:{family:'Fredoka',style:'Bold'}};
for(const k in F)await figma.loadFontAsync(F[k]);
const CM={N:'MIN',X:'MAX',C:'CENTER',S:'STRETCH',K:'SCALE'},CC={},miss=[],out=[],conflict=[];
const col=h=>({r:parseInt(h.substr(1,2),16)/255,g:parseInt(h.substr(3,2),16)/255,b:parseInt(h.substr(5,2),16)/255});
const al=h=>h.length>7?parseInt(h.substr(7,2),16)/255:1;
const sp=(h,boost)=>({type:'SOLID',color:col(h),opacity:boost?1-Math.pow(1-al(h),3):al(h)});
const mx=v=>Math.max(.01,v);
function hash(nm){const h=H[nm];if(!h)miss.push(nm);return h}
function img(nm,fit,op){const h=hash(nm);if(!h)return {type:'SOLID',color:{r:1,g:0,b:1},opacity:.3};
 const p=fit?{type:'IMAGE',imageHash:h,scaleMode:'FIT'}:{type:'IMAGE',imageHash:h,scaleMode:'CROP',imageTransform:[[1,0,0],[0,1,0]]};if(op!=null)p.opacity=op;return p}
function tile(e){const h=hash(e.ti[0]);if(!h)return {type:'SOLID',color:{r:1,g:0,b:1},opacity:.3};const p={type:'IMAGE',imageHash:h,scaleMode:'TILE',scalingFactor:e.ti[1]};if(e.io!=null)p.opacity=e.io;return p}
// 9-slice gốc Figma: 9 rect CROP cùng 1 ảnh, ràng buộc MIN/STRETCH/MAX → resize giữ góc như Unity
function nine(par,e,w,h){const [nm,SW,SH,bi,b,ctr]=e.s9;const hh=hash(nm);if(!hh)return;
 const sx=[0,bi[0],SW-bi[2],SW],sy=[0,bi[1],SH-bi[3],SH],dx=[0,b[0],w-b[2],w],dy=[0,b[1],h-b[3],h],CH=['MIN','STRETCH','MAX'];
 for(let j=0;j<3;j++)for(let i=0;i<3;i++){if(i==1&&j==1&&!ctr)continue;const ww=dx[i+1]-dx[i],hh2=dy[j+1]-dy[j];let sw=sx[i+1]-sx[i],sh=sy[j+1]-sy[j];
  if(ww<.5||hh2<.5)continue;let s0x=sx[i],s0y=sy[j];if(sw<=0){s0x=Math.min(Math.max(0,sx[i]-.5),SW-1);sw=1}if(sh<=0){s0y=Math.min(Math.max(0,sy[j]-.5),SH-1);sh=1}const r=figma.createRectangle();r.name='Slice-'+j+'-'+i;par.appendChild(r);r.resize(ww,hh2);r.x=dx[i];r.y=dy[j];
  const p={type:'IMAGE',imageHash:hh,scaleMode:'CROP',imageTransform:[[sw/SW,0,s0x/SW],[0,sh/SH,s0y/SH]]};if(e.io!=null)p.opacity=e.io;r.fills=[p];
  r.constraints={horizontal:CH[i],vertical:CH[j]}}}
// Tiled + border: 9 mảnh ảnh riêng — góc CROP giữ nguyên, cạnh + giữa TILE (lặp như Unity)
function tile9(par,e,w,h){const [pcs,b,sc]=e.t9;const dx=[0,b[0],w-b[2],w],dy=[0,b[1],h-b[3],h],CH=['MIN','STRETCH','MAX'];
 for(let j=0;j<3;j++)for(let i=0;i<3;i++){const nm=pcs[j*3+i];if(!nm)continue;const hh=hash(nm);if(!hh)continue;const ww=dx[i+1]-dx[i],hh2=dy[j+1]-dy[j];if(ww<.5||hh2<.5)continue;
  const r=figma.createRectangle();r.name='Tile-'+j+'-'+i;par.appendChild(r);r.resize(ww,hh2);r.x=dx[i];r.y=dy[j];
  const p=(i==1||j==1)?{type:'IMAGE',imageHash:hh,scaleMode:'TILE',scalingFactor:sc}:{type:'IMAGE',imageHash:hh,scaleMode:'CROP',imageTransform:[[1,0,0],[0,1,0]]};
  if(e.io!=null)p.opacity=e.io;r.fills=[p];r.constraints={horizontal:CH[i],vertical:CH[j]}}}
async function mk(e,w,h){
 if(e.cp){if(!(e.cp in CC))CC[e.cp]=await figma.getNodeByIdAsync(e.cp);const c=CC[e.cp];
  if(!c){miss.push(e.cp);const r=figma.createRectangle();r.resize(mx(w),mx(h));r.fills=[];return [r,0,0]}
  if(w<.5||h<.5){const r=figma.createFrame();r.resize(mx(w),mx(h));r.fills=[];return [r,0,0]} // fill rộng 0 (thanh tiến độ 0%): không dựng instance (rescale ra mẩu thừa)
  const n=c.createInstance();let tw=w,th=h,ox=0,oy=0;
  if(e.f){const s=Math.min(w/n.width,h/n.height);tw=n.width*s;th=n.height*s;ox=(w-tw)/2;oy=(h-th)/2}
  let s=1;if(e.b){if(e.b[0]>0)s=Math.min(s,tw/e.b[0]);if(e.b[1]>0)s=Math.min(s,th/e.b[1])}
  if(s<1&&s>0){n.resize(mx(tw/s),mx(th/s));n.rescale(s)}else n.resize(mx(tw),mx(th));
  if(e.io!=null)n.opacity=e.io;return [n,ox,oy]}
 if(e.t){const t=figma.createText(),[s,sz,cl,ag,st,fx]=e.t;t.fontName=F[st]||F.Normal;t.characters=s||'';t.fontSize=Math.max(1,sz);
  t.fills=[sp(cl)];t.textAutoResize='NONE';t.resize(mx(w),mx(h));
  t.textAlignHorizontal={Left:'LEFT',Center:'CENTER',Right:'RIGHT'}[ag.replace(/Upper|Middle|Lower/,'')]||'CENTER';
  t.textAlignVertical=ag.startsWith('Upper')?'TOP':ag.startsWith('Lower')?'BOTTOM':'CENTER';
  const ef=[];for(const f of fx||[]){if(f[0]==='o'&&al(f[1])>0){t.strokes=[sp(f[1],true)];t.strokeWeight=Math.round(SW_K*Math.abs(f[2])*2)/2;t.strokeAlign='OUTSIDE'}
   else if(f[0]==='s'&&al(f[1])>0){const c=col(f[1]);ef.push({type:'DROP_SHADOW',color:{r:c.r,g:c.g,b:c.b,a:al(f[1])},offset:{x:f[2],y:f[3]},radius:0,spread:0,visible:true,blendMode:'NORMAL'})}}
  if(ef.length)t.effects=ef;
  // Unity hiện 1 dòng → Figma auto-width (font Figma rộng hơn chút sẽ không bẻ dòng), căn theo alignment trong khung cũ
  if(e.t[6]){t.textAutoResize='WIDTH_AND_HEIGHT';const hz=t.textAlignHorizontal,vt=t.textAlignVertical;
   return [t,hz==='LEFT'?0:hz==='RIGHT'?w-t.width:(w-t.width)/2,vt==='TOP'?0:vt==='BOTTOM'?h-t.height:(h-t.height)/2]}
  return [t,0,0]}
 if(e.s9){const fr=figma.createFrame();fr.resize(mx(w),mx(h));fr.fills=[];fr.clipsContent=false;nine(fr,e,w,h);return [fr,0,0]}
 if(e.t9){const fr=figma.createFrame();fr.resize(mx(w),mx(h));fr.fills=[];fr.clipsContent=false;tile9(fr,e,w,h);return [fr,0,0]}
 const r=e.i||e.fl||e.ti?figma.createRectangle():figma.createFrame();r.resize(mx(w),mx(h));
 r.fills=e.i?[img(e.i,e.f,e.io)]:e.ti?[tile(e)]:e.fl?[sp(e.fl)]:[];return [r,0,0]}
for(const S of D){
 if(S.own==='figma'){conflict.push([S.name,S.fid||'',"Figma quản lý — bỏ qua"]);continue}
 let old=S.fid?await figma.getNodeByIdAsync(S.fid):null;if(old&&old.type!=='FRAME')old=null;
 const same=pg.findAll(o=>o.type==='FRAME'&&o.name===S.name&&o.parent&&['PAGE','GROUP','SECTION'].includes(o.parent.type));
 if(!old)old=same[0]||null;const slot=old?{par:old.parent,x:old.x,y:old.y,idx:old.parent.children.indexOf(old)}:null;
 for(const o of same)if(o!==old)o.remove();if(old)old.remove();
 const K={},P={},N={},A={};let root;for(const n of S.n)if(n[1]>=0)K[n[1]]=1;
 for(const n of S.n){const [i,p,nm,x,y,w,h,c,e]=n;P[i]=n;let nd,ox=0,oy=0;
  if(p<0){nd=figma.createFrame();nd.resize(1080,2400);nd.fills=[{type:'SOLID',color:{r:.35,g:.35,b:.35}}];nd.clipsContent=true;
   if(GRID)await nd.setGridStyleIdAsync(GRID);if(slot){slot.par.insertChild(Math.min(slot.idx,slot.par.children.length),nd);nd.x=slot.x;nd.y=slot.y}else{pg.appendChild(nd);nd.x=S.x;nd.y=S.y}nd.name=S.name;
   root=nd;N[i]=nd;A[i]=1;
   if(e.i||e.fl||e.cp||e.t||e.s9||e.ti||e.t9){const [l]=await mk(e,1080,2400);nd.appendChild(l);l.name=PC(nm);l.constraints={horizontal:'STRETCH',vertical:'STRETCH'}}
   continue}
  if(K[i]){nd=figma.createFrame();nd.resize(mx(w),mx(h));nd.clipsContent=!!e.k;
   nd.fills=e.i&&!e.cp?[img(e.i,e.f,e.io)]:e.ti?[tile(e)]:e.fl&&!e.t?[sp(e.fl)]:[];
   if(e.s9)nine(nd,e,w,h);if(e.t9)tile9(nd,e,w,h);
   if(e.cp||e.t){const [l,lx,ly]=await mk(e,w,h);nd.appendChild(l);l.x=lx;l.y=ly;l.name=e.cp?'Bg':'Text';
    l.constraints={horizontal:'STRETCH',vertical:'STRETCH'}}}
  else [nd,ox,oy]=await mk(e,w,h);
  nd.name=PC(nm);N[p].appendChild(nd);N[i]=nd;
  const q=P[p],lx=x-q[3]+ox,ly=y-q[4]+oy;
  const rr=(e.r||0)-((q[8]&&q[8].r)||0); // exporter ghi góc xoay THẾ GIỚI → trừ góc cha, không thì con xoay gấp đôi
  if(rr){const t=rr*Math.PI/180,co=Math.cos(t),si=Math.sin(t),cx=lx+nd.width/2,cy=ly+nd.height/2;
   nd.relativeTransform=[[co,si,cx-(co*nd.width/2+si*nd.height/2)],[-si,co,cy-(-si*nd.width/2+co*nd.height/2)]]}
  else{nd.x=lx;nd.y=ly}
  A[i]=e.a!=null?e.a:A[p];if(A[p]>0&&A[i]!==A[p])nd.opacity=Math.min(1,A[i]/A[p]);
  try{nd.constraints={horizontal:CM[c[0]],vertical:CM[c[1]]}}catch(_){}}
 out.push([S.name,root.id,S.n.length])}
return {out,miss:[...new Set(miss)],conflict};
