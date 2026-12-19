// comp_run.mjs <specs/Name.json> [--make-only] [--swap-only] [--screens a,b] [--base-only | --states-only] [--dry] [--force]
// Dựng main component theo spec (comp_make.js) rồi đổi mọi chỗ dùng thành instance (comp_swap.js), mỗi màn 1 lệnh gộp.
// Registry mỗi component ghi riêng: out/components/reg/<Name>.json (agent khác chạy song song không ghi đè nhau).
//
// Spec (ngoài các field cơ bản trong RUNBOOK_COMPONENTS.md), đều tuỳ chọn:
//   nested: [{ layer, component, expose, fit? }]         — thay 1 layer bằng instance component có sẵn (fit: 'scale' = phóng đều theo cao thay vì kéo giãn)
//           [{ layers: [a, b], name, component, expose }] — gom nhiều layer anh em thành 1 instance (component mode group)
//     component đã đăng ký (không phải Text / Icon-*) → property của instance con tính đệ quy theo specs/<component>.json
//     + chỗ dùng coveredBy của nó trong file occurrences.
//   layerMap: [[regex, thay | null], ...]  — đổi đường dẫn layer của chỗ dùng sang tên trong main (null = bỏ qua layer đó)
//   layerMapByKind: { <frameKind>: [[regex, thay | null], ...] } — áp trước layerMap theo o.frameKind
//   rectFrom: 'bodyRect' | 'ribbon.instanceRect' — khung instance lấy từ field (toạ độ frame) của chỗ dùng
//   scaleFrom: 'ribbon.scale'           — instance.rescale(k) trước khi đặt khung
//   variantFrom: { prop, from, map }    — chọn variant theo field của chỗ dùng (map giá trị → tên variant)
//   checkRects: { <layer main>: <field chỗ dùng> } — kiểm vị trí layer theo khung trong field thay vì khung node
//   constraints: { <layer main>: [ngang, dọc] } — ràng buộc đặt tay trong main (MIN|CENTER|MAX|STRETCH|SCALE)
import { readFileSync, writeFileSync, mkdirSync, existsSync, readdirSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, HERE, CFG, openBridge, evalCall, evalCode, collectHashes, ensureImages, frameIdOf, pageOf } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const opt = (k) => { const i = argv.indexOf('--' + k); return i >= 0 ? argv[i + 1] : null }
const flag = (k) => argv.includes('--' + k)
const spec = JSON.parse(readFileSync(join(HERE, argv[0]), 'utf8'))
const REGD = join(OUT, 'components', 'reg'); mkdirSync(REGD, { recursive: true })
const layout = JSON.parse(readFileSync(join(HERE, 'layout.json'), 'utf8'))
const STYLE = (CFG.rules && CFG.rules.textStyleByPrefab) || {}   // prefab chữ → Style của component Text (riêng project)
const base = (p) => (p || '').split('/').pop().replace('.prefab', '')

