// fig_lib.js — thư viện dựng layer Figma từ cây node Unity (đi kèm build_screen.js / build_components.js).
// Được NỐI vào đầu code của mỗi lệnh bridge `eval` (không chạy riêng).
const FONT = { family: 'Tilt Warp', style: 'Regular' };
await figma.loadFontAsync(FONT);

// MODE 'screen': chữ khớp nét (ink) như ảnh Unity; 'component': hộp chữ cố định + constraints theo anchor Unity
let MODE = 'screen';
// frame màn: KHÔNG dựng layer rác (không thấy được trên màn) — component (MODE 'component') luôn giữ đủ (variant / override cần):
//   nhánh ẩn (inactive) · CanvasGroup alpha 0 · ảnh lá trong suốt alpha 0 (vùng bấm / chặn chạm) · RectTransform rỗng (neo layout)
//   · lá cỡ 0 · chữ rỗng. Thường phần lớn node (màn nhiều tab có thể tới ~90 %) là nhánh ẩn; còn lại vài chục node mỗi màn.
let SKIP_HIDDEN = false;
let PRUNE_OFFSCREEN = false, SCREEN_W = 1080, SCREEN_H = 2400;   // build.pruneOffscreen: bỏ node nằm HẲN ngoài khung màn (đuôi list cuộn)
// build.pruneClipped (mặc định BẬT, user 2026-10-07: "spawn ít row thôi, đủ nhìn cho 1 màn hình, đừng spawn quá nhiều row ẩn"):
// bỏ cả khối (node + cây con) nằm HẲN ngoài vùng nhìn thấy = giao các khung clip tổ tiên (RectMask2D / Mask / khung màn). Hàng ló một
// phần vẫn dựng nguyên. Chỉ frame màn (component luôn dựng đủ). Chỗ dùng component trỏ vào node bị bỏ → missing (như nhánh ẩn).
let PRUNE_CLIPPED = false;
// hộp bao (px màn) của node + mọi con cháu đang hiện — khung cỡ 0 / con tràn ra ngoài vẫn tính đúng
function deepBox(d) {
  let x1 = d.x || 0, y1 = d.y || 0, x2 = x1 + (d.w || 0), y2 = y1 + (d.h || 0);
  for (const c of d.ch || []) {
    if (SKIP_HIDDEN && (c.hid || c.op === 0)) continue;
    const b = deepBox(c); x1 = Math.min(x1, b.x1); y1 = Math.min(y1, b.y1); x2 = Math.max(x2, b.x2); y2 = Math.max(y2, b.y2);
  }
  return { x1, y1, x2, y2 };
}
const clipOut = (b, c) => b.x1 >= c.x2 || b.y1 >= c.y2 || b.x2 <= c.x1 || b.y2 <= c.y1;
function clipOf(d, clip) {   // vùng nhìn thấy cho con của d
  if (!clip || !(d.clip || d.mask != null)) return clip;
  const x1 = d.x || 0, y1 = d.y || 0, x2 = x1 + (d.w || 0), y2 = y1 + (d.h || 0);
  return { x1: Math.max(clip.x1, x1), y1: Math.max(clip.y1, y1), x2: Math.min(clip.x2, x2), y2: Math.min(clip.y2, y2) };
}
function junkWhy(d) {
  if (d.hid) return 'hidden';
  if (d.op === 0) return 'alpha0';
  if (PRUNE_OFFSCREEN && d.r == null && (d.x >= SCREEN_W || d.y >= SCREEN_H || d.x + d.w <= 0 || d.y + d.h <= 0)) return 'offscreen';
  const g = d.g, leaf = !(d.ch && d.ch.length);
  if (!leaf || d.clip || d.mask != null) return null;
  if (!g) return 'empty';
  if (g.off) return 'off';   // Image / Text đã tắt (enabled = false): không vẽ gì
  if (d.w < 0.5 || d.h < 0.5) return 'zero';
  if (g.c && /00$/i.test(g.c) && !(g.t === 'img' && g.mode === 'bake')) return 'transparent';
  if (g.t === 'txt' && !String(g.s || '').replace(/<[^>]+>/g, '').trim()) return 'emptyText';
  return null;
}
const warnings = [];
const stats = { nodes: 0, frame: 0, rect: 0, text: 0, nine: 0, solid: 0, bake: 0, mask: 0, hidden: 0, missingImg: 0, lineFix: 0, lineMismatch: 0 };
const rgb = (h) => ({ r: parseInt(h.slice(0, 2), 16) / 255, g: parseInt(h.slice(2, 4), 16) / 255, b: parseInt(h.slice(4, 6), 16) / 255 });
const alp = (h) => (h && h.length >= 8 ? parseInt(h.slice(6, 8), 16) / 255 : 1);
const rgba = (h) => Object.assign(rgb(h), { a: alp(h) });
const mulHex = (a, b) => { // nhân 2 màu RGBA hex
  const A = rgba(a), B = rgba(b);
  return { r: A.r * B.r, g: A.g * B.g, b: A.b * B.b, a: A.a * B.a };
};
const imgOk = new Map();
function hasImg(h) {
  if (imgOk.has(h)) return imgOk.get(h);
  let ok = false;
  try { ok = !!figma.getImageByHash(h); } catch (e) { ok = false; }
  imgOk.set(h, ok);
  if (!ok) { stats.missingImg++; warnings.push('missing image ' + h); }
  return ok;
}
const MISSING = { type: 'SOLID', color: { r: 1, g: 0, b: 1 }, opacity: 0.35 };
// frame màn: ưu tiên id (u2f resolve đã kiểm pluginData) → khỏi nhầm frame trùng tên / bản sao tạm; thiếu id mới tìm theo tên
async function frameOf(a) {
  if (a.frameId) { const f = await figma.getNodeByIdAsync(a.frameId); if (f && !f.removed && f.type === 'FRAME') return f; }
  const page = await figma.getNodeByIdAsync(a.pageId || '0:1'); await page.loadAsync();
  for (const s of page.children) { const kids = s.type === 'SECTION' ? s.children : [s]; const f = kids.find(x => x.type === 'FRAME' && x.name === a.frameName); if (f) return f; }
  return null;
}

