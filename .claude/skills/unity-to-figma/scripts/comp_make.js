// comp_make.js — dựng main component (hoặc set variant) từ chỗ dùng mẫu trong JSON Unity (nối sau fig_lib.js).
// args: {
//   pageId, section, name, mode: 'replace'|'background'|'group', description, force,
//   variants: [ { prop?, value?, node, bgLayers?: [tên con], members?: [node...] } ],
//   nested:  [ { layer: 'a/b', component: id, expose: true, props?: {...} } ],   // thay layer bằng instance component có sẵn
//            [ { layers: ['a', 'b'], name, component: id, expose } ]          // gom các layer anh em thành 1 instance (component group)
//   props:   [ { name, type: 'TEXT'|'BOOLEAN'|'INSTANCE_SWAP', layer, default?, preferredSets?: [setId] } ]
//   constraints: { 'a/b': ['STRETCH', 'CENTER'] }   // ràng buộc (ngang, dọc) đặt tay cho layer — áp sau nested
// }
// layer = đường dẫn tên tính từ gốc component (như path trong JSON Unity, 'ten[k]' cho con trùng tên thứ k).
const page = await figma.getNodeByIdAsync(args.pageId);
await page.loadAsync();
const prevPage = figma.currentPage;
await figma.setCurrentPageAsync(page);
MODE = 'component';
const out = { warnings: [] };
function seg2(n, seg) {
  const m = /^(.*)\[(\d+)\]$/.exec(seg);
  const name = m ? m[1] : seg, idx = m ? +m[2] : 0;
  return ('children' in n ? n.children : []).filter(c => uName(c) === name)[idx] || null;
}
function byLayer(root, layer) { if (!layer) return root; let n = root; for (const s of layer.split('/')) { n = seg2(n, s); if (!n) return null; } return n; }
function sectionNamed(name) {
  let s = page.children.find(n => n.type === 'SECTION' && n.name === name);
  if (!s) {
    s = figma.createSection(); page.appendChild(s); s.name = name;
    const bottom = page.children.filter(n => n !== s).reduce((m, n) => Math.max(m, n.y + n.height), 0);
    s.x = 0; s.y = bottom > 0 ? bottom + 400 : 0; s.resizeWithoutConstraints(800, 600);
  }
  return s;
}
function placeInSection(s, node) {
  const right = s.children.filter(n => n !== node).reduce((m, n) => Math.max(m, n.x + n.width), 0);
  s.appendChild(node); node.x = right > 0 ? right + 160 : 120; node.y = 120;
  let w = 0, h = 0; for (const c of s.children) { w = Math.max(w, c.x + c.width); h = Math.max(h, c.y + c.height); }
  s.resizeWithoutConstraints(Math.max(400, w + 120), Math.max(300, h + 120));
}
// gỡ khung bọc: chuyển con + fill/effect/clip của F lên component c
function unwrap(c, F) {
  c.fills = F.fills; c.effects = F.effects; c.clipsContent = F.clipsContent; c.opacity = F.opacity;
  for (const k of F.children.slice()) c.appendChild(k);
  F.remove();
}

async function makeVariant(v) {
  const c = figma.createComponent();
  page.appendChild(c);
  c.name = v.prop ? `${v.prop}=${v.value}` : args.name;
  c.fills = []; c.clipsContent = false;
  const d = v.node;
  if (args.mode === 'group') {
    // gom các node anh em: khung = hộp bao các member
    const ms = v.members;
    const x0 = Math.min(...ms.map(m => m.x)), y0 = Math.min(...ms.map(m => m.y));
    const x1 = Math.max(...ms.map(m => m.x + m.w)), y1 = Math.max(...ms.map(m => m.y + m.h));
    sizeOf(c, x1 - x0, y1 - y0);
    for (const m of ms) await build(Object.assign({}, m, { an: m.an }), c, { x: x0, y: y0, th: 0 });
    return c;
  }
  const A = absOf(d);
  sizeOf(c, A.w, A.h);
  let src = d;
  if (args.mode === 'background') {
    // chỉ phần nền: graphic của chính node + các con nền được liệt kê
    const keep = new Set(v.bgLayers || []);
    src = Object.assign({}, d, { ch: (d.ch || []).filter(k => keep.has(k.n)), hid: 0, op: null });
  } else src = Object.assign({}, d, { hid: 0 });
  const leafGraphic = !(src.ch || []).length && src.g && (src.g.t === 'txt' || src.g.mode === 'sliced' || src.g.mode === 'bake');
  const F = await build(src, c, { x: A.x, y: A.y, th: 0 });
  if (F.type === 'FRAME' && !leafGraphic) unwrap(c, F);
  else { F.x = 0; F.y = 0; F.constraints = { horizontal: 'STRETCH', vertical: 'STRETCH' }; }
  return c;
}