export function loadRegistry() {
  const reg = existsSync(join(OUT, 'components', 'registry.json')) ? JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8')) : {}
  for (const f of readdirSync(REGD).filter(f => f.endsWith('.json') && !f.endsWith('.swap.json'))) Object.assign(reg, JSON.parse(readFileSync(join(REGD, f), 'utf8')))
  return reg
}
const screenCache = new Map()
const screenRoot = (s) => { if (!screenCache.has(s)) screenCache.set(s, JSON.parse(readFileSync(join(OUT, 'screens', s + '.json'), 'utf8')).root); return screenCache.get(s) }
function seg(n, s) { const m = /^(.*)\[(\d+)\]$/.exec(s); const nm = m ? m[1] : s, k = m ? +m[2] : 0; return (n.ch || []).filter(c => c.n === nm)[k] || null }
function nodeAt(screen, path) { let n = screenRoot(screen), p = null; for (const s of path) { p = n; n = seg(n, s); if (!n) return [null, null] } return [n, p] }
// duyệt con cháu, trả [đường dẫn tương đối, node]
function descend(d, pre = '', out = []) {
  const cnt = {}
  for (const c of d.ch || []) { const k = cnt[c.n] = (cnt[c.n] ?? -1) + 1; const p = (pre ? pre + '/' : '') + (k ? `${c.n}[${k}]` : c.n); out.push([p, c]); descend(c, p, out) }
  return out
}
function fontPx(g) { return Math.round((g.best && g.fsu > 0 ? g.fsu / (g.sf || 1) : g.fsb) * (g.sy || 1) * 100) / 100 }
const getf = (o, path) => path.split('.').reduce((a, k) => (a == null ? a : a[k]), o)
const stripRich = (s) => s.replace(/<\/?(b|i|size(=[^>]*)?|color(=[^>]*)?|material(=[^>]*)?|quad[^>]*)>/gi, '')
const asPath = (p) => Array.isArray(p) ? p : p.split('/')
const BUILTIN = (name) => name === 'Text' || name.startsWith('Icon-')
// Button lồng (component dựng bằng build_components.js, không có spec): tính như luật swap nút —
// màu tấm nền theo SPRITE thật của lớp btn, Shine theo shine_mask, nhãn = Text lồng (chữ + Style + kiểu chữ Unity)
const BTN_COLOR = ((CFG.rules || {}).button || {}).colorByPrefab || {}
const BTN_SHA = ((CFG.rules || {}).button || {}).colorBySha || {}
function buttonItem(d, P) {
  const R = reg['Button'] || {}
  const out = { props: {}, nested: [], text: [], vis: [], check: [] }
  const bc = (d.ch || []).find(c => c.n === 'btn_container'); if (!bc) return out
  const btn = (bc.ch || []).find(c => c.n === 'btn'); const g = (btn && btn.g) || {}
  const color = BTN_SHA[(g.sha || '').slice(0, 10)] || BTN_COLOR[base(d.pf)] || 'Default'
  const lab = (bc.ch || []).find(c => c.n === 'label'); const hasShine = (bc.ch || []).some(c => c.n === 'shine_mask')
  const self = { layer: P.endsWith('/') ? P.slice(0, -1) : P, props: {} }
  if (R.shineKey) self.props[R.shineKey] = hasShine
  if (R.labelKey) self.props[R.labelKey] = !!(lab && !lab.hid && lab.g && lab.g.t === 'txt')
  out.nested.push(self, { layer: P + 'btn_container/plate', variant: { Color: color } })
  if (lab && lab.g && lab.g.t === 'txt') {
    const lg = lab.g
    out.nested.push({ layer: P + 'btn_container/label', text: lg.s, variant: { Style: STYLE[base(lab.pf)] || 'Plain' } })
    out.text.push({ layer: P + 'btn_container/label', fontSize: fontPx(lg), g: { c: lg.c, fx: lg.fx, al: lg.al }, ink: lg.ink, raw: /<color/i.test(lg.s || '') ? lg.s : undefined })
  }
  if (g.c && /00$/i.test(g.c)) out.vis.push({ layer: P + 'btn_container/plate/btn', visible: false })
  return out
}

const reg = loadRegistry()
const ICON_BY_SRC = (() => {
  const m = new Map(); const f = join(HERE, 'icons', 'manifest.json')
  if (!existsSync(f)) return m
  for (const sec of JSON.parse(readFileSync(f, 'utf8')).sections || []) for (const st of sec.sets || []) for (const v of st.variants || [])
    if (v.src) { const p0 = v.src.split(String.fromCharCode(92)).join('/'); const ix = p0.indexOf('Assets/'); m.set(ix >= 0 ? p0.slice(ix) : p0, { set: st.name, type: v.name }) }
  return m
})()

