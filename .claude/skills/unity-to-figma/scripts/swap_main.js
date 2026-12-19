// swap_main.js — đổi layer phẳng trong 1 frame màn thành instance của main component (nối sau fig_lib.js).
// args: { frameName, items: [ { path: ['a','b[1]',...], comp, plate?: {Color}, label?: {style, text, fontSize, fill}, labelKey } ] }
// Giữ nguyên: tên layer, vị trí, kích thước, thứ tự, ẩn/hiện, opacity. Mỗi màn 1 lệnh eval (gộp mọi chỗ đổi).
const frame = await frameOf(args);
if (!frame) throw new Error('không thấy frame ' + (args.frameId || args.frameName));
const res = { swapped: [], missing: [], failed: [], inside: 0 };
const insideInstance = (n) => { for (let a = n.parent; a && a !== frame; a = a.parent) if (a.type === 'INSTANCE') return true; return false; };
function textOverrides(t, L, keepStroke) {
  const g = L.g;
  if (L.fontSize) t.fontSize = L.fontSize;
  t.fills = textFills(g);
  const al = g.al || 'MiddleCenter';
  t.textAlignHorizontal = /Left/.test(al) ? 'LEFT' : /Right/.test(al) ? 'RIGHT' : 'CENTER';
  t.textAlignVertical = /^Upper/.test(al) ? 'TOP' : /^Lower/.test(al) ? 'BOTTOM' : 'CENTER';
  if (keepStroke) return;
  textStrokeFx(t, g);
}
const FX = frame.absoluteTransform[0][2], FY = frame.absoluteTransform[1][2];
const byPath = nodeAt;   // fig_lib: name[k] theo JSON, hiểu pluginData 'i'
const nrm = (s) => String(s == null ? '' : s).replace(/<[^>]+>/g, '').replace(/\s+/g, ' ').trim();
const mains = new Map();
for (const it of args.items) {
  const old = byPath(frame, it.path);
  if (!old) { res.missing.push(it.path.join('/')); continue; }
  if (insideInstance(old) || (old.type === 'INSTANCE' && !args.force)) { res.inside++; continue; }
  let inst = null;
  try {
    let main = mains.get(it.comp);
    if (!main) { main = await figma.getNodeByIdAsync(it.comp); mains.set(it.comp, main); }
    const parent = old.parent, idx = parent.children.indexOf(old);
    inst = main.createInstance();
    parent.insertChild(idx, inst);
    inst.name = old.name;
    for (const k of ['u', 'i']) { const v = old.getPluginData(k); if (v) inst.setPluginData(k, v); }   // giữ tên Unity / số JSON của node cũ
    if (it.kind === 'text') {
      // chữ: đặt đúng rect Unity, override chữ/cỡ/màu/căn lề, khớp nét (ink) như Unity rồi mới gắn viền + bóng
      inst.resize(Math.max(1, it.rect[2]), Math.max(1, it.rect[3])); inst.x = it.rect[0]; inst.y = it.rect[1];
      inst.visible = old.visible; inst.opacity = old.opacity;
      const key = Object.keys(inst.componentProperties).find(k => k.startsWith('Text#'));
      // rich text Unity: property mang chữ sạch, màu từng đoạn tô lại sau mỗi lần đặt fills cả node
      const raw = it.label.text != null ? it.label.text : '';
      const plain = /</.test(raw) ? stripTags(raw) : raw;
      if (key) inst.setProperties({ [key]: plain.length ? plain : ' ' });
      const t = inst.findOne(n => n.type === 'TEXT');
      t.strokes = []; t.effects = [];
      textOverrides(t, it.label, true);
      richFills(t, raw, it.label.sy);
      // Unity 1 dòng mà font Figma rộng hơn hộp → nới bề ngang instance theo căn lề (không để Figma tự xuống dòng)
      if ((it.label.lc || 1) <= 1) {
        const need = oneLineWidth(t, t.characters) + 1;
        if (need > t.width + 0.5) {
          const dw = need - t.width;
          inst.resize(inst.width + dw, inst.height);
          if (t.textAlignHorizontal === 'CENTER') inst.x -= dw / 2; else if (t.textAlignHorizontal === 'RIGHT') inst.x -= dw;
          res.widened = (res.widened || 0) + 1;
        }
      }
      if (it.ink) {
        const rb = t.absoluteRenderBounds;
        if (rb) { const dx = FX + it.ink[0] - rb.x, dy = FY + it.ink[1] - rb.y; if (Math.abs(dx) <= 12 && Math.abs(dy) <= 12) { inst.x += dx; inst.y += dy; } }
      }
      textOverrides(t, it.label, false);
      richFills(t, raw, it.label.sy);
      // kiểm trước khi bỏ bản phẳng: đúng chữ, cao đúng hộp Unity (rộng được nới khi font Figma rộng hơn)
      const why = [];
      if (nrm(t.characters) !== nrm(plain)) why.push(`chữ "${nrm(t.characters).slice(0, 24)}" ≠ "${nrm(plain).slice(0, 24)}"`);
      if (Math.abs(inst.height - it.rect[3]) > 2 || inst.width < it.rect[2] - 2) why.push(`cỡ ${inst.width.toFixed(1)}×${inst.height.toFixed(1)} ≠ ${(+it.rect[2]).toFixed(1)}×${(+it.rect[3]).toFixed(1)}`);
      if (why.length) { inst.remove(); res.reverted = (res.reverted || []).concat({ path: it.path.join('/'), why }); continue; }
      old.remove();
      res.swapped.push({ path: it.path.join('/'), id: inst.id });
      continue;
    }
    inst.resize(old.width, old.height);
    inst.x = old.x; inst.y = old.y;
    inst.visible = old.visible; inst.opacity = old.opacity;
    if (it.shineKey && it.shine != null) inst.setProperties({ [it.shineKey]: !!it.shine });
    if (it.labelOff && it.labelKey) inst.setProperties({ [it.labelKey]: false });
    if (it.plate) {
      const p = inst.findOne(n => n.type === 'INSTANCE' && uName(n) === 'plate');
      if (p) { p.setProperties(it.plate); if (it.plateBtnHidden) { const b = p.findOne(n => uName(n) === 'btn'); if (b) b.opacity = 0; } }
    }
    if (it.label) {
      const l = inst.findOne(n => n.type === 'INSTANCE' && uName(n) === 'label');
      if (l) {
        if (it.label.style) l.setProperties({ Style: it.label.style });
        const key = Object.keys(l.componentProperties).find(k => k.startsWith('Text#'));
        const raw = it.label.text != null ? it.label.text : null;
        if (key && raw != null) { const plain = /</.test(raw) ? stripTags(raw) : raw; l.setProperties({ [key]: plain.length ? plain : ' ' }); }
        const t = l.findOne(n => n.type === 'TEXT');
        if (t && it.label.fontSize) t.fontSize = it.label.fontSize;
        if (t && it.label.g) {
          // màu chữ / gradient, viền, bóng, căn lề: lấy đúng giá trị Unity của chỗ dùng này (override trên instance)
          const g = it.label.g;
          t.fills = textFills(g);
          textStrokeFx(t, g);
          const al = g.al || 'MiddleCenter';
          t.textAlignHorizontal = /Left/.test(al) ? 'LEFT' : /Right/.test(al) ? 'RIGHT' : 'CENTER';
          t.textAlignVertical = /^Upper/.test(al) ? 'TOP' : /^Lower/.test(al) ? 'BOTTOM' : 'CENTER';
        }
        if (t && raw) richFills(t, raw, it.label.sy);
      }
    }
    // kiểm trước khi bỏ bản phẳng: cỡ, màu nền (variant Color), chữ nhãn
    const why = [];
    if (Math.abs(inst.width - old.width) > 1 || Math.abs(inst.height - old.height) > 1) why.push(`cỡ ${inst.width.toFixed(1)}×${inst.height.toFixed(1)} ≠ ${old.width.toFixed(1)}×${old.height.toFixed(1)}`);
    if (it.plate) { const p = inst.findOne(n => n.type === 'INSTANCE' && uName(n) === 'plate'); const cp = p && p.componentProperties; for (const [k, v] of Object.entries(it.plate)) if (!cp || !cp[k] || cp[k].value !== v) why.push(`nền ${k} ≠ ${v}`); }
    if (it.label && it.label.text != null && !it.labelOff) {
      const l = inst.findOne(n => n.type === 'INSTANCE' && uName(n) === 'label'); const t = l && l.findOne(n => n.type === 'TEXT');
      const want = /</.test(it.label.text) ? stripTags(it.label.text) : it.label.text;
      if (t && nrm(t.characters) !== nrm(want)) why.push(`nhãn "${nrm(t.characters).slice(0, 24)}" ≠ "${nrm(want).slice(0, 24)}"`);
    }
    if (why.length) { inst.remove(); res.reverted = (res.reverted || []).concat({ path: it.path.join('/'), why }); continue; }
    old.remove();
    res.swapped.push({ path: it.path.join('/'), id: inst.id });
  } catch (e) { try { if (inst && !inst.removed) inst.remove(); } catch (e2) {} res.failed.push({ path: it.path.join('/'), error: String(e.message || e) }); }
}
return res;