const existing = page.findOne(n => (n.type === 'COMPONENT_SET' || n.type === 'COMPONENT') && n.name === args.name && (n.parent.type === 'SECTION' || n.parent.type === 'PAGE'));
// gắn instance lồng + constraints vào 1 variant mới dựng (dùng chung cho dựng mới và --grow)
async function finishVariant(c) {
  for (const ns of args.nested || []) {
    const olds = (ns.layers || [ns.layer]).map(l => byLayer(c, l)).filter(Boolean);
    if (!olds.length || (ns.layers && olds.length !== ns.layers.length)) { out.warnings.push(c.name + ': không thấy layer ' + (ns.layers || [ns.layer]).join('+')); continue; }
    const old = olds[0];
    const pv = ns.perVariant && ns.perVariant[c.name];
    const main = await figma.getNodeByIdAsync((pv && pv.component) || ns.component);
    const inst = main.createInstance();
    const parent = old.parent, idx = Math.min(...olds.map(o => parent.children.indexOf(o)));
    parent.insertChild(idx, inst);
    inst.name = ns.layers ? (ns.name || old.name) : old.name;
    const x0 = Math.min(...olds.map(o => o.x)), y0 = Math.min(...olds.map(o => o.y));
    const x1 = Math.max(...olds.map(o => o.x + o.width)), y1 = Math.max(...olds.map(o => o.y + o.height));
    if (!ns.layers && Math.abs(old.rotation || 0) > 1e-3) { inst.resize(Math.max(0.01, old.width), Math.max(0.01, old.height)); inst.relativeTransform = old.relativeTransform; }
    else if (ns.fit === 'scale') {
      inst.rescale(Math.max(0.01, (y1 - y0) / inst.height));
      if (Math.abs(inst.width - (x1 - x0)) > 0.5) inst.resize(Math.max(0.01, x1 - x0), inst.height);
      inst.x = x0; inst.y = y0;
    }
    else { inst.resize(Math.max(0.01, x1 - x0), Math.max(0.01, y1 - y0)); inst.x = x0; inst.y = y0; }
    inst.visible = old.visible;
    try { inst.constraints = old.constraints; } catch (e) {}
    if (ns.props) { try { inst.setProperties(ns.props); } catch (e) { out.warnings.push('props ' + ns.layer + ': ' + e.message); } }
    const txt = pv && pv.text != null ? pv.text : ns.text;
    if (txt != null) { const k = Object.keys(inst.componentProperties).find(x => x.startsWith('Text#')); if (k) inst.setProperties({ [k]: txt.length ? txt : ' ' }); }
    if (!ns.layers && old.type === 'TEXT') {
      const t = inst.findOne(n => n.type === 'TEXT');
      if (t) {
        try {
          for (const fn of t.getRangeAllFontNames(0, t.characters.length)) await figma.loadFontAsync(fn);
          if (old.fontSize !== figma.mixed) t.fontSize = old.fontSize;
          if (old.fills !== figma.mixed) t.fills = old.fills;
          t.strokes = old.strokes; if (old.strokes.length) { t.strokeWeight = old.strokeWeight; t.strokeAlign = old.strokeAlign; t.strokeJoin = old.strokeJoin; }
          t.effects = old.effects;
          t.textAlignHorizontal = old.textAlignHorizontal; t.textAlignVertical = old.textAlignVertical;
          if (old.lineHeight !== figma.mixed) t.lineHeight = old.lineHeight;
          if (old.letterSpacing !== figma.mixed) t.letterSpacing = old.letterSpacing;
        } catch (e) { out.warnings.push('kiểu chữ ' + ns.layer + ': ' + e.message); }
      }
    }
    for (const o of olds) o.remove();
    if (ns.expose) { try { inst.isExposedInstance = true; } catch (e) { out.warnings.push('expose ' + ns.layer + ': ' + e.message); } }
  }
  for (const [layer, hv] of Object.entries(args.constraints || {})) {
    const L = byLayer(c, layer);
    if (!L) { out.warnings.push(c.name + ': constraints không thấy ' + layer); continue; }
    try { L.constraints = { horizontal: hv[0], vertical: hv[1] }; } catch (e) { out.warnings.push('constraints ' + layer + ': ' + e.message); }
  }
}
function gridVariants(node) {
  let x = 40, y = 40, rowH = 0;
  for (const v of node.children) { if (x + v.width > 2600 && x > 40) { x = 40; y += rowH + 80; rowH = 0; } v.x = x; v.y = y; x += v.width + 80; rowH = Math.max(rowH, v.height); }
  let w = 0, h = 0; for (const v of node.children) { w = Math.max(w, v.x + v.width); h = Math.max(h, v.y + v.height); }
  node.resizeWithoutConstraints(w + 40, h + 40);
}
// --grow: main đã có → chỉ DỰNG THÊM variant còn thiếu, giữ nguyên id main / variant cũ (instance đang dùng không bị mồ côi như --force).
// Main lẻ (chưa có variant) thành set: nó nhận tên variant ĐẦU TIÊN của spec (spec phải để mẫu cũ ở đầu).
if (existing && !args.force && args.grow && args.variants[0].prop) {
  const nameOf = (v) => `${v.prop}=${v.value}`;
  const have = new Set(existing.type === 'COMPONENT_SET' ? existing.children.map(c => c.name) : [nameOf(args.variants[0])]);
  const add = [];
  for (const v of args.variants) if (!have.has(nameOf(v))) { const c = await makeVariant(v); await finishVariant(c); add.push(c); }
  let node = existing;
  if (add.length) {
    if (existing.type === 'COMPONENT_SET') { for (const c of add) existing.appendChild(c); }
    else {
      const parent = existing.parent, idx = parent.children.indexOf(existing), desc = existing.description;
      existing.name = nameOf(args.variants[0]);
      node = figma.combineAsVariants([existing, ...add], parent, idx);
      node.name = args.name; if (desc) node.description = desc;
    }
    gridVariants(node);
    // property đã có trên set → nối layer của variant mới vào đúng key
    const defs = node.componentPropertyDefinitions || {};
    for (const p of args.props || []) {
      const key = Object.keys(defs).find(k => k === p.name || k.startsWith(p.name + '#')); if (!key) continue;
      for (const v of add) {
        const L = byLayer(v, p.layer); if (!L) continue;
        const field = p.type === 'TEXT' ? 'characters' : p.type === 'BOOLEAN' ? 'visible' : 'mainComponent';
        const target = p.type === 'TEXT' && L.type !== 'TEXT' ? L.findOne(n => n.type === 'TEXT') : L;
        try { target.componentPropertyReferences = Object.assign({}, target.componentPropertyReferences || {}, { [field]: key }); } catch (e) { out.warnings.push('bind ' + p.name + ': ' + e.message); }
      }
    }
  }
  if (args.description) node.description = args.description;
  out.id = node.id; out.reused = !add.length; out.grown = add.map(c => c.name);
}
else if (existing && !args.force) { out.id = existing.id; out.reused = true; }
else {
  if (existing) existing.remove();
  const comps = [];
  for (const v of args.variants) comps.push(await makeVariant(v));
  // instance lồng (Text, Btn-Close, Icon-*…) thay cho layer phẳng
  for (const c of comps) {
    for (const ns of args.nested || []) {
      const olds = (ns.layers || [ns.layer]).map(l => byLayer(c, l)).filter(Boolean);
      if (!olds.length || (ns.layers && olds.length !== ns.layers.length)) { out.warnings.push(c.name + ': không thấy layer ' + (ns.layers || [ns.layer]).join('+')); continue; }
      const old = olds[0];
      const pv = ns.perVariant && ns.perVariant[c.name];
      const main = await figma.getNodeByIdAsync((pv && pv.component) || ns.component);
      const inst = main.createInstance();
      const parent = old.parent, idx = Math.min(...olds.map(o => parent.children.indexOf(o)));
      parent.insertChild(idx, inst);
      inst.name = ns.layers ? (ns.name || old.name) : old.name;
      const x0 = Math.min(...olds.map(o => o.x)), y0 = Math.min(...olds.map(o => o.y));
      const x1 = Math.max(...olds.map(o => o.x + o.width)), y1 = Math.max(...olds.map(o => o.y + o.height));
      if (!ns.layers && Math.abs(old.rotation || 0) > 1e-3) { inst.resize(Math.max(0.01, old.width), Math.max(0.01, old.height)); inst.relativeTransform = old.relativeTransform; }
      else if (ns.fit === 'scale') {
        // phóng đều theo cao (giữ tỉ lệ main con: 9-slice / ảnh FIT không méo), rồi chỉnh rộng nếu lệch
        inst.rescale(Math.max(0.01, (y1 - y0) / inst.height));
        if (Math.abs(inst.width - (x1 - x0)) > 0.5) inst.resize(Math.max(0.01, x1 - x0), inst.height);
        inst.x = x0; inst.y = y0;
      }
      else { inst.resize(Math.max(0.01, x1 - x0), Math.max(0.01, y1 - y0)); inst.x = x0; inst.y = y0; }
      inst.visible = old.visible;
      try { inst.constraints = old.constraints; } catch (e) {}
      if (ns.props) { try { inst.setProperties(ns.props); } catch (e) { out.warnings.push('props ' + ns.layer + ': ' + e.message); } }
      const txt = pv && pv.text != null ? pv.text : ns.text;
      if (txt != null) { const k = Object.keys(inst.componentProperties).find(x => x.startsWith('Text#')); if (k) inst.setProperties({ [k]: txt.length ? txt : ' ' }); }
      // layer cũ là chữ → chép kiểu chữ (cỡ, màu, căn, viền, hiệu ứng, line-height) sang chữ trong instance Text
      if (!ns.layers && old.type === 'TEXT') {
        const t = inst.findOne(n => n.type === 'TEXT');
        if (t) {
          try {
            for (const fn of t.getRangeAllFontNames(0, t.characters.length)) await figma.loadFontAsync(fn);
            if (old.fontSize !== figma.mixed) t.fontSize = old.fontSize;
            if (old.fills !== figma.mixed) t.fills = old.fills;
            t.strokes = old.strokes; if (old.strokes.length) { t.strokeWeight = old.strokeWeight; t.strokeAlign = old.strokeAlign; t.strokeJoin = old.strokeJoin; }
            t.effects = old.effects;
            t.textAlignHorizontal = old.textAlignHorizontal; t.textAlignVertical = old.textAlignVertical;
            if (old.lineHeight !== figma.mixed) t.lineHeight = old.lineHeight;
            if (old.letterSpacing !== figma.mixed) t.letterSpacing = old.letterSpacing;
          } catch (e) { out.warnings.push('kiểu chữ ' + ns.layer + ': ' + e.message); }
        }
      }
      for (const o of olds) o.remove();
      if (ns.expose) { try { inst.isExposedInstance = true; } catch (e) { out.warnings.push('expose ' + ns.layer + ': ' + e.message); } }
    }
  }
  for (const c of comps) for (const [layer, hv] of Object.entries(args.constraints || {})) {
    const L = byLayer(c, layer);
    if (!L) { out.warnings.push(c.name + ': constraints không thấy ' + layer); continue; }
    try { L.constraints = { horizontal: hv[0], vertical: hv[1] }; } catch (e) { out.warnings.push('constraints ' + layer + ': ' + e.message); }
  }
  let node = comps[0];
  if (comps.length > 1 || args.variants[0].prop) {
    node = figma.combineAsVariants(comps, page);
    node.name = args.name;
    let x = 40, y = 40, rowH = 0;
    for (const v of node.children) { if (x + v.width > 2600 && x > 40) { x = 40; y += rowH + 80; rowH = 0; } v.x = x; v.y = y; x += v.width + 80; rowH = Math.max(rowH, v.height); }
    let w = 0, h = 0; for (const v of node.children) { w = Math.max(w, v.x + v.width); h = Math.max(h, v.y + v.height); }
    node.resizeWithoutConstraints(w + 40, h + 40);
  }
  // property: TEXT / BOOLEAN / INSTANCE_SWAP gắn vào layer trong MỌI variant
  out.props = {};
  const variantsOf = node.type === 'COMPONENT_SET' ? node.children : [node];
  for (const p of args.props || []) {
    let def = p.default;
    if (p.type === 'TEXT' && def == null) def = '';
    if (p.type === 'BOOLEAN' && def == null) def = true;
    let opts;
    if (p.type === 'INSTANCE_SWAP') {
      const pref = [];
      for (const sid of p.preferredSets || []) { const sn = await figma.getNodeByIdAsync(sid); if (sn) pref.push({ type: sn.type === 'COMPONENT_SET' ? 'COMPONENT_SET' : 'COMPONENT', key: sn.key }); }
      opts = pref.length ? { preferredValues: pref } : undefined;
    }
    const key = node.addComponentProperty(p.name, p.type, def, opts);
    out.props[p.name] = key;
    for (const v of variantsOf) {
      const L = byLayer(v, p.layer);
      if (!L) { out.warnings.push(v.name + ': prop ' + p.name + ' không thấy ' + p.layer); continue; }
      const field = p.type === 'TEXT' ? 'characters' : p.type === 'BOOLEAN' ? 'visible' : 'mainComponent';
      const target = p.type === 'TEXT' && L.type !== 'TEXT' ? L.findOne(n => n.type === 'TEXT') : L;
      try { target.componentPropertyReferences = Object.assign({}, target.componentPropertyReferences || {}, { [field]: key }); }
      catch (e) { out.warnings.push('bind ' + p.name + ': ' + e.message); }
    }
  }
  if (args.description) node.description = args.description;
  placeInSection(sectionNamed(args.section), node);
  out.id = node.id;
}
const n = await figma.getNodeByIdAsync(out.id);
out.type = n.type;
out.variants = {};
if (n.type === 'COMPONENT_SET') for (const v of n.children) out.variants[v.name] = v.id;
out.propsAll = {};
for (const [k, d] of Object.entries(n.componentPropertyDefinitions || {})) out.propsAll[k] = d.type;
if (prevPage && prevPage.id !== page.id) await figma.setCurrentPageAsync(prevPage);
return out;