// ---------- ngữ cảnh từng spec (spec chính + spec của component lồng) ----------
const CTX = new Map()
function ctxOf(sp) {
  if (CTX.has(sp.name)) return CTX.get(sp.name)
  const of = typeof sp.occurrences === 'string' ? JSON.parse(readFileSync(join(HERE, sp.occurrences), 'utf8')) : { occurrences: sp.occurrences || [] }
  const mode = sp.mode || of.mode || 'replace'
  const tpl = sp.template || of.template
  const idx = new Map(of.occurrences.map(o => [o.screen + '|' + asPath(o.path).join('/'), o]))
  const c = { spec: sp, occFile: of, mode, tpl, idx, tplHidden: new Set(), bgLayers: sp.bgLayers || (Array.isArray(of.bgLayers) ? of.bgLayers : []) }
  CTX.set(sp.name, c)
  // lớp ẩn trong mẫu (main dựng từ mẫu nên cũng ẩn) — đường dẫn theo tên trong main
  if (tpl && tpl.screen) {
    const [tn, tparent] = nodeAt(tpl.screen, asPath(tpl.path))
    if (tn) {
      const rels = mode === 'group'
        ? (tpl.members || sp.members || []).map(nm => seg(tparent, nm)).filter(Boolean).flatMap(m => [[m.n, m], ...descend(m, m.n)])
        : descend(tn)
      for (const [p, d] of rels) if (d.hid) c.tplHidden.add(p)
    }
  }
  return c
}
function ctxByName(name) {
  if (CTX.has(name)) return CTX.get(name)
  const f = join(HERE, 'specs', name + '.json')
  if (!existsSync(f)) return null
  const c = ctxOf(JSON.parse(readFileSync(f, 'utf8')))
  // chỗ dùng trên frame runtime (rt_occ.py): instance lồng tra được biến thể / props theo đúng màn runtime
  const rf = join(HERE, 'specs', name + '.rt.occ.json')
  if (existsSync(rf)) for (const o of JSON.parse(readFileSync(rf, 'utf8')).occurrences) { const k = o.screen + '|' + asPath(o.path).join('/'); if (!c.idx.has(k)) c.idx.set(k, o) }
  return c
}
function mapPath(c, o, p) {
  const rules = [...((c.spec.layerMapByKind || {})[o && o.frameKind] || []), ...(c.spec.layerMap || [])]
  for (const [re, to] of rules) { const R = new RegExp(re); if (R.test(p)) return to == null ? null : p.replace(R, to) }
  return p
}
function variantOf(c, o) {
  const vf = c.spec.variantFrom
  if (vf) { const raw = getf(o, vf.from); const v = vf.map && raw != null && vf.map[raw] != null ? vf.map[raw] : raw; return v != null ? { [vf.prop]: v } : null }
  return o.variant || null
}

// tìm variant khớp mọi cặp prop=giá trị có trong tên variant (bỏ qua prop không có trong set)
function pickVariant(Rr, v) {
  const vs = Rr && Rr.variants ? Object.entries(Rr.variants) : []
  if (!vs.length) return Rr ? Rr.id : null
  if (!v) return vs[0][1]
  const parse = (nm) => Object.fromEntries(nm.split(',').map(x => x.trim().split('=')).filter(x => x.length === 2))
  const hit = vs.find(([nm]) => { const m = parse(nm); return Object.entries(v).every(([k, val]) => !(k in m) || m[k] === String(val)) })
  return hit ? hit[1] : null
}
const ctx0 = ctxOf(spec)
const occFile = ctx0.occFile
// bỏ chỗ đã nằm trong instance cha (coveredBy) và chỗ lệch main (keepFlat); lọc màn gốc / trạng thái
const occsAll = occFile.occurrences.filter(o => !opt('screens') || opt('screens').split(',').includes(o.screen))
  .filter(o => !(flag('base-only') && o.screen.includes('@')) && !(flag('states-only') && !o.screen.includes('@')))
const occs = occsAll.filter(o => !o.coveredBy && !o.keepFlat)
const occSkipped = { coveredBy: occsAll.filter(o => o.coveredBy).length, keepFlat: occsAll.filter(o => !o.coveredBy && o.keepFlat).length }
const mode = ctx0.mode
const tpl = ctx0.tpl

