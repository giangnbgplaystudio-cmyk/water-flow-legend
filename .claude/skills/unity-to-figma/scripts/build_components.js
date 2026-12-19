// build_components.js — dựng main component trên page "UI Components" (nối sau fig_lib.js).
// args: { pageId, sets: [ { name, kind: 'text'|'plate'|'button', prop?, section, variants: [{ value, json, ... }], ref? } ], force: [names] }
// kind text  : mỗi variant = COMPONENT chứa 1 TEXT "text" (hộp cố định, constraints STRETCH); set có TEXT property "Text".
// kind plate : mỗi variant = nội dung btn_container của prefab nút màu (shadow, nền 9-slice, glow) — đúng 1:1 prefab Unity.
// kind button: COMPONENT dựng từ 1 chỗ dùng mẫu: btn_container → [plate (instance Btn-Plate, exposed), face, label (instance Text, exposed)].
const page = await figma.getNodeByIdAsync(args.pageId);
await page.loadAsync();
// combineAsVariants cần đứng ở page chứa component; đổi page ảnh hưởng mọi phiên → nhớ page cũ, cuối script trả lại
const prevPage = figma.currentPage;
await figma.setCurrentPageAsync(page);
MODE = 'component';
const result = {};
const force = new Set(args.force || []);
const GAP = 80;

function findTop(name) { return page.findOne(n => (n.type === 'COMPONENT_SET' || n.type === 'COMPONENT') && n.name === name && (n.parent.type === 'SECTION' || n.parent.type === 'PAGE')); }
function sectionNamed(name) {
  let s = page.children.find(n => n.type === 'SECTION' && n.name === name);
  if (!s) {
    s = figma.createSection(); page.appendChild(s); s.name = name;
    const bottom = page.children.filter(n => n !== s).reduce((m, n) => Math.max(m, n.y + n.height), 0);
    s.x = 0; s.y = bottom > 0 ? bottom + 400 : 0;
    s.resizeWithoutConstraints(800, 600);
  }
  return s;
}
function fitSection(s) {
  let w = 0, h = 0;
  for (const c of s.children) { w = Math.max(w, c.x + c.width); h = Math.max(h, c.y + c.height); }
  s.resizeWithoutConstraints(Math.max(400, w + 120), Math.max(300, h + 120));
}
function describe(node) {
  const d = { id: node.id, type: node.type, variants: {}, props: {} };
  if (node.type === 'COMPONENT_SET') {
    for (const v of node.children) d.variants[v.name] = v.id;
    for (const [k, def] of Object.entries(node.componentPropertyDefinitions)) d.props[k] = def.type;
  } else for (const [k, def] of Object.entries(node.componentPropertyDefinitions || {})) d.props[k] = def.type;
  return d;
}
function placeInSection(s, node) {
  const right = s.children.filter(n => n !== node).reduce((m, n) => Math.max(m, n.x + n.width), 0);
  s.appendChild(node);
  node.x = right > 0 ? right + 160 : 120; node.y = 120;
  fitSection(s);
}
function gridVariants(set) {
  let x = 40, y = 40, rowH = 0;
  const maxW = 2400;
  for (const v of set.children) {
    if (x + v.width > maxW && x > 40) { x = 40; y += rowH + GAP; rowH = 0; }
    v.x = x; v.y = y; x += v.width + GAP; rowH = Math.max(rowH, v.height);
  }
  let w = 0, h = 0;
  for (const v of set.children) { w = Math.max(w, v.x + v.width); h = Math.max(h, v.y + v.height); }
  set.resizeWithoutConstraints(w + 40, h + 40);
}