// đường dẫn node trong frame: đoạn 'tên' / 'tên[k]', k = thứ tự trong anh em cùng tên THEO JSON Unity (gồm node bị bỏ khi dựng).
// Node có pluginData 'i' (anh em cùng tên đứng trước đã bị bỏ) dùng số đó; node khác: thứ tự trên Figma = thứ tự JSON.
// tên Unity của node: pluginData 'u' (lệnh names đổi tên layer theo quy ước file, lưu tên gốc ở đây) || tên hiện tại
const uName = (n) => n.getPluginData('u') || n.name;
function nodeSeg(n, seg) {
  const m = /^(.*)\[(\d+)\]$/.exec(seg);
  const name = m ? m[1] : seg, idx = m ? +m[2] : 0;
  const kids = ('children' in n ? n.children : []).filter(c => uName(c) === name);
  for (let q = 0; q < kids.length; q++) { const pi = kids[q].getPluginData('i'); if ((pi !== '' ? +pi : q) === idx) return kids[q]; }
  return null;
}
const nodeAt = (root, segs) => { let n = root; for (const s of segs) { n = nodeSeg(n, s); if (!n) return null; } return n; };
// ---------- hình học: toạ độ tuyệt đối (px màn) → toạ độ trong cha ----------
function absOf(d) {
  if (d.r != null) {
    const th = d.r * Math.PI / 180, c = Math.cos(th), s = Math.sin(th);
    return { x: d.cx - (d.rw / 2) * c - (d.rh / 2) * s, y: d.cy + (d.rw / 2) * s - (d.rh / 2) * c, th, w: d.rw, h: d.rh };
  }
  return { x: d.x || 0, y: d.y || 0, th: 0, w: d.w || 0, h: d.h || 0 };
}
function place(node, A, P) {
  const dx = A.x - P.x, dy = A.y - P.y;
  const lx = dx * Math.cos(P.th) - dy * Math.sin(P.th);
  const ly = dx * Math.sin(P.th) + dy * Math.cos(P.th);
  const th = A.th - P.th;
  if (Math.abs(th) < 1e-6) { node.x = lx; node.y = ly; }
  else { const c = Math.cos(th), s = Math.sin(th); node.relativeTransform = [[c, s, lx], [-s, c, ly]]; }
}
function sizeOf(node, w, h) { node.resizeWithoutConstraints(Math.max(0.01, w), Math.max(0.01, h)); }
// anchor Unity [minX, minY, maxX, maxY] (y hướng lên) → constraints Figma
function consOf(an) {
  if (!an) return { horizontal: 'SCALE', vertical: 'SCALE' };
  const [x0, y0, x1, y1] = an, eq = (a, b) => Math.abs(a - b) < 1e-3;
  const h = eq(x0, x1) ? (eq(x0, 0) ? 'MIN' : eq(x0, 1) ? 'MAX' : eq(x0, 0.5) ? 'CENTER' : 'SCALE') : (eq(x0, 0) && eq(x1, 1) ? 'STRETCH' : 'SCALE');
  const v = eq(y0, y1) ? (eq(y0, 1) ? 'MIN' : eq(y0, 0) ? 'MAX' : eq(y0, 0.5) ? 'CENTER' : 'SCALE') : (eq(y0, 0) && eq(y1, 1) ? 'STRETCH' : 'SCALE');
  return { horizontal: h, vertical: v };
}
function setCons(node, an) { if (MODE === 'component' && 'constraints' in node) { try { node.constraints = consOf(an); } catch (e) {} } }

