// text_fix.mjs [--dry] [--states | --base | --all] [screen ...]
// Khớp TÂM NÉT chữ Figma với tâm nét chữ Unity (ink = hộp glyph Unity; tâm của nó ≈ tâm nét thật — hộp glyph có đệm đều 2 bên).
//   - chữ phẳng / instance Text đứng riêng (không nằm trong instance khác) → dời node (dx, dy)
//   - chữ Unity kiểu Italic (font không có bản nghiêng → Unity xiên giả) → xiên node ~12° quanh tâm hộp (chỉ chữ dời được)
//   - chữ nằm TRONG instance (nhãn nút, tiêu đề ribbon…) không dời được → 1 dòng: TOP + line-height để kéo nét theo dọc; lệch ngang để nguyên
// Nét Figma đo bằng fillGeometry (không tính viền / bóng). Ghép chữ Unity ↔ Figma theo vị trí tâm + nội dung.
// Idempotent: chạy lại chỉ sửa chỗ còn lệch > 0,75 px. Kết quả: out/textfix/<màn>.json
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, HERE, CFG, openBridge, evalCall, frameIdOf, pageOf } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const flag = (k) => argv.includes('--' + k)
const layout = JSON.parse(readFileSync(join(HERE, 'layout.json'), 'utf8'))
let screens = argv.filter(a => !a.startsWith('--'))
if (!screens.length) {
  const all = Object.keys(layout.screens)
  screens = flag('states') ? all.filter(s => s.includes('@')) : flag('base') ? all.filter(s => !s.includes('@')) : all
}
mkdirSync(join(OUT, 'textfix'), { recursive: true })
const TEXT_SET_ID = (CFG.figma && CFG.figma.textSet) || (() => { try { return JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8')).Text.id } catch (e) { return null } })()
const TOL = 0.75, MAXD = 30, MAXD_ROT = 120

const norm = (s) => (s || '').replace(/<[^>]+>/g, '').replace(/\s+/g, ' ').trim().toLowerCase()
function unityTexts(root) {
  const res = []
  ;(function walk(n, path, rot) {
    if (n.hid || n.op === 0) return
    const r = rot || (n.r != null && Math.abs(n.r) > 0.5)
    const g = n.g || {}
    if (g.t === 'txt' && g.ink && norm(g.locResolved || g.s)) res.push({ path: path.join('/'), s: g.locResolved || g.s, ink: g.ink, lc: g.lc || 1, rot: r, it: /Italic/.test(g.st || '') })
    const cnt = {}
    for (const c of n.ch || []) { const k = cnt[c.n] = (cnt[c.n] ?? -1) + 1; walk(c, path.concat(k ? `${c.n}[${k}]` : c.n), r) }
  })(root, [], false)
  return res
}

const READ = `
let f = null; if (args.frameId) { const x = await figma.getNodeByIdAsync(args.frameId); if (x && !x.removed && x.type === 'FRAME') f = x; }
if (!f) { const page = await figma.getNodeByIdAsync(args.pageId || '0:1'); await page.loadAsync(); for (const sec of page.children) { const kids = sec.type === 'SECTION' ? sec.children : [sec]; f = kids.find(fr => fr.type === 'FRAME' && fr.name === args.frameName) || null; if (f) break; } }
if (!f) throw new Error('không thấy frame ' + (args.frameId || args.frameName));
const FX = f.absoluteTransform[0][2], FY = f.absoluteTransform[1][2];
const TEXT_SET = args.textSet;
const out = [];
const visibleUp = (n) => { for (let a = n; a && a !== f; a = a.parent) if (a.visible === false || a.opacity === 0) return false; return true; };
for (const t of f.findAllWithCriteria({ types: ['TEXT'] })) {
  if (!visibleUp(t)) continue;
  let fg; try { fg = t.fillGeometry; } catch (e) { continue; }
  const nums = fg.map(g => g.data).join(' ').match(/-?\\d+(\\.\\d+)?(e-?\\d+)?/g);
  if (!nums) continue;
  const M = t.absoluteTransform;
  let x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
  for (let i = 0; i + 1 < nums.length; i += 2) {
    const lx = +nums[i], ly = +nums[i + 1];
    const ax = M[0][0] * lx + M[0][1] * ly + M[0][2], ay = M[1][0] * lx + M[1][1] * ly + M[1][2];
    if (ax < x0) x0 = ax; if (ax > x1) x1 = ax; if (ay < y0) y0 = ay; if (ay > y1) y1 = ay;
  }
  // instance gần nhất + instance ngoài cùng
  let inst = null, outer = null;
  for (let a = t.parent; a && a !== f; a = a.parent) if (a.type === 'INSTANCE') { if (!inst) inst = a; outer = a; }
  let kind = 'flat';
  if (inst) {
    let isTextComp = false;
    try { const mc = await inst.getMainComponentAsync(); isTextComp = !!(mc && mc.parent && mc.parent.id === TEXT_SET); } catch (e) {}
    kind = isTextComp && inst === outer ? 'textInst' : 'nested';
  }
  out.push({ id: t.id, instId: kind === 'textInst' ? inst.id : null, kind, s: t.characters.slice(0, 80),
    ink: [x0 - FX, y0 - FY, x1 - x0, y1 - y0], fs: t.fontSize === figma.mixed ? null : t.fontSize,
    lines: t.characters.split('\\n').length, av: t.textAlignVertical, h: t.height });
}
return { frameId: f.id, texts: out };`

const APPLY = `
const out = { moved: 0, lh: 0, failed: [] };
const fonts = new Set();
// lấy node bằng 1 lần duyệt frame (không gọi getNodeByIdAsync từng node)
const f = await figma.getNodeByIdAsync(args.frameId);
if (!f || f.removed || f.type !== 'FRAME') throw new Error('không thấy frame ' + args.frameId);
const want = new Set(args.fixes.map(c => c.id));
const byId = new Map();
for (const n of f.findAll(n => want.has(n.id))) byId.set(n.id, n);
const inkY = (t) => {
  const nums = t.fillGeometry.map(g => g.data).join(' ').match(/-?\\d+(\\.\\d+)?(e-?\\d+)?/g); const M = t.absoluteTransform;
  let y0 = 1e9, y1 = -1e9;
  for (let i = 0; i + 1 < nums.length; i += 2) { const ay = M[1][0] * +nums[i] + M[1][1] * +nums[i + 1] + M[1][2]; if (ay < y0) y0 = ay; if (ay > y1) y1 = ay; }
  return (y0 + y1) / 2;
};
for (const c of args.fixes) {
  try {
    if (c.op === 'italic') {
      const n = byId.get(c.id); if (!n) throw new Error('mất node');
      const T = n.relativeTransform;
      if (Math.abs(T[0][1]) < 1e-3 && Math.abs(T[1][0]) < 1e-3 && Math.abs(T[0][0] - 1) < 1e-3) {
        const k = 0.21;  // ~12°, như chữ xiên giả của Unity
        n.relativeTransform = [[1, -k, T[0][2] + k * n.height / 2], [0, 1, T[1][2]]];
        out.italic = (out.italic || 0) + 1;
      }
      continue;
    }
    if (c.op === 'move') {
      const n = byId.get(c.id); if (!n) throw new Error('mất node');
      const P = n.parent.absoluteTransform; const a = P[0][0], b = P[0][1], cc = P[1][0], d = P[1][1], det = a * d - b * cc;
      const lx = (d * c.dx - b * c.dy) / det, ly = (-cc * c.dx + a * c.dy) / det;
      if (!isFinite(lx) || !isFinite(ly)) throw new Error('dời không hợp lệ');
      n.x += lx; n.y += ly; out.moved++;
    } else if (c.op === 'lh') {
      const t = byId.get(c.id); if (!t) throw new Error('mất node');
      for (const fn of t.getRangeAllFontNames(0, t.characters.length)) { const k = fn.family + '|' + fn.style; if (!fonts.has(k)) { await figma.loadFontAsync(fn); fonts.add(k); } }
      const target = inkY(t) + c.dy;
      t.textAlignVertical = 'TOP';
      const L1 = Math.max(1, t.height); t.lineHeight = { unit: 'PIXELS', value: L1 };
      const y1 = inkY(t);
      let L2 = Math.max(1, L1 + 2 * (target - y1)); t.lineHeight = { unit: 'PIXELS', value: L2 };
      const y2 = inkY(t);
      if (Math.abs(y2 - target) > 0.4 && Math.abs(L2 - L1) > 0.01) {
        const slope = (y2 - y1) / (L2 - L1);
        if (Math.abs(slope) > 0.1) { const L3 = Math.max(1, L2 + (target - y2) / slope); t.lineHeight = { unit: 'PIXELS', value: L3 }; }
      }
      out.lh++;
    }
  } catch (e) { out.failed.push({ id: c.id, op: c.op, error: String(e.message || e) }); }
}
return out;`

const client = await openBridge()
const summary = []
try {
  for (const screen of screens) {
    const L = layout.screens[screen]
    if (!L) { console.error('không có trong layout: ' + screen); continue }
    const root = JSON.parse(readFileSync(join(OUT, 'screens', screen + '.json'), 'utf8')).root
    const ut = unityTexts(root)
    const rd = await evalCall(client, READ, { frameName: L.frameName, frameId: frameIdOf(screen), pageId: pageOf(L), textSet: TEXT_SET_ID }, 'text_fix read ' + screen, 120000)
    const ft = rd.texts
    const used = new Set()
    const fixes = [], rows = []
    const cen = (r) => [r[0] + r[2] / 2, r[1] + r[3] / 2]
    // ghép: ứng viên gần tâm nhất; ưu tiên nội dung trùng
    const pairs = []
    for (const u of ut) {
      const [ux, uy] = cen(u.ink)
      for (const f of ft) {
        const [fx, fy] = cen(f.ink)
        const dist = Math.hypot(ux - fx, uy - fy)
        const same = norm(f.s) === norm(u.s)
        const lim = u.rot && same ? MAXD_ROT : MAXD
        if (dist > lim) continue
        pairs.push({ u, f, dist, same, score: dist + (same ? 0 : 25) })
      }
    }
    pairs.sort((a, b) => a.score - b.score)
    const usedU = new Set()
    for (const p of pairs) {
      if (usedU.has(p.u) || used.has(p.f.id)) continue
      if (!p.same && p.dist > 12) continue
      usedU.add(p.u); used.add(p.f.id)
      const [ux, uy] = cen(p.u.ink), [fx, fy] = cen(p.f.ink)
      const dx = ux - fx, dy = uy - fy
      const row = { path: p.u.path, s: p.u.s.slice(0, 30), kind: p.f.kind, dx: Math.round(dx * 10) / 10, dy: Math.round(dy * 10) / 10, same: p.same }
      if (p.u.it && (p.f.kind === 'flat' || p.f.kind === 'textInst') && !p.u.rot) fixes.push({ op: 'italic', id: p.f.kind === 'flat' ? p.f.id : p.f.instId })
      if (Math.abs(dx) < TOL && Math.abs(dy) < TOL) { row.act = 'ok' }
      else if (p.f.kind === 'flat') { fixes.push({ op: 'move', id: p.f.id, dx, dy }); row.act = 'move' }
      else if (p.f.kind === 'textInst') { fixes.push({ op: 'move', id: p.f.instId, dx, dy }); row.act = 'move' }
      else if (Math.abs(dy) >= TOL && p.u.lc === 1 && p.f.lines === 1 && !p.u.rot) { fixes.push({ op: 'lh', id: p.f.id, dy }); row.act = Math.abs(dx) >= 2 ? 'lh+dxLeft' : 'lh' }
      else row.act = 'skip-nested'
      rows.push(row)
    }
    const unmatched = ut.filter(u => !usedU.has(u)).map(u => u.path + ' ' + JSON.stringify(u.s.slice(0, 20)))
    let r = { moved: 0, lh: 0, failed: [] }
    if (!flag('dry') && fixes.length) r = await evalCall(client, APPLY, { frameId: rd.frameId, fixes }, `text_fix apply ${fixes.length} ${screen}`, 120000)
    writeFileSync(join(OUT, 'textfix', screen + '.json'), JSON.stringify({ screen, rows, unmatched, result: r }, null, 1))
    const s = { screen, texts: ut.length, matched: rows.length, ok: rows.filter(x => x.act === 'ok').length, move: r.moved, lh: r.lh, skipNested: rows.filter(x => x.act === 'skip-nested').length, unmatched: unmatched.length, failed: r.failed.length }
    summary.push(s)
    console.log(JSON.stringify(s))
  }
} finally { client.close() }
const tot = summary.reduce((a, s) => { for (const k of ['texts', 'matched', 'ok', 'move', 'lh', 'skipNested', 'unmatched', 'failed']) a[k] = (a[k] || 0) + s[k]; return a }, {})
console.log('TOTAL ' + JSON.stringify(tot))
