// apply_csoft.mjs [--only a,b] [--skip a,b] [--dry] — chèn mask mép mờ RectMask2D (csoft / cpad trong JSON) vào frame ĐANG CÓ trên Figma,
// không đẩy lại frame (instance đã swap giữ nguyên). Mỗi frame 1 eval. Node clip nằm trong instance thì bỏ qua (không chèn con được).
// Mask giống fig_lib.softClip: ALPHA, gradient 0 ở mép → 1 sau softness/2, đặt ngay sau #bg/#text/#mask của node (che mọi lớp con).
import { readFileSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, HERE, openBridge, evalCall, frameIdOf, pageOf } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const opt = (k) => { const i = argv.indexOf('--' + k); return i >= 0 ? argv[i + 1] : null }
const only = opt('only') ? new Set(opt('only').split(',')) : null
const skip = new Set((opt('skip') || '').split(',').filter(Boolean))
const layout = JSON.parse(readFileSync(join(HERE, 'layout.json'), 'utf8')).screens

function collect(root) {
  const out = []
  ;(function walk(n, path) {
    if (n.clip && (n.csoft || n.cpad)) out.push({ path, csoft: n.csoft, cpad: n.cpad })
    const cnt = {}
    for (const c of n.ch || []) { const k = cnt[c.n] = (cnt[c.n] ?? -1) + 1; walk(c, path.concat(k ? `${c.n}[${k}]` : c.n)) }
  })(root, [])
  return out
}
const jobs = []
for (const [key, L] of Object.entries(layout)) {
  if ((only && !only.has(key)) || skip.has(key)) continue
  const f = join(OUT, 'screens', key + '.json')
  if (!existsSync(f)) continue
  const items = collect(JSON.parse(readFileSync(f, 'utf8')).root)
  if (items.length) jobs.push({ key, frameName: L.frameName, frameId: frameIdOf(key), pageId: pageOf(L), items })
}
console.log('frame cần chèn mask: ' + jobs.length + ' (' + jobs.reduce((a, j) => a + j.items.length, 0) + ' node)')
if (argv.includes('--dry')) { for (const j of jobs) console.log(j.key, j.items.map(i => i.path.slice(-2).join('/') + ' ' + JSON.stringify(i.csoft || []) + JSON.stringify(i.cpad || [])).join(' | ')); process.exit(0) }

const CODE = `
let frame = null; if (args.frameId) { const x = await figma.getNodeByIdAsync(args.frameId); if (x && !x.removed && x.type === 'FRAME') frame = x; }
if (!frame) { const page = await figma.getNodeByIdAsync(args.pageId || '0:1'); await page.loadAsync(); for (const s of page.children) { const kids = s.type === 'SECTION' ? s.children : [s]; frame = kids.find(f => f.type === 'FRAME' && f.name === args.frameName); if (frame) break; } }
if (!frame) return { error: 'không thấy frame ' + (args.frameId || args.frameName) };
const uName = (n) => n.getPluginData('u') || n.name;   // tên Unity (lệnh names lưu ở 'u')
const byPath = (root, segs) => { let n = root; for (const seg of segs) { const m = /^(.*)\\[(\\d+)\\]$/.exec(seg); const nm = m ? m[1] : seg, k = m ? +m[2] : 0;
  const kids = ('children' in n ? n.children : []).filter(c => uName(c) === nm); n = null;
  for (let q = 0; q < kids.length; q++) { const pi = kids[q].getPluginData('i'); if ((pi !== '' ? +pi : q) === k) { n = kids[q]; break } }   // 'i': số theo JSON khi anh em cùng tên bị bỏ lúc dựng
  if (!n) return null; } return n; };
const inInst = (n) => { for (let a = n; a && a !== frame; a = a.parent) if (a.type === 'INSTANCE') return true; return false; };
const k = (a) => ({ r: 0, g: 0, b: 0, a });
const res = { done: [], skip: [] };
for (const it of args.items) {
  const n = byPath(frame, it.path);
  if (!n) { res.skip.push(it.path.slice(-2).join('/') + ': không thấy'); continue; }
  if (n.type !== 'FRAME' || inInst(n)) { res.skip.push(it.path.slice(-2).join('/') + ': ' + n.type + (inInst(n) ? ' trong instance' : '')); continue; }
  for (const c of [...n.children]) if (/#csoft(-[xy])?$/.test(uName(c))) c.remove();
  let idx = 0; while (idx < n.children.length && /#(bg|text|mask)$/.test(uName(n.children[idx]))) idx++;
  const [pl, pb, pr, pt] = it.cpad || [0, 0, 0, 0];
  const mw = Math.max(1, n.width - pl - pr), mh = Math.max(1, n.height - pt - pb);
  const ramps = [];
  if (it.csoft && it.csoft[1] > 0) ramps.push(['y', it.csoft[1]]);
  if (it.csoft && it.csoft[0] > 0) ramps.push(['x', it.csoft[0]]);
  if (!ramps.length) ramps.push(['', 0]);
  for (const [ax, s] of ramps) {
    const m = figma.createRectangle(); n.insertChild(idx++, m);
    m.name = n.name + '#csoft' + (ax ? '-' + ax : '');
    m.resize(mw, mh); m.x = pl; m.y = pt;
    if (!ax) m.fills = [{ type: 'SOLID', color: { r: 0, g: 0, b: 0 } }];
    else {
      const f = Math.min(0.5, (s / 2) / (ax === 'y' ? mh : mw));
      m.fills = [{ type: 'GRADIENT_LINEAR', gradientTransform: ax === 'y' ? [[0, 1, 0], [-1, 0, 1]] : [[1, 0, 0], [0, 1, 0]],
        gradientStops: [{ position: 0, color: k(0) }, { position: f, color: k(1) }, { position: 1 - f, color: k(1) }, { position: 1, color: k(0) }] }];
    }
    m.isMask = true; m.maskType = 'ALPHA';
    try { m.constraints = { horizontal: 'STRETCH', vertical: 'STRETCH' }; } catch (e) {}
  }
  res.done.push(it.path.slice(-2).join('/'));
}
return res;`

const client = await openBridge()
try {
  for (const j of jobs) {
    try {
      const r = await evalCall(client, CODE, { frameName: j.frameName, frameId: j.frameId, pageId: j.pageId, items: j.items }, 'soft mask ' + j.key, 60000)
      console.log(JSON.stringify({ screen: j.key, ...r }))
    } catch (e) { console.log(JSON.stringify({ screen: j.key, error: String(e.message || e).slice(0, 160) })) }
  }
} finally { client.close() }