// ---------- effect gốc Figma ----------
function effectsOf(fx) {
  const out = [];
  for (const e of fx || []) {
    if (e.k === 'shadow') {
      out.push({ type: 'DROP_SHADOW', color: rgba(e.c), offset: { x: e.dx, y: e.dy }, radius: Math.max(0, e.blur || 0), spread: 0, visible: true, blendMode: 'NORMAL', showShadowBehindNode: true });
    } else if (e.k === 'outline8' || e.k === 'outline4') {
      // Unity vẽ outline ảnh bằng 8 (hoặc 4) bản sao lệch — dựng y hệt bằng drop shadow bán kính 0
      const dirs = e.k === 'outline8' ? [[1, 1], [1, -1], [-1, 1], [-1, -1], [1, 0], [-1, 0], [0, 1], [0, -1]] : [[1, 1], [1, -1], [-1, 1], [-1, -1]];
      for (const [ux, uy] of dirs) out.push({ type: 'DROP_SHADOW', color: rgba(e.c), offset: { x: ux * e.dx, y: uy * e.dy }, radius: 0, spread: 0, visible: true, blendMode: 'NORMAL', showShadowBehindNode: true });
    } else if (e.k === 'blur') {
      out.push({ type: 'LAYER_BLUR', blurType: 'NORMAL', radius: Math.max(0, e.r), visible: true });
    }
  }
  return out;
}
function setEffects(node, fx) {
  const ef = effectsOf(fx);
  if (!ef.length) return;
  try { node.effects = ef; }
  catch (e) { node.effects = ef.map(x => { const y = Object.assign({}, x); delete y.blurType; return y; }); }
}

