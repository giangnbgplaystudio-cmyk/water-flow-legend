// u2f tidy: dọn frame màn ĐÃ dựng (không dựng lại). Gửi qua use_figma: `const ARGS={ids:['64:2354'],dry:false};` + file này.
// Luật (user 2026-10-09): gỡ wrapper không chức năng · giữ Scroll/Viewport/Content/List/Safe (khung danh sách, vùng an toàn) ·
// xoá khung rỗng (trừ Fill thanh tiến độ) · tên PascalCase nối '-' (bỏ '(Clone)', 'bg.1' → 'Bg-2') · không đụng bên trong instance / 9-slice.
const KEEP=/^(viewport|content|scroll|scrollview|scroll_view|list|safe|safearea|safe_area|mask|grid|layout)$|scroll|tabgroup/i;
const GENERIC=/^(bg|bg_button|bgbutton|image|img|container|panel|content|text|text_body|textbody|icon|frame_icon|frameicon)(\.\d+)?$/i;
const pascal=s=>{if(/^(Slice|Tile)-\d+-\d+$/.test(s))return s;let m=s.replace(/\(Clone\)/g,'').trim().replace(/^fil$/,'fill');let suf='';const d=m.match(/\.(\d+)$/);if(d){suf='-'+(+d[1]+1);m=m.slice(0,-d[0].length)}
 if(/^[A-Z][A-Za-z0-9]*(-[A-Za-z0-9]+)*$/.test(m))return m+suf;return m.split(/[_\s.]+/).filter(Boolean).map(p=>p[0].toUpperCase()+p.slice(1)).join('')+suf};
const vis=a=>Array.isArray(a)&&a.some(p=>p.visible!==false&&(p.opacity==null||p.opacity>0.004));
const inInst=n=>{for(let p=n.parent;p&&p.type!=='PAGE';p=p.parent)if(p.type==='INSTANCE')return true;return false};
const is9=n=>'children' in n&&n.children.length>0&&n.children.every(c=>/^(Slice|Tile)-\d+-\d+$/.test(c.name));
const R={unwrap:0,empty:0,rename:0,ids:[]};
function plain(f){return f.type==='FRAME'&&!vis(f.fills)&&!vis(f.strokes)&&!(f.effects||[]).some(e=>e.visible)&&f.opacity===1&&f.rotation===0&&f.layoutMode==='NONE'&&!f.gridStyleId}
function unwrapPass(n,root){if(!('children' in n)||n.type==='INSTANCE'||is9(n))return;for(const c of [...n.children])unwrapPass(c,root);
 if(n===root||n.type!=='FRAME'||KEEP.test(n.name.replace(/\(Clone\)/,'')))return;
 if(n.children.length===0){if(plain(n)&&!/fill|fil$/i.test(n.name)){R.empty++;if(!ARGS.dry)n.remove()}return}
 if(n.children.length!==1||!plain(n))return;const c=n.children[0];
 if(n.clipsContent&&(c.x<-0.5||c.y<-0.5||c.x+c.width>n.width+.5||c.y+c.height>n.height+.5))return;
 const same=Math.abs(c.x)<1&&Math.abs(c.y)<1&&Math.abs(c.width-n.width)<1&&Math.abs(c.height-n.height)<1;
 const p=n.parent,i=p.children.indexOf(n);R.unwrap++;if(ARGS.dry)return;
 const nm=GENERIC.test(c.name)&&!GENERIC.test(n.name)?n.name:(c.type==='TEXT'&&/^(container|content|text_body|textbody)$/i.test(c.name)?'Label':c.name),cs=n.constraints,ax=n.x+c.x,ay=n.y+c.y;
 p.insertChild(i,c);c.x=ax;c.y=ay;if(same)try{c.constraints=cs}catch(_){}c.name=nm;n.remove()}
function renamePass(n){if(n.type==='INSTANCE'&&n.parent&&inInst(n))return;const nn=pascal(n.name);if(nn!==n.name){R.rename++;if(!ARGS.dry)n.name=nn}
 if('children' in n&&n.type!=='INSTANCE'&&!is9(n))for(const c of n.children)renamePass(c)}
for(const id of ARGS.ids){const root=await figma.getNodeByIdAsync(id);if(!root)continue;
 const pg=(()=>{let p=root;while(p.type!=='PAGE')p=p.parent;return p})();if(figma.currentPage!==pg)await figma.setCurrentPageAsync(pg);
 const before=root.findAll(()=>true).length;unwrapPass(root,root);renamePass(root);R.ids.push([root.name,before,root.findAll(()=>true).length])}
return R;