// --dry: không mở bridge (soát item offline lúc bridge kẹt), --dump <file>: ghi toàn bộ item ra file
const client = flag('dry') ? { close() {} } : await openBridge()
try {
  // id icon: Icon-Set → { 'Type=x': id }
  const iconState = existsSync(join(HERE, 'icons', 'state.json')) ? JSON.parse(readFileSync(join(HERE, 'icons', 'state.json'), 'utf8')) : { sets: {} }
  let iconIds = {}
  const needIcons = (sp) => (sp.props || []).some(p => p.type === 'INSTANCE_SWAP') || (sp.nested || []).some(n => n.component.startsWith('Icon-') || (!BUILTIN(n.component) && ctxByName(n.component) && needIcons(ctxByName(n.component).spec)))
  if (needIcons(spec) && !flag('dry')) {
    iconIds = await evalCall(client, `const out = {}; for (const [n, id] of Object.entries(args.sets)) { const s = await figma.getNodeByIdAsync(id); if (s) { out[n] = { id: s.id }; for (const v of s.children) out[n][v.name] = v.id; } } return out`, { sets: iconState.sets }, 'read icon variant ids')
  }
  const resolveComp = (name, d, variant) => {
    if (name === 'Text') { const st = STYLE[base(d && d.pf)] || 'Plain'; return reg['Text'].variants['Style=' + st] }
    if (name.startsWith('Icon-')) { const [set, type] = name.split('/'); return iconIds[set] && iconIds[set]['Type=' + type] }
    const r = reg[name]; if (!r) throw new Error('chưa có component ' + name)
    if (variant && r.variants && r.variants[variant]) return r.variants[variant]
    return r.variants && Object.keys(r.variants).length ? Object.values(r.variants)[0] : r.id
  }
  // ---------- 1) dựng main ----------
  if (!flag('swap-only') && !flag('dry')) {
    const variantDefs = spec.variants ? Object.entries(spec.variants.templates).map(([value, t]) => ({ prop: spec.variants.prop, value, t })) : [{ t: tpl }]
    const variants = []
    const hashes = new Set()
    for (const v of variantDefs) {
      const tp = asPath(v.t.path)
      const [node, parent] = nodeAt(v.t.screen, tp)
      if (!node) throw new Error('không thấy template ' + v.t.screen + ' ' + tp.join('/'))
      const entry = { prop: v.prop, value: v.value, node, bgLayers: v.t.bgLayers || ctx0.bgLayers }
      if (mode === 'group') entry.members = (v.t.members || spec.members).map(nm => seg(parent, nm))
      variants.push(entry)
      collectHashes(mode === 'group' ? { ch: entry.members } : node, hashes)
    }
    await ensureImages(client, hashes, spec.name)
    const nested = (spec.nested || []).map(n => {
      const first = n.layers ? n.layers[0] : n.layer
      const d0 = variants[0].node && (mode === 'group'
        ? variants[0].members.flatMap(m => [[m.n, m], ...descend(m, m.n)])
        : descend(variants[0].node)).find(([p]) => p === first)
      // Text lồng: Style + chữ mặc định theo mẫu của TỪNG variant (không lấy chung theo variant đầu)
      const perVariant = {}
      if (n.component === 'Text' && variants.length > 1) for (const v of variants) {
        if (!v.prop) continue
        const dv = (mode === 'group' ? v.members.flatMap(m => [[m.n, m], ...descend(m, m.n)]) : descend(v.node)).find(([p]) => p === first)
        if (dv) perVariant[v.prop + '=' + v.value] = { component: resolveComp('Text', dv[1]), text: n.text != null ? n.text : (dv[1].g && dv[1].g.s != null ? dv[1].g.s : undefined) }
      }
      return { layer: n.layer, layers: n.layers, name: n.name, component: resolveComp(n.component, d0 && d0[1], n.variant), expose: n.expose !== false, props: n.props, perVariant, fit: n.fit,
        text: n.text != null ? n.text : (n.component === 'Text' && d0 && d0[1].g && d0[1].g.s != null ? d0[1].g.s : undefined) }
    })
    const props = (spec.props || []).map(p => ({ name: p.name, type: p.type, layer: p.layer, default: p.type === 'INSTANCE_SWAP' ? resolveComp(p.default) : p.default,
      preferredSets: (p.preferredSets || []).map(s => iconIds[s] ? iconIds[s].id : (reg[s] && reg[s].id)).filter(Boolean) }))
    // description bắt buộc (components.md §5: là gì · Variant · Lồng · Unity) — thiếu thì vẫn dựng nhưng báo, nghiệm thu sẽ bắt
    if (!(spec.description || '').trim()) console.error(`! ${spec.name}: spec thiếu description (mẫu "<là gì, ở màn nào>. Variant: …. Lồng: …. Unity: …")`)
    const r = await evalCall(client, evalCode('comp_make.js'), { pageId: (CFG.figma.pages && CFG.figma.pages.components) || '1:2', section: spec.section, name: spec.name, mode, description: spec.description, force: flag('force'), grow: flag('grow'), variants, nested, props, constraints: spec.constraints },
      'make component ' + spec.name, 300000, true)
    const entry = { [spec.name]: { id: r.id, type: r.type, variants: r.variants, props: r.propsAll, propKeys: r.props || (reg[spec.name] && reg[spec.name].propKeys) || {} } }
    writeFileSync(join(REGD, spec.name + '.json'), JSON.stringify(entry, null, 1))
    Object.assign(reg, entry)
    console.log(JSON.stringify({ make: spec.name, id: r.id, reused: !!r.reused, grown: r.grown || [], variants: Object.keys(r.variants || {}).length, props: r.propsAll, warnings: r.warnings }))
  }
  if (flag('make-only')) process.exit(0)

  // ---------- 2) đổi chỗ dùng ----------
  const warn = []
  // tính property / override cho 1 instance của component (ctx) từ các node Unity của chỗ dùng.
  // srcNodes: [node] (replace/background) hoặc các member (group); prefix: đường dẫn instance này trong instance gốc ('' = gốc).
  function makeItem(c, screen, o, srcNodes, absBase, prefix) {
    const R = reg[c.spec.name]
    if (!R) throw new Error('chưa có component ' + c.spec.name + ' trong registry')
    const propKey = (name) => Object.keys(R.props || {}).find(k => k === name || k.startsWith(name + '#'))
    const sp = c.spec
    const nestedText = new Set((sp.nested || []).filter(n => n.component === 'Text').map(n => n.layer))
    const nestedReg = (sp.nested || []).filter(n => !BUILTIN(n.component))
    const boolLayers = new Map((sp.props || []).filter(p => p.type === 'BOOLEAN').map(p => [p.layer, p.name]))
    const textPropLayers = new Map((sp.props || []).filter(p => p.type === 'TEXT').map(p => [p.layer, p.name]))
    const bg = o && Array.isArray(o.bgLayers) ? o.bgLayers : c.bgLayers
    const out = { props: {}, nested: [], text: [], vis: [], check: [], img: [], flat: [] }
    // property cấp component (BOOLEAN / VARIANT-less / INSTANCE_SWAP) từ danh sách chỗ dùng
    // INSTANCE_SWAP: ưu tiên sprite thật của layer (màn runtime: icon do game gán lúc chạy), rồi mới tới props của danh sách chỗ dùng
    const relsAll = c.mode === 'group' ? srcNodes.flatMap(m => [[m.n, m], ...descend(m, m.n)]) : descend(srcNodes[0])
    for (const p of (sp.props || []).filter(p => p.type === 'INSTANCE_SWAP')) {
      const hit = relsAll.find(([q]) => mapPath(c, o, q) === p.layer)
      const spath = hit && hit[1].g && hit[1].g.sp
      const ic = spath && ICON_BY_SRC.get(spath)
      const k = propKey(p.name)
      if (ic && k) { const id = iconIds[ic.set] && iconIds[ic.set]['Type=' + ic.type]; if (id) out.props[k] = id }
    }
    for (const [pn, val] of Object.entries((o && o.props) || {})) {
      const k = propKey(pn); if (!k) continue
      const def = (sp.props || []).find(p => p.name === pn)
      if (def && def.type === 'INSTANCE_SWAP') { if (out.props[k]) continue; const id = val && val.set && iconIds[val.set] && iconIds[val.set]['Type=' + val.type]; if (id) out.props[k] = id; else warn.push(`${screen} ${sp.name}.${pn}: không thấy icon ${JSON.stringify(val)}`) }
      else if (def && def.type === 'BOOLEAN') out.props[k] = !!val
    }
    const rels = c.mode === 'group' ? srcNodes.flatMap(m => [[m.n, m], ...descend(m, m.n)]) : descend(srcNodes[0])
    const inBg = (p) => c.mode !== 'background' || bg.some(b => p === b || p.startsWith(b + '/'))
    const buckets = new Map()  // nested đã đăng ký → [{ p (tên main), d, abs }]
    const hidPre = []          // node đang ẩn (Unity) → con cháu không đem so vị trí (Unity xếp lại / giữ toạ độ cũ của node tắt)
    for (const [pOcc, d0] of rels) {
      if (!inBg(pOcc)) continue
      const underHid = hidPre.some(h => pOcc.startsWith(h + '/'))
      if (d0.hid && !underHid) hidPre.push(pOcc)
      const d = underHid && !d0.hid ? Object.assign({}, d0, { hidUp: 1 }) : d0
      const p = mapPath(c, o, pOcc)
      if (p == null) continue
      const ns = nestedReg.find(n => n.layers ? n.layers.includes(p.split('/')[0]) : (p === n.layer || p.startsWith(n.layer + '/')))
      // BOOLEAN gắn vào chính layer instance lồng (vd tag "Tomorrow" của Check-In-Day) — lấy ẩn/hiện từ node thật
      if (ns && boolLayers.has(p)) { const k = propKey(boolLayers.get(p)); if (k && out.props[k] == null) out.props[k] = !d.hid }
      if (ns) {
        const top = ns.layers ? !p.includes('/') : p === ns.layer
        if (top) { if (!buckets.has(ns)) buckets.set(ns, []); buckets.get(ns).push({ d, abs: absBase.concat(pOcc.split('/')) }) }
        // ẩn / hiện của CHÍNH instance lồng theo node thật (vd ô quái bỏ trống trong hàng sóng) — BOOLEAN gắn ở đây thì đã lo ở trên
        if (top && !ns.layers && !boolLayers.has(p)) out.vis.push({ layer: prefix + p, visible: !d.hid && d.op !== 0 })
        continue
      }
      const L = prefix + p
      const g = d.g || {}
      if (g.t === 'txt') {
        const ovr = { layer: L, fontSize: fontPx(g), g: { c: g.c, fx: g.fx, al: g.al } }
        // chữ nhiều dòng: khoảng dòng thật của Unity (main chỉ có nếu chữ MẪU nhiều dòng → instance khác số dòng lệch vài px)
        if ((g.lc || 1) > 1 && g.lh && g.lh.length) { const s = g.lh.slice().sort((a, b) => a - b); ovr.lh = s[Math.floor(s.length / 2)] }   // như makeText (fig_lib)
        if (/<(color|size)/i.test(g.s || '')) { ovr.raw = g.s; ovr.scale = g.sy || 1 }   // rich text: chữ sạch + tô màu từng đoạn (comp_swap)
        if (nestedText.has(p)) out.nested.push({ layer: L, text: g.s, variant: { Style: STYLE[base(d.pf)] || 'Plain' } })
        else if (textPropLayers.has(p)) { const k = propKey(textPropLayers.get(p)); const s = stripRich(g.s || ''); if (k) out.props[k] = s.length ? s : ' ' }
        else ovr.text = g.s
        out.text.push(ovr)
      }
      // ảnh lúc chạy khác main (sprite đổi / tô màu lúc chạy, vd ribbon Thua nhuộm trầm): comp_swap chỉ override khi khác fill của variant
      // lớp bake: ảnh trên Figma là ảnh bake (khác sprite gốc); pa = preserveAspect (FIT khi thay lớp tô đặc)
      if (g.sha && g.t !== 'txt' && g.mode !== 'tiled' && !d.hid) out.img.push({ layer: L, sha: g.mode === 'bake' && g.bake ? g.bake.sha : g.sha, c: g.mode === 'bake' ? undefined : g.c, pa: g.pa ? 1 : undefined, sl: g.mode === 'sliced' ? 1 : undefined })
      if (boolLayers.has(p)) { const k = propKey(boolLayers.get(p)); if (k && out.props[k] == null) out.props[k] = !d.hid }
      // ảnh cỡ 0 (vd fill thanh tiến độ ở giá trị 0) = không thấy trên màn → ẩn trên instance
      // + lớp CanvasGroup alpha 0 và ảnh màu alpha 0 (đuôi 00) cũng là không thấy
      // Ảnh trong suốt / cỡ 0 / fill 0 chỉ làm LÁ vô hình: khung có con (vd node nút có ảnh vùng bấm alpha 0) vẫn hiện, ẩn nó là ẩn cả nút
      // (2026-10-07: hàng Daily Gift mất nút Claim / Watch). CanvasGroup alpha 0 thì ẩn cả cây — đúng như Unity.
      else {
        const leafG = !(d.ch && d.ch.length) && g.t !== 'txt'
        out.vis.push({ layer: L, visible: !d.hid && d.op !== 0 && !(leafG && g.c && /00$/i.test(g.c)) && !(leafG && g.sha && (d.w < 0.5 || d.h < 0.5))
          && !(leafG && g.fill && g.fill.a <= 0.001) })   // comp_swap chỉ đặt khi khác variant đang dùng; Image.Filled fillAmount 0 = không thấy
      }
      // Image.Filled dở (0 < fillAmount < 1): instance không chỉnh được độ dài lớp con → giữ chỗ dùng ở lớp phẳng cho đúng hình
      if (g.t !== 'txt' && g.fill && g.fill.a > 0.001 && g.fill.a < 0.999 && !d.hid) out.flat.push(L + ' fill ' + Math.round(g.fill.a * 100) + '%')
      const cr = c.spec.checkRects && c.spec.checkRects[p] && getf(o, c.spec.checkRects[p])
      if (cr) out.check.push({ layer: L, rect: cr })
      else if (!d.hid && !d.hidUp && d.w > 4 && d.h > 4 && d.r == null && !(g.t === 'txt')) out.check.push({ layer: L, rect: [d.x, d.y, d.w, d.h] })
    }
    // BOOLEAN có lớp mà chỗ dùng KHÔNG có lớp đó (prefab biến thể bỏ lớp, vd thẻ Card Detail không có nhãn cấp) → tắt
    for (const [layer, pn] of boolLayers) {
      const k = propKey(pn); if (!k || out.props[k] != null) continue
      if (!rels.some(([q]) => mapPath(c, o, q) === layer)) out.props[k] = false
    }
    // instance con đã đăng ký: tính đệ quy theo spec của nó
    for (const [ns, list] of buckets) {
      const nsName = ns.layers ? (ns.name || ns.layers[0]) : ns.layer
      if (ns.component === 'Button' && !ctxByName('Button') && !ns.layers) {
        const sub = buttonItem(list[0].d, prefix + nsName + '/')
        out.nested.push(...sub.nested); out.text.push(...sub.text); out.vis.push(...sub.vis)
        continue
      }
      const cn = ctxByName(ns.component)
      if (!cn) { warn.push(`${screen} ${sp.name}: thiếu specs/${ns.component}.json → instance con giữ mặc định`); continue }
      const first = list[0]
      if (!ns.layers && (first.d.hid || first.d.hidUp)) continue   // instance lồng đang ẩn: chỉ cần ẩn nó (đã đặt ở vis), không tính override / so vị trí con
      const so = cn.idx.get(screen + '|' + first.abs.join('/')) || { screen, path: first.abs, props: {} }
      if (!cn.idx.has(screen + '|' + first.abs.join('/'))) warn.push(`${screen} ${sp.name}/${nsName}: không có chỗ dùng ${ns.component} cho ${first.abs.slice(-2).join('/')} → icon/biến thể giữ mặc định`)
      const sub = makeItem(cn, screen, so, list.map(x => x.d), cn.mode === 'group' ? first.abs.slice(0, -1) : first.abs, prefix + nsName + '/')
      const v = variantOf(cn, so)
      const entry = { layer: prefix + nsName, props: sub.props }
      if (v) entry.variant = v
      out.nested.push(entry, ...sub.nested)
      out.text.push(...sub.text); out.vis.push(...sub.vis); out.check.push(...sub.check); out.img.push(...sub.img); out.flat.push(...sub.flat)
    }
    return out
  }

  const R = reg[spec.name]
  const byScreen = new Map()
  const keptFlat = []
  for (const o of occs) {
    const path = asPath(o.path)
    const [node, parent] = nodeAt(o.screen, path)
    if (!node) { console.error('không thấy ' + o.screen + ' ' + path.join('/')); continue }
    const v = variantOf(ctx0, o)
    const comp = pickVariant(R, v)
    if (!comp) { console.error('thiếu variant ' + JSON.stringify(v) + ' cho ' + o.screen + ' ' + path.join('/')); continue }
    const ms = mode === 'group' ? (o.members || spec.members).map(nm => seg(parent, nm)).filter(Boolean) : null
    let rect
    const rf = spec.rectFrom && getf(o, spec.rectFrom)
    const ref = mode === 'background' ? node : parent
    if (rf) rect = [rf[0] - ref.x, rf[1] - ref.y, rf[2], rf[3]]
    else if (mode === 'group') {
      const x0 = Math.min(...ms.map(m => m.x)), y0 = Math.min(...ms.map(m => m.y))
      rect = [x0 - parent.x, y0 - parent.y, Math.max(...ms.map(m => m.x + m.w)) - x0, Math.max(...ms.map(m => m.y + m.h)) - y0]
    } else if (mode === 'background') rect = [0, 0, node.w, node.h]
    else rect = [node.x - parent.x, node.y - parent.y, node.w, node.h]
    // node xoay: khung = kích thước thật (rw × rh), đặt theo tâm + góc (giống fig_lib.absOf/place)
    let rot = null
    if (mode === 'replace' && node.r != null && node.rw != null && !rf) { rect = [0, 0, node.rw, node.rh]; rot = { th: node.r, cx: node.cx - parent.x, cy: node.cy - parent.y } }
    const absBase = mode === 'group' ? path.slice(0, -1) : path
    const item = makeItem(ctx0, o.screen, o, mode === 'group' ? ms : [node], absBase, '')
    if (item.flat.length) { keptFlat.push(o.screen + ' ' + path.slice(-2).join('/') + ': ' + item.flat.slice(0, 2).join(', ')); continue }
    const it = { mode, path, comp, rect, members: o.members || spec.members, bgLayers: Array.isArray(o.bgLayers) ? o.bgLayers : ctx0.bgLayers, ...item }
    const k = spec.scaleFrom && getf(o, spec.scaleFrom)
    if (k && Math.abs(k - 1) > 1e-3) it.scale = k
    if (o.insertIndex != null) it.insertIndex = o.insertIndex
    if (rot) it.rot = rot
    if (o.tol) it.tol = o.tol   // dung sai riêng chỗ dùng (vd lớp đang nảy giữa hoạt ảnh lúc chụp), có ghi lý do ở o.tolWhy
    if (!byScreen.has(o.screen)) byScreen.set(o.screen, [])
    byScreen.get(o.screen).push(it)
  }
  if (warn.length) console.error(warn.slice(0, 20).join('\n') + (warn.length > 20 ? `\n… +${warn.length - 20} cảnh báo` : ''))
  if (keptFlat.length) console.error('giữ phẳng (Image.Filled dở): ' + keptFlat.slice(0, 8).join(' | ') + (keptFlat.length > 8 ? ' … +' + (keptFlat.length - 8) : ''))
  if (flag('dry') && opt('dump')) writeFileSync(opt('dump'), JSON.stringify(Object.fromEntries(byScreen), null, 1))
  const code = evalCode('comp_swap.js')
  const report = []
  for (const [screen, items] of byScreen) {
    const L = layout.screens[screen]
    if (!L) { report.push({ screen, error: 'không có trong layout' }); continue }
    if (flag('dry')) { report.push({ screen, items: items.length, sample: flag('verbose') ? items[0] : undefined }); continue }
    const r = await evalCall(client, code, { frameName: L.frameName, frameId: frameIdOf(screen), pageId: pageOf(L), tol: spec.tol || 4, items, reapply: flag('reapply') }, `swap ${items.length} ${spec.name} in ${screen}`, 300000, true)
    report.push({ screen, items: items.length, swapped: r.swapped.length, reverted: r.reverted, missing: r.missing, skipped: r.skipped.length, failed: r.failed, warn: (r.warn || []).length ? r.warn : undefined })
    if ((r.warn || []).length) console.error(screen + ' cảnh báo swap: ' + r.warn.slice(0, 5).join(' | ') + (r.warn.length > 5 ? ' … +' + (r.warn.length - 5) : ''))
  }
  const tot = report.reduce((a, r) => ({ items: a.items + (r.items || 0), swapped: a.swapped + (r.swapped || 0), reverted: a.reverted + ((r.reverted || []).length) }), { items: 0, swapped: 0, reverted: 0 })
  const repFile = join(OUT, 'components', 'reg', spec.name + '.swap.json')
  if (!flag('dry')) {
    const prev = existsSync(repFile) ? JSON.parse(readFileSync(repFile, 'utf8')) : []
    const merged = new Map(prev.map(r => [r.screen, r]))
    for (const r of report) {
      const p = merged.get(r.screen)
      // chạy lại: chỗ đã swap giờ là "skipped" → giữ số swapped của lần trước
      if (p && !r.error && (r.swapped || 0) === 0 && (r.skipped || 0) > 0 && (p.swapped || 0) > 0) merged.set(r.screen, Object.assign({}, r, { swapped: p.swapped, skipped: r.skipped - Math.min(r.skipped, p.swapped), rerun: true }))
      else merged.set(r.screen, r)
    }
    writeFileSync(repFile, JSON.stringify([...merged.values()], null, 1))
  }
  console.log(JSON.stringify({ swap: spec.name, ...tot, skippedOcc: occSkipped, warnings: warn.length,
    perScreen: report.map(r => ({ screen: r.screen, items: r.items || 0, swapped: r.swapped || 0, reverted: (r.reverted || []).length, missing: (r.missing || []).length, failed: (r.failed || []).length, revertedWhy: (r.reverted || []).slice(0, 8) })),
    keptFlat: keptFlat.slice(0, 20), problems: report.filter(r => (r.reverted || []).length || (r.missing || []).length || (r.failed || []).length || r.error).slice(0, 12), sample: flag('verbose') ? report.slice(0, 2) : undefined }, null, 1))
} finally { client.close() }