// ---------- paint ảnh ----------
function imgPaint(g) {
  if (g.mode === 'solid') return { type: 'SOLID', color: rgb(g.c), opacity: alp(g.c) };
  if (!hasImg(g.sha)) return MISSING;
  const op = alp(g.c);
  if (g.mode === 'tiled') return { type: 'IMAGE', imageHash: g.sha, scaleMode: 'TILE', scalingFactor: Math.max(0.001, g.tile[0] / g.iw), opacity: op };
  if (g.pa) return { type: 'IMAGE', imageHash: g.sha, scaleMode: 'FIT', opacity: op };
  return { type: 'IMAGE', imageHash: g.sha, scaleMode: 'CROP', imageTransform: [[1, 0, 0], [0, 1, 0]], opacity: op };
}
// Fill ngang/dọc chưa đầy: thu hình theo hướng fill + crop đúng phần ảnh
function fillBox(g, A) {
  const f = g.fill;
  if (!f) return { A, t: null };
  const a = Math.max(0, Math.min(1, f.a));
  if (f.m === 'Horizontal') {
    const left = f.o === 0;
    return { A: { x: left ? A.x : A.x + A.w * (1 - a), y: A.y, th: A.th, w: A.w * a, h: A.h }, t: [[a, 0, left ? 0 : 1 - a], [0, 1, 0]] };
  }
  const bottom = f.o === 0;
  return { A: { x: A.x, y: bottom ? A.y + A.h * (1 - a) : A.y, th: A.th, w: A.w, h: A.h * a }, t: [[1, 0, 0], [0, a, bottom ? 1 - a : 0]] };
}
function imageRect(parent, name, g, A, P) {
  const r = figma.createRectangle();
  parent.appendChild(r);
  r.name = name;
  const fb = fillBox(g, A);
  sizeOf(r, fb.A.w, fb.A.h);
  place(r, fb.A, P);
  let paint = imgPaint(g);
  if (fb.t && paint.type === 'IMAGE') paint = Object.assign({}, paint, { scaleMode: 'CROP', imageTransform: fb.t });
  r.fills = [paint];
  if (g.blend === 'add') r.blendMode = 'LINEAR_DODGE';
  setEffects(r, g.fx);
  if (g.mode === 'solid') stats.solid++; else stats.rect++;
  return r;
}
function bakeRect(parent, name, g, P) {
  const b = g.bake;
  const r = figma.createRectangle();
  parent.appendChild(r);
  r.name = name;
  sizeOf(r, b.w, b.h);
  place(r, { x: b.x, y: b.y, th: 0 }, P);
  r.fills = [hasImg(b.sha) ? { type: 'IMAGE', imageHash: b.sha, scaleMode: 'CROP', imageTransform: [[1, 0, 0], [0, 1, 0]] } : MISSING];
  stats.bake++;
  return r;
}
// RectMask2D mép mờ (softness) / padding: mask ALPHA gốc của Figma, dựng TRƯỚC lớp con nên che mọi lớp con (không che #bg của chính nó).
// Unity: alpha = clamp(2·khoảng cách tới mép / softness) → 0 ở mép, 1 sau softness/2. Có cả x lẫn y → 2 mask chồng (alpha nhân nhau).
// padding (trái, dưới, phải, trên) thu khung mask vào trong; chỉ padding không softness → 1 mask đặc.
function softClip(parent, name, w, h, soft, pad) {
  const [pl, pb, pr, pt] = pad || [0, 0, 0, 0];
  const mw = Math.max(1, w - pl - pr), mh = Math.max(1, h - pt - pb);
  const ramps = [];
  if (soft && soft[1] > 0) ramps.push(['y', soft[1]]);
  if (soft && soft[0] > 0) ramps.push(['x', soft[0]]);
  if (!ramps.length) ramps.push(['', 0]);
  const k = (a) => ({ r: 0, g: 0, b: 0, a });
  const out = [];
  for (const [ax, s] of ramps) {
    const m = figma.createRectangle();
    parent.appendChild(m);
    m.name = name + '#csoft' + (ax ? '-' + ax : '');
    sizeOf(m, mw, mh);
    m.x = pl; m.y = pt;
    if (!ax) m.fills = [{ type: 'SOLID', color: { r: 0, g: 0, b: 0 } }];
    else {
      const f = Math.min(0.5, (s / 2) / (ax === 'y' ? mh : mw));
      m.fills = [{ type: 'GRADIENT_LINEAR', gradientTransform: ax === 'y' ? [[0, 1, 0], [-1, 0, 1]] : [[1, 0, 0], [0, 1, 0]],
        gradientStops: [{ position: 0, color: k(0) }, { position: f, color: k(1) }, { position: 1 - f, color: k(1) }, { position: 1, color: k(0) }] }];
    }
    m.isMask = true; m.maskType = 'ALPHA';
    stats.mask++;
    out.push(m);
  }
  return out;
}
// 9-slice: frame chứa ô slice_<hàng>_<cột>, viền hiển thị (b) và viền ảnh (bi) tách riêng
function nineFrame(parent, name, g, A, P) {
  const f = figma.createFrame();
  parent.appendChild(f);
  f.name = name;
  f.fills = []; f.clipsContent = false;
  sizeOf(f, A.w, A.h);
  place(f, A, P);
  const [dl, dt, dr, db] = g.b, [il, it, ir, ib] = g.bi;
  const iw = g.iw, ih = g.ih;
  const cols = [[0, dl, 0, il, 'MIN'], [dl, A.w - dr, il, iw - ir, 'STRETCH'], [A.w - dr, A.w, iw - ir, iw, 'MAX']];
  const rows = [[0, dt, 0, it, 'MIN'], [dt, A.h - db, it, ih - ib, 'STRETCH'], [A.h - db, A.h, ih - ib, ih, 'MAX']];
  const ok = hasImg(g.sha);
  const op = alp(g.c);
  // Dải nguồn rộng 0 (viền trái + phải = cả ảnh): Unity kéo giãn đúng cột/hàng pixel tại đường viền → lấy dải 1px quanh đó
  const band = (a, b, size) => {
    if (b - a >= 0.5) return [a, b];
    const c = Math.max(0, Math.min(size - 1, (a + b) / 2 - 0.5));
    return [c, c + 1];
  };
  for (let i = 0; i < 3; i++) for (let j = 0; j < 3; j++) {
    if (i === 1 && j === 1 && g.noCenter) continue;
    const [x0, x1, csx0, csx1, ch] = cols[j], [y0, y1, csy0, csy1, cv] = rows[i];
    const [sx0, sx1] = band(csx0, csx1, iw), [sy0, sy1] = band(csy0, csy1, ih);
    let w = x1 - x0, h = y1 - y0; const sw = (sx1 - sx0) / iw, sh = (sy1 - sy0) / ih;
    // dải giữa rộng/cao 0: màn thì bỏ; main component thì giữ 0,01 px (STRETCH) để instance kéo lớn hơn vẫn giãn đúng dải pixel giữa như Unity
    // màn: ô < 0,5 px (vd hàng giữa khi cao = viền trên + dưới) không thấy được = rác
    if (w < (MODE === 'component' ? 0.01 : 0.5) || h < (MODE === 'component' ? 0.01 : 0.5)) { if (MODE !== 'component' || (w < 0.01 && j !== 1) || (h < 0.01 && i !== 1)) continue; w = Math.max(w, 0.01); h = Math.max(h, 0.01); }
    const c = figma.createRectangle();
    f.appendChild(c);
    c.name = 'slice_' + i + '_' + j;
    sizeOf(c, w, h);
    c.x = x0; c.y = y0;
    c.fills = [ok ? { type: 'IMAGE', imageHash: g.sha, scaleMode: 'CROP', imageTransform: [[sw, 0, sx0 / iw], [0, sh, sy0 / ih]], opacity: op } : MISSING];
    c.constraints = { horizontal: ch, vertical: cv };
  }
  if (g.blend === 'add') f.blendMode = 'LINEAR_DODGE';
  setEffects(f, g.fx);
  stats.nine++;
  return f;
}

