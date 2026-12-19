// comp_swap.js — đổi chỗ dùng trong 1 frame màn thành instance component (nối sau fig_lib.js). Mỗi màn 1 lệnh gộp.
// args: { frameId?, pageId?, frameName, tol, items: [ {
//   mode: 'replace'|'background'|'group', path: [...], members?: [tên anh em], bgLayers?: [tên con nền],
//   comp: id, rect: [x, y, w, h] (so với cha, px), props?: { key: value }, nested?: [{ layer, props?, text? }],
//   text?: [{ layer, text?, fontSize?, g? }], vis?: [{ layer, visible }], check?: [{ layer, rect: [x,y,w,h] tính từ góc frame }],
//   scale?: k (rescale trước khi đặt khung), insertIndex?: n (mode background)
// } ] }
// nested[i] = { layer, variant?: {Prop: giá trị}, props?: {...}, text? } — variant đặt trước, rồi props, rồi chữ (Text#).
// mode background: lớp ảnh của chính node (`#bg`, fills) chỉ bị gỡ khi bgLayers có '@self'.
// An toàn: bản phẳng chỉ bị xoá SAU khi instance qua kiểm vị trí (lệch ≤ tol px); không qua thì gỡ instance, giữ nguyên.
const frame = await frameOf(args);
if (!frame) throw new Error('không thấy frame ' + (args.frameId || args.frameName));
const TOL = args.tol || 4;
const FX = frame.absoluteTransform[0][2], FY = frame.absoluteTransform[1][2];
const res = { swapped: [], reverted: [], missing: [], skipped: [], failed: [], warn: [] };
const seg2 = nodeSeg;   // fig_lib: name[k] theo JSON, hiểu pluginData 'i' khi anh em cùng tên bị bỏ lúc dựng
const byPath = (root, segs) => { let n = root; for (const s of segs) { n = seg2(n, s); if (!n) return null; } return n; };
const byLayer = (root, layer) => layer ? byPath(root, layer.split('/')) : root;
const insideInstance = (n) => { for (let a = n.parent; a && a !== frame; a = a.parent) if (a.type === 'INSTANCE') return true; return false; };
function textOv(t, o) {
  if (o.fontSize) t.fontSize = o.fontSize;
  if (o.lh) t.lineHeight = { unit: 'PIXELS', value: o.lh };   // khoảng dòng thật (chữ nhiều dòng)
  if (!o.g) return;
  const g = o.g;
  t.fills = textFills(g);
  const al = g.al || 'MiddleCenter';
  t.textAlignHorizontal = /Left/.test(al) ? 'LEFT' : /Right/.test(al) ? 'RIGHT' : 'CENTER';
  t.textAlignVertical = /^Upper/.test(al) ? 'TOP' : /^Lower/.test(al) ? 'BOTTOM' : 'CENTER';
  textStrokeFx(t, g);
}
// setProperties an toàn: chỉ đặt giá trị khác hiện tại; INSTANCE_SWAP làm Figma đổi tên instance con thành tên set → trả lại tên cũ
function setPropsKeepNames(node, props) {
  const cp = node.componentProperties, diff = {};
  for (const [k, v] of Object.entries(props || {})) if (!cp[k] || cp[k].value !== v) diff[k] = v;
  if (!Object.keys(diff).length) return;
  const names = new Map();
  for (const n of node.findAll(x => x.type === 'INSTANCE')) names.set(n.id, n.name);
  node.setProperties(diff);
  for (const n of node.findAll(x => x.type === 'INSTANCE')) { const o = names.get(n.id); if (o && n.name !== o) n.name = o; }
}
const mains = new Map();
for (const it of args.items) {
  const key = it.path.join('/');
  let inst = null;
  try {
    const old = byPath(frame, it.path);
    if (!old) { res.missing.push(key); continue; }
    // --reapply: chỗ dùng ĐÃ là instance của chính component này → áp lại override chữ (cỡ, màu, khoảng dòng…) theo Unity, không thay node
    if (args.reapply && it.mode === 'replace' && old.type === 'INSTANCE' && !insideInstance(old)) {
      const mc = await old.getMainComponentAsync();
      const target = await figma.getNodeByIdAsync(it.comp);
      const setOf = (n) => n && n.parent && n.parent.type === 'COMPONENT_SET' ? n.parent.id : n && n.id;
      if (mc && setOf(mc) === setOf(target)) {
        for (const o of it.text || []) {
          const L = byLayer(old, o.layer); if (!L) continue;
          const t = L.type === 'TEXT' ? L : L.findOne(n => n.type === 'TEXT'); if (!t) continue;
          try { textOv(t, o); if (o.raw) richFills(t, o.raw, o.scale); } catch (e) { res.warn.push(key + ': ' + e.message); }
        }
        res.reapplied = (res.reapplied || 0) + 1;
      }
      res.skipped.push(key); continue;
    }
    if (insideInstance(old) || (it.mode === 'replace' && old.type === 'INSTANCE')) { res.skipped.push(key); continue; }
    let main = mains.get(it.comp);
    if (!main) { main = await figma.getNodeByIdAsync(it.comp); mains.set(it.comp, main); }
    // chạy lại không nhân đôi: background → khung đã có instance cùng tên; group → node đã là instance của chính component này
    const setOrMain = main.parent && main.parent.type === 'COMPONENT_SET' ? main.parent : main;
    if (it.mode === 'background' && old.children.some(c => c.type === 'INSTANCE' && uName(c) === (it.instName || setOrMain.name))) { res.skipped.push(key); continue; }
    if (it.mode === 'group' && old.type === 'INSTANCE') {
      const mc = await old.getMainComponentAsync();
      if (mc && (mc.id === main.id || (mc.parent && mc.parent.id === setOrMain.id))) { res.skipped.push(key); continue; }
    }
    inst = main.createInstance();
    let parent, idx, members = [];
    if (it.mode === 'background') { parent = old; idx = Math.min(it.insertIndex || 0, old.children.length); }
    else if (it.mode === 'group') {
      parent = old.parent;
      members = it.members.map(nm => seg2(parent, nm)).filter(Boolean);
      idx = Math.min(...members.map(m => parent.children.indexOf(m)));
    } else { parent = old.parent; idx = parent.children.indexOf(old); }
    parent.insertChild(idx, inst);
    inst.name = it.mode === 'background' ? (it.instName || (main.parent.type === 'COMPONENT_SET' ? main.parent.name : main.name)) : (it.mode === 'group' ? (it.instName || old.name) : old.name);
    // instance thay chỗ node cũ: mang theo tên Unity ('u', lệnh names) + số theo JSON ('i') để tra đường dẫn / đặt tên lần sau vẫn đúng
    if (it.mode !== 'background') for (const k of ['u', 'i']) { const v = old.getPluginData(k); if (v) inst.setPluginData(k, v); }
    if (it.scale && Math.abs(it.scale - 1) > 1e-3) inst.rescale(it.scale);
    inst.resize(Math.max(0.01, it.rect[2]), Math.max(0.01, it.rect[3]));
    inst.x = it.rect[0]; inst.y = it.rect[1];
    if (it.rot) {
      const th = it.rot.th * Math.PI / 180, c = Math.cos(th), s = Math.sin(th), w = it.rect[2], h = it.rect[3];
      inst.relativeTransform = [[c, s, it.rot.cx - w / 2 * c - h / 2 * s], [-s, c, it.rot.cy + w / 2 * s - h / 2 * c]];
    }
    if (it.mode === 'replace') { inst.visible = old.visible; inst.opacity = old.opacity; }
    if (it.props && Object.keys(it.props).length) setPropsKeepNames(inst, it.props);
    for (const np of it.nested || []) {
      const ni = byLayer(inst, np.layer);
      if (!ni || ni.type !== 'INSTANCE') { if (np.props || np.variant) res.warn.push(key + ': không thấy instance con ' + np.layer); continue; }
      try {
        if (np.variant) {
          // chỉ đặt giá trị variant CÓ THẬT trong set (giá trị lạ → cảnh báo, không ném lỗi làm mất cả props phía sau)
          const vv = {}; const cp = ni.componentProperties;
          const mc = await ni.getMainComponentAsync();
          const groups = mc && mc.parent && mc.parent.type === 'COMPONENT_SET' ? mc.parent.variantGroupProperties : {};
          for (const [k, v] of Object.entries(np.variant)) {
            if (!cp[k] || cp[k].type !== 'VARIANT' || cp[k].value === v) continue;
            if (groups[k] && groups[k].values.includes(String(v))) vv[k] = String(v);
            else res.warn.push(key + ' ' + np.layer + ': không có variant ' + k + '=' + v);
          }
          if (Object.keys(vv).length) ni.setProperties(vv);
        }
        if (np.props && Object.keys(np.props).length) setPropsKeepNames(ni, np.props);
        if (np.text != null) { const k = Object.keys(ni.componentProperties).find(x => x.startsWith('Text#')); const s = /</.test(np.text) ? stripTags(np.text) : np.text; if (k) ni.setProperties({ [k]: s.length ? s : ' ' }); }
      } catch (e) { res.warn.push(key + ' ' + np.layer + ': ' + String(e.message || e)); }
    }
    for (const v of it.vis || []) { const L = byLayer(inst, v.layer); if (L && L.visible !== v.visible) L.visible = v.visible; }
    // ảnh lúc chạy khác fill của variant (sprite đổi / tô màu lúc chạy): đổi imageHash (+ opacity theo alpha màu tô), giữ crop 9-slice
    for (const im of it.img || []) {
      const L = byLayer(inst, im.layer); if (!L || L.type === 'INSTANCE') continue;
      const targets = [];
      const first = (n) => ('fills' in n && Array.isArray(n.fills) && n.fills.length) ? n.fills[0] : null;
      const bgc = 'children' in L ? L.children.find(c => uName(c) === '#bg') : null;
      if (first(L) && first(L).type === 'IMAGE') targets.push(L);
      else if (bgc && bgc.type !== 'FRAME' && first(bgc)) targets.push(bgc);
      else if ('children' in L && L.children.length) { const bg = bgc || L; for (const c of bg.children || []) if (/^slice_/.test(uName(c)) && first(c)) targets.push(c); }
      // lớp main tô ĐẶC (prefab chưa có sprite — game gán lúc chạy, vd bóng icon trên card) → thay bằng ảnh runtime
      if (!targets.length && first(L) && first(L).type === 'SOLID') targets.push(L);
      if (!targets.length) continue;
      const cur = first(targets[0]); if (!cur) continue;
      const a = im.c ? alp(im.c) : (cur.opacity ?? 1);
      if (cur.type === 'SOLID') {
        if (/^slice_/.test(uName(targets[0])) || im.sl) continue;   // 9-slice: thay ảnh vào lớp tô đặc sẽ kéo méo góc → bỏ
        for (const t of targets) t.fills = [im.pa ? { type: 'IMAGE', imageHash: im.sha, scaleMode: 'FIT', opacity: a }
          : { type: 'IMAGE', imageHash: im.sha, scaleMode: 'CROP', imageTransform: [[1, 0, 0], [0, 1, 0]], opacity: a }];
        res.imgOv = (res.imgOv || 0) + 1; res.imgSolid = (res.imgSolid || 0) + 1;
        continue;
      }
      if (cur.type !== 'IMAGE') continue;
      if (cur.imageHash === im.sha && Math.abs((cur.opacity ?? 1) - a) < 0.01) continue;
      for (const t of targets) t.fills = t.fills.map(f => f.type === 'IMAGE' && f.imageHash === cur.imageHash ? Object.assign({}, f, { imageHash: im.sha, opacity: a }) : f);
      res.imgOv = (res.imgOv || 0) + 1;
    }
    for (const o of it.text || []) {
      const L = byLayer(inst, o.layer); if (!L) continue;
      const t = L.type === 'TEXT' ? L : L.findOne(n => n.type === 'TEXT'); if (!t) continue;
      if (o.text != null && L.type === 'TEXT' && !(t.componentPropertyReferences && t.componentPropertyReferences.characters)) { const s = /</.test(o.text) ? stripTags(o.text) : o.text; t.characters = s.length ? s : ' '; }
      textOv(t, o);
      if (o.raw) richFills(t, o.raw, o.scale);
    }
    // kiểm ĐỦ trước khi bỏ bản phẳng: vị trí + cỡ lớp con, cỡ instance, chữ, icon (INSTANCE_SWAP), ẩn/hiện.
    // Lệch mục nào → gỡ instance, GIỮ bản gốc, ghi lý do (reverted[].why).
    let worst = 0, worstLayer = null;
    for (const c of it.check || []) {
      const L = byLayer(inst, c.layer); if (!L || !L.visible) continue;
      const b = L.absoluteBoundingBox; if (!b) continue;
      const d = Math.max(Math.abs(b.x - FX - c.rect[0]), Math.abs(b.y - FY - c.rect[1]), Math.abs(b.width - c.rect[2]), Math.abs(b.height - c.rect[3]));
      if (d > worst) { worst = d; worstLayer = c.layer; }
    }
    const why = [];
    const tolI = it.tol || TOL;   // dung sai riêng của chỗ dùng (spec occurrence tol) nếu có
    if (worst > tolI) why.push(`lớp ${worstLayer} lệch ${Math.round(worst * 10) / 10} px`);
    if (Math.abs(inst.width - it.rect[2]) > tolI || Math.abs(inst.height - it.rect[3]) > tolI)
      why.push(`cỡ ${inst.width.toFixed(1)}×${inst.height.toFixed(1)} ≠ ${(+it.rect[2]).toFixed(1)}×${(+it.rect[3]).toFixed(1)}`);
    const nrm = (s) => String(s == null ? '' : s).replace(/<[^>]+>/g, '').replace(/\s+/g, ' ').trim();
    const textOf = (L) => { if (!L) return null; const t = L.type === 'TEXT' ? L : ('findOne' in L ? L.findOne(n => n.type === 'TEXT') : null); return t ? t.characters : null; };
    const wantText = [...(it.nested || []).filter(n => n.text != null), ...(it.text || []).filter(o => o.text != null)];
    for (const o of wantText) {
      const got = textOf(byLayer(inst, o.layer));
      if (got != null && nrm(got) !== nrm(o.text)) why.push(`chữ ${o.layer}: "${nrm(got).slice(0, 24)}" ≠ "${nrm(o.text).slice(0, 24)}"`);
    }
    const cps = inst.componentProperties;
    for (const [k, v] of Object.entries(it.props || {})) {
      if (!cps[k] || cps[k].type !== 'INSTANCE_SWAP') continue;
      for (const n of inst.findAll(x => x.type === 'INSTANCE' && x.componentPropertyReferences && x.componentPropertyReferences.mainComponent === k)) {
        const mc = await n.getMainComponentAsync();
        if (!mc || mc.id !== v) { why.push(`icon ${k.split('#')[0]}: ${mc ? mc.name : 'không có'} ≠ ${v}`); break; }
      }
    }
    for (const v of it.vis || []) { const L = byLayer(inst, v.layer); if (L && L.visible !== v.visible) why.push(`ẩn/hiện ${v.layer}`); }
    if (why.length) { inst.remove(); res.reverted.push({ path: key, worst: Math.round(worst * 10) / 10, layer: worstLayer, why: why.slice(0, 4) }); continue; }
    // qua kiểm → bỏ bản phẳng
    if (it.mode === 'replace') old.remove();
    else if (it.mode === 'group') for (const m of members) m.remove();
    else {
      const bgl = it.bgLayers || [];
      for (const nm of bgl) { const L = nm === '@self' ? null : seg2(old, nm); if (L && L !== inst) L.remove(); }
      if (bgl.includes('@self')) { old.fills = []; for (const L of old.children.filter(c => /#bg$/.test(uName(c)))) L.remove(); }
    }
    res.swapped.push({ path: key, id: inst.id, worst: Math.round(worst * 10) / 10 });
  } catch (e) { try { if (inst && !inst.removed) inst.remove(); } catch (e2) {} res.failed.push({ path: key, error: String(e.message || e) }); }
}
return res;