async function buildText(c, d) {
  const A = absOf(d);
  sizeOf(c, A.w, A.h); c.fills = []; c.clipsContent = false;
  const t = makeText(c, 'text', d.g, A, { x: A.x, y: A.y, th: 0 }, { x: 0, y: 0 });
  t.constraints = { horizontal: 'STRETCH', vertical: 'STRETCH' };
}
async function buildPlate(c, root) {
  const bc = (root.ch || []).find(n => n.n === 'btn_container');
  if (!bc) throw new Error('plate: không có btn_container trong ' + root.n);
  const B = absOf(bc);
  sizeOf(c, B.w, B.h); c.fills = []; c.clipsContent = false;
  for (const k of bc.ch || []) await build(k, c, { x: B.x, y: B.y, th: 0 });
}
const PLATE_PARTS = ['btn_shadow', 'btn', 'container', 'glow_press', 'glow_hover'];
async function buildButton(c, occ, ref) {
  const A = absOf(occ);
  sizeOf(c, A.w, A.h); c.fills = []; c.clipsContent = false;
  const bc = occ.ch.find(n => n.n === 'btn_container');
  const B = absOf(bc);
  const bcF = figma.createFrame(); c.appendChild(bcF);
  bcF.name = 'btn_container'; bcF.fills = []; bcF.clipsContent = false;
  sizeOf(bcF, B.w, B.h); place(bcF, B, { x: A.x, y: A.y, th: 0 }); setCons(bcF, bc.an);
  const plateMain = await figma.getNodeByIdAsync(ref.plate);
  const plate = plateMain.createInstance(); bcF.appendChild(plate);
  plate.name = 'plate'; plate.resize(B.w, B.h); plate.x = 0; plate.y = 0;
  plate.constraints = { horizontal: 'STRETCH', vertical: 'STRETCH' };
  let label = null;
  for (const k of bc.ch || []) {
    if (PLATE_PARTS.includes(k.n)) continue;
    if (k.pf && /text_template|text_body|text_title|text_head|text_button/.test(k.pf)) {
      const tm = await figma.getNodeByIdAsync(ref.text);
      const li = tm.createInstance(); bcF.appendChild(li);
      const K = absOf(k);
      li.name = k.n; li.resize(K.w, K.h); place(li, K, B); setCons(li, k.an);
      const tk = Object.keys(li.componentProperties).find(x => x.startsWith('Text#'));
      if (tk) li.setProperties({ [tk]: ref.defaultLabel || 'Button' });
      label = li;
    } else await build(k, bcF, B);
  }
  try { plate.isExposedInstance = true; } catch (e) { warnings.push('expose plate: ' + e.message); }
  if (label) { try { label.isExposedInstance = true; } catch (e) { warnings.push('expose label: ' + e.message); } }
}

for (const spec of args.sets) {
  const existing = findTop(spec.name);
  if (existing && !force.has(spec.name)) { result[spec.name] = Object.assign(describe(existing), { reused: true }); continue; }
  if (existing) existing.remove();
  const comps = [];
  for (const v of spec.variants) {
    const c = figma.createComponent();
    page.appendChild(c);
    c.name = spec.prop ? `${spec.prop}=${v.value}` : spec.name;
    if (spec.kind === 'text') await buildText(c, v.json);
    else if (spec.kind === 'plate') await buildPlate(c, v.json);
    else if (spec.kind === 'button') await buildButton(c, v.json, spec.ref);
    if (v.description) c.description = v.description;
    comps.push(c);
  }
  let node = comps[0];
  if (spec.prop) {
    node = figma.combineAsVariants(comps, page);
    node.name = spec.name;
    gridVariants(node);
    if (spec.kind === 'text') {
      const key = node.addComponentProperty('Text', 'TEXT', spec.defaultText || 'New Text');
      for (const v of node.children) { const t = v.findOne(n => n.type === 'TEXT'); if (t) t.componentPropertyReferences = { characters: key }; }
    }
  }
  if (spec.description) node.description = spec.description;
  placeInSection(sectionNamed(spec.section), node);
  result[spec.name] = describe(node);
}
if (prevPage && prevPage.id !== page.id) await figma.setCurrentPageAsync(prevPage);
return { result, stats, warnings: warnings.slice(0, 30) };