// ---------- chữ ----------
// rich text Unity: <color=#hex|tên>…</color> → đoạn màu riêng (setRangeFills); các thẻ khác chỉ bỏ đi
const RICH_NAMED = { aqua: '00FFFFFF', black: '000000FF', blue: '0000FFFF', brown: 'A52A2AFF', cyan: '00FFFFFF', darkblue: '0000A0FF', fuchsia: 'FF00FFFF', green: '008000FF', grey: '808080FF', gray: '808080FF', lightblue: 'ADD8E6FF', lime: '00FF00FF', magenta: 'FF00FFFF', maroon: '800000FF', navy: '000080FF', olive: '808000FF', orange: 'FFA500FF', purple: '800080FF', red: 'FF0000FF', silver: 'C0C0C0FF', teal: '008080FF', white: 'FFFFFFFF', yellow: 'FFFF00FF' };
function richSpans(raw) {
  let out = '', last = 0, m; const spans = [], sizes = [], stack = [], sstack = [];
  const re = new RegExp('<(/?)(color|b|i|size|material|quad)(=([^>]*))?>', 'gi');
  while ((m = re.exec(raw))) {
    out += raw.slice(last, m.index); last = re.lastIndex;
    const tag = m[2].toLowerCase();
    if (tag === 'size') {   // <size=N>: cỡ chữ riêng của đoạn (vd dấu % nhỏ hơn số)
      if (m[1] !== '/') sstack.push({ start: out.length, v: parseFloat((m[4] || '').replace(/["'px]/g, '')) });
      else { const o = sstack.pop(); if (o && out.length > o.start && o.v > 0) sizes.push({ start: o.start, end: out.length, size: o.v }); }
      continue;
    }
    if (tag !== 'color') continue;
    if (m[1] !== '/') stack.push({ start: out.length, v: (m[4] || '').replace(/["']/g, '').trim() });
    else { const o = stack.pop(); if (o && out.length > o.start) spans.push({ start: o.start, end: out.length, v: o.v }); }
  }
  out += raw.slice(last);
  const hex = (v) => { if (/^#?[0-9a-f]{6}$/i.test(v)) return v.replace('#', '').toUpperCase() + 'FF'; if (/^#?[0-9a-f]{8}$/i.test(v)) return v.replace('#', '').toUpperCase(); return RICH_NAMED[v.toLowerCase()] || null; };
  return { text: out, spans: spans.map(x => ({ start: x.start, end: x.end, hex: hex(x.v) })).filter(x => x.hex), sizes };
}
function stripTags(s) { return s.replace(/<\/?(b|i|size(=[^>]*)?|color(=[^>]*)?|material(=[^>]*)?|quad[^>]*)>/gi, ''); }
// tô màu từng đoạn <color> lên node chữ đã mang chữ sạch — gọi SAU mọi lệnh đặt fills cả node (fills cả node xoá màu đoạn)
function richFills(t, raw, scale) {
  if (!raw || !/<(color|size)/i.test(raw)) return 0;
  const rs = richSpans(raw);
  if (rs.text !== t.characters) return 0;
  let n = 0;
  for (const sp of rs.spans) { try { t.setRangeFills(sp.start, sp.end, [{ type: 'SOLID', color: rgb(sp.hex), opacity: alp(sp.hex) }]); n++; } catch (e) { } }
  // <size=N> của Unity tính theo đơn vị canvas, nhân tỉ lệ chữ (sy) như cỡ chính
  for (const sz of rs.sizes) { try { t.setRangeFontSize(sz.start, sz.end, Math.max(1, sz.size * (scale || 1))); n++; } catch (e) { } }
  return n;
}
// viền + bóng chữ: Unity nhân alpha của chính chữ vào màu viền / bóng (Outline, Shadow useGraphicAlpha; TMP nhân alpha đỉnh)
// → chữ đang mờ dần (alpha 5 %) thì viền cũng mờ 5 %, không đậm nguyên như màu gốc
function textStrokeFx(t, g) {
  const ta = alp(g.c || 'FFFFFFFF');
  const st = (g.fx || []).find(e => e.k === 'stroke');
  // chữ đang mờ (alpha < 0,5) với UIEffect Outline8: Unity vẽ 8 bản sao lệch ±w nằm DƯỚI mặt chữ → ruột chữ tối như watermark;
  // stroke OUTSIDE không tái hiện được → 8 drop shadow bán kính 0, màu viền × alpha chữ.
  // Chữ đặc giữ stroke (sửa một chỗ được) — chỉ lệch góc chéo ~1 px.
  const ghost = st && st.w > 0.01 && ta < 0.5 && /Outline8/.test(st.src || '');
  const extra = [];
  if (ghost) {
    const sc = rgba(st.c); sc.a *= ta;
    for (const [ux, uy] of [[1, 1], [1, -1], [-1, 1], [-1, -1], [1, 0], [-1, 0], [0, 1], [0, -1]])
      extra.push({ type: 'DROP_SHADOW', color: sc, offset: { x: ux * st.w, y: uy * st.w }, radius: 0, spread: 0, visible: true, blendMode: 'NORMAL', showShadowBehindNode: true });
    t.strokes = [];
  } else if (st && st.w > 0.01) { t.strokes = [{ type: 'SOLID', color: rgb(st.c), opacity: alp(st.c) * ta }]; t.strokeWeight = st.w; t.strokeAlign = st.align || 'OUTSIDE'; t.strokeJoin = 'ROUND'; }
  else t.strokes = [];
  const ef = extra.concat(effectsOf(g.fx).map(e => e.color ? Object.assign({}, e, { color: Object.assign({}, e.color, { a: e.color.a * ta }) }) : e));
  try { t.effects = ef; } catch (e) { t.effects = ef.map(x => { const y = Object.assign({}, x); delete y.blurType; return y; }); }
}
// bề ngang 1 dòng của chữ (đo bằng node tạm cùng font / cỡ / giãn chữ)
function oneLineWidth(t, s) {
  const m = figma.createText();
  try {
    m.fontName = t.fontName !== figma.mixed ? t.fontName : FONT;
    m.fontSize = t.fontSize !== figma.mixed ? t.fontSize : 20;
    if (t.letterSpacing !== figma.mixed) m.letterSpacing = t.letterSpacing;
    m.characters = s.length ? s : ' ';
    m.textAutoResize = 'WIDTH_AND_HEIGHT';
    return m.width;
  } finally { m.remove(); }
}
function textFills(g) {
  const base = g.c || 'FFFFFFFF';
  const grad = (g.fx || []).find(e => e.k === 'grad' || e.k === 'grad2v');
  if (!grad) return [{ type: 'SOLID', color: rgb(base), opacity: alp(base) }];
  let stops;
  if (grad.k === 'grad') stops = grad.stops.map(([t, c]) => ({ position: Math.max(0, Math.min(1, 1 - t)), color: grad.blend === 'Multiply' ? mulHex(base, c) : rgba(c) }));
  else stops = [{ position: 0, color: mulHex(base, grad.c1) }, { position: 1, color: mulHex(base, grad.c2) }];
  stops.sort((a, b) => a.position - b.position);
  const vertical = (grad.type || grad.dir || 'Vertical') === 'Vertical';
  return [{ type: 'GRADIENT_LINEAR', gradientTransform: vertical ? [[0, 1, 0], [-1, 0, 1]] : [[1, 0, 0], [0, 1, 0]], gradientStops: stops }];
}
function median(a) { const b = a.slice().sort((x, y) => x - y); return b.length ? b[Math.floor(b.length / 2)] : 0; }
function makeText(parent, name, g, A, P, rootAbs) {
  const t = figma.createText();
  parent.appendChild(t);
  t.name = name;
  t.fontName = FONT;
  const raw = g.s || '';
  const s = g.rich ? stripTags(raw) : raw;
  t.characters = s.length ? s : ' ';
  const used = g.best && g.fsu > 0 ? g.fsu / (g.sf || 1) : g.fsb;
  t.fontSize = Math.max(1, used * (g.sy || 1));
  t.fills = textFills(g);
  if (g.rich) richFills(t, raw, g.sy || 1);
  const al = g.al || 'UpperLeft';
  t.textAlignHorizontal = /Left/.test(al) ? 'LEFT' : /Right/.test(al) ? 'RIGHT' : 'CENTER';
  t.textAlignVertical = /^Upper/.test(al) ? 'TOP' : /^Lower/.test(al) ? 'BOTTOM' : 'CENTER';
  const multi = (g.lc || 1) > 1;
  if (multi && g.lh && g.lh.length) t.lineHeight = { unit: 'PIXELS', value: median(g.lh) };
  if (MODE === 'component') {
    t.textAutoResize = 'NONE';
    t.resize(Math.max(1, A.w), Math.max(1, A.h));
    place(t, A, P);
  } else if (multi && g.wrap) {
    t.textAutoResize = 'HEIGHT';
    t.resize(Math.max(1, A.w), Math.max(1, t.height));
    // Figma xuống dòng khác Unity → chèn ngắt dòng đúng chỗ Unity ngắt
    const lh = median(g.lh || [t.fontSize * 1.27]);
    const figLines = Math.round(t.height / Math.max(1, lh));
    if (figLines !== g.lc) {
      if (!g.rich && g.lines && g.lines.length === g.lc && (g.cc || 0) >= s.length) {
        const parts = [];
        for (let i = 0; i < g.lines.length; i++) parts.push(s.slice(g.lines[i], i + 1 < g.lines.length ? g.lines[i + 1] : s.length).replace(/\s+$/, ''));
        t.characters = parts.join('\n');
        t.textAutoResize = 'WIDTH_AND_HEIGHT';
        stats.lineFix++;
      } else stats.lineMismatch++;
    }
  } else t.textAutoResize = 'WIDTH_AND_HEIGHT';
  // đặt theo hộp trước, rồi khớp nét chữ (ink) với Unity
  if (MODE === 'component') { }
  else if (A.th === 0 && !(multi && g.wrap && t.textAutoResize === 'HEIGHT')) {
    const hx = t.textAlignHorizontal === 'LEFT' ? A.x : t.textAlignHorizontal === 'RIGHT' ? A.x + A.w - t.width : A.x + (A.w - t.width) / 2;
    const vy = t.textAlignVertical === 'TOP' ? A.y : t.textAlignVertical === 'BOTTOM' ? A.y + A.h - t.height : A.y + (A.h - t.height) / 2;
    place(t, { x: hx, y: vy, th: 0 }, P);
  } else if (A.th !== 0 && t.textAutoResize === 'WIDTH_AND_HEIGHT') {
    // chữ xoay tự co theo nội dung: căn trong hộp Unity theo trục của hộp xoay (không thì chữ dồn về mép trái hộp)
    const ox = t.textAlignHorizontal === 'LEFT' ? 0 : t.textAlignHorizontal === 'RIGHT' ? A.w - t.width : (A.w - t.width) / 2;
    const oy = t.textAlignVertical === 'TOP' ? 0 : t.textAlignVertical === 'BOTTOM' ? A.h - t.height : (A.h - t.height) / 2;
    const c = Math.cos(A.th), s = Math.sin(A.th);
    place(t, { x: A.x + ox * c + oy * s, y: A.y - ox * s + oy * c, th: A.th }, P);
  } else place(t, A, P);
  if (MODE !== 'component' && g.ink && !g.locResolved && A.th === 0 && P.th === 0) {
    for (let k = 0; k < 3; k++) {
      const rb = t.absoluteRenderBounds;
      if (!rb) break;
      const dx = (rootAbs.x + g.ink[0]) - rb.x, dy = (rootAbs.y + g.ink[1]) - rb.y;
      if (Math.abs(dx) < 0.05 && Math.abs(dy) < 0.05) break;
      t.x += dx; t.y += dy;
    }
  }
  // viền + bóng sau khi đã khớp nét (render bounds không tính chúng)
  textStrokeFx(t, g);
  stats.text++;
  return t;
}

// ---------- duyệt cây ----------
const rootAbsPos = { x: 0, y: 0 };
async function build(d, parent, P) {
  if (SKIP_HIDDEN && MODE !== 'component') { const why = junkWhy(d); if (why) { stats.pruned = stats.pruned || {}; stats.pruned[why] = (stats.pruned[why] || 0) + 1; return null; } }
  if (PRUNE_CLIPPED && MODE !== 'component' && P.clip && d.r == null && clipOut(deepBox(d), P.clip)) { stats.pruned = stats.pruned || {}; stats.pruned.clipped = (stats.pruned.clipped || 0) + 1; return null; }
  stats.nodes++;
  const g = d.g, kids = d.ch || [];
  const A = absOf(d);
  const leaf = kids.length === 0;
  const isTxt = g && g.t === 'txt', isImg = g && g.t === 'img';
  const masked = d.mask != null;
  let node;
  if (leaf && !d.clip && !masked && isTxt) {
    node = makeText(parent, d.n, g, A, P, rootAbsPos);
    if (g.off) node.visible = false;
  } else if (leaf && !d.clip && !masked && isImg && g.mode === 'sliced') {
    node = nineFrame(parent, d.n, g, A, P);
    if (g.off) node.visible = false;
  } else if (leaf && !d.clip && !masked && isImg && g.mode === 'bake') {
    node = bakeRect(parent, d.n, g, P);
    if (g.off) node.visible = false;
  } else if (leaf && !d.clip && !masked && isImg && g.mode !== 'empty') {
    node = imageRect(parent, d.n, g, A, P);
    if (g.off) node.visible = false;
  } else {
    node = figma.createFrame();
    parent.appendChild(node);
    node.name = d.n;
    node.fills = [];
    node.clipsContent = !!(d.clip || masked);
    sizeOf(node, A.w, A.h);
    place(node, A, P);
    stats.frame++;
    if (g) {
      const simpleFill = isImg && !masked && (g.mode === 'simple' || g.mode === 'solid' || g.mode === 'tiled') && !g.fx && !g.blend && !g.fill && !g.off;
      const self = { x: A.x, y: A.y, th: A.th };
      const local = { x: A.x, y: A.y, th: A.th, w: A.w, h: A.h };
      if (simpleFill) node.fills = (SKIP_HIDDEN && MODE !== 'component' && g.c && /00$/i.test(g.c)) ? [] : [imgPaint(g)];   // nền trong suốt (vùng bấm) → không fill rác
      else if (isTxt) { const t = makeText(node, d.n + '#text', g, local, self, rootAbsPos); if (g.off) t.visible = false; }
      else if (isImg && g.mode !== 'empty') {
        let bg = null;
        // nền trong suốt (alpha 0) / tắt của khung chứa = rác (lớp #bg vô hình, 9-slice tới 9 ô) → không dựng; mask vẫn dựng bên dưới
        const bgJunk = SKIP_HIDDEN && MODE !== 'component' && (g.off || (g.c && /00$/i.test(g.c) && g.mode !== 'bake') || (masked && d.mask === 0));
        if (bgJunk) { stats.pruned = stats.pruned || {}; stats.pruned.alpha0bg = (stats.pruned.alpha0bg || 0) + 1; }
        else if (g.mode === 'sliced') bg = nineFrame(node, d.n + '#bg', g, local, self);
        else if (g.mode === 'bake') bg = bakeRect(node, d.n + '#bg', g, self);
        else bg = imageRect(node, d.n + '#bg', g, local, self);
        if (bg && (g.off || (masked && d.mask === 0))) bg.visible = false;
        if (masked && g.sha && g.mode !== 'solid') {
          // Mask stencil theo alpha sprite → mask gốc của Figma (che các lớp nằm trên nó)
          const m = figma.createRectangle();
          node.appendChild(m);
          m.name = d.n + '#mask';
          sizeOf(m, A.w, A.h);
          m.x = 0; m.y = 0;
          m.fills = [hasImg(g.msha || g.sha) ? { type: 'IMAGE', imageHash: g.msha || g.sha, scaleMode: 'CROP', imageTransform: [[1, 0, 0], [0, 1, 0]] } : MISSING];
          m.isMask = true;
          stats.mask++;
        }
      }
    }
    if (d.clip && (d.csoft || d.cpad)) softClip(node, d.n, A.w, A.h, d.csoft, d.cpad);
    // đường dẫn node đánh số anh em trùng tên THEO JSON (name[k], gồm cả node bị bỏ) → node dựng ra mà số thứ tự trên Figma lệch
    // (vì anh em cùng tên đứng trước bị bỏ) ghi pluginData 'i' = số theo JSON; nodeSeg() đọc nó
    const seen = {}, made = {};
    for (const k of kids) {
      const ji = seen[k.n] = (seen[k.n] ?? -1) + 1;
      const c = await build(k, node, { x: A.x, y: A.y, th: A.th, clip: clipOf(d, P.clip) });
      if (!c) continue;
      const fi = made[k.n] = (made[k.n] ?? -1) + 1;
      if (fi !== ji) c.setPluginData('i', String(ji));
    }
    // khung chứa mà mọi con đều là rác (đã bỏ) và chính nó không vẽ gì → bỏ luôn, không để frame rỗng
    if (SKIP_HIDDEN && MODE !== 'component' && node.type === 'FRAME' && node.children.length === 0 && !(node.fills && node.fills.length)) {
      node.remove(); stats.pruned = stats.pruned || {}; stats.pruned.emptyAfter = (stats.pruned.emptyAfter || 0) + 1; return null;
    }
  }
  if (d.hid) { node.visible = false; stats.hidden++; }
  if (d.op != null) node.opacity = Math.max(0, Math.min(1, d.op));
  setCons(node, d.an);
  if (MODE === 'component' && node.type === 'FRAME') for (const c of node.children) if (/#(bg|text|mask|csoft(-[xy])?)$/.test(c.name)) setCons(c, [0, 0, 1, 1]);
  return node;
}
