// tidy_components.mjs [--apply] [--sections <file.json>] — sắp lại page UI Components theo references/components.md §5.
// Mặc định CHẠY THỬ: in kế hoạch (section nào ở tầng nào, item nào chuyển section, cỡ section, số set xếp lại lưới), không ghi gì.
// --apply: chỉ đổi VỊ TRÍ / CỠ (section, item, variant trong set) và — nếu có bảng — chuyển component sang section khác (appendChild).
// Không đổi tên, không xoá, không đụng nội dung component; id giữ nguyên nên instance / registry không ảnh hưởng.
// Bảng chuyển section (tuỳ chọn): <data>/adapter/sections.json = { "<Tên component>": "<Tên section>" }; tuỳ chọn ghi lại trường
// `section` trong specs/<Tên>.json khớp tên (cờ --update-specs).
// Bố cục: tầng trên = section nền tảng (FOUNDATION), tầng dưới = section tính năng theo thứ tự page Screens; giữa section 120;
// trong section lề 60, item cách 60 theo cột (cột mới khi quá COL_MAX); trong set padding 40, gap 40, lưới theo trục variant.
import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { DATA, OUT, CFG, openBridge, evalCall } from './bridge_util.mjs'

const argv = process.argv.slice(2)
if (argv.includes('--help')) { console.log(readFileSync(new URL(import.meta.url), 'utf8').split('\n').slice(0, 9).join('\n')); process.exit(0) }
const APPLY = argv.includes('--apply')
const si = argv.indexOf('--sections')
const secFile = si >= 0 ? argv[si + 1] : join(DATA, 'adapter', 'sections.json')
const moves = existsSync(secFile) ? JSON.parse(readFileSync(secFile, 'utf8')) : {}
const T = Object.assign({
  foundation: ['Text', 'Button', 'Currency', 'Popup', 'Tag & Badge', 'Progress', 'Reward', 'Tab'],
  features: ['Main Menu', 'Battle', 'Dungeon', 'Relic & Boon', 'Deck & Card', 'Gacha', 'Frog', 'Daily & Quest', 'Store & Offer',
    'Social & Account', 'Tutorial', 'System'],
  sectionGap: 120, tierGap: 400, margin: 60, itemGap: 60, setPad: 40, setGap: 40, colMax: 3200,
}, (CFG.tidy || {}))
const pageId = CFG.figma.pages && CFG.figma.pages.components
if (!pageId) { console.error('thiếu figma.pages.components trong u2f.config.json'); process.exit(2) }

const CODE = `
const T = args.T, APPLY = args.apply, MOVES = args.moves
const page = await figma.getNodeByIdAsync(args.pageId); await page.loadAsync()
const plan = { moved: [], created: [], sections: [], sets: 0, variantsMoved: 0, unknownSections: [] }
const secByName = {}
for (const s of page.children) if (s.type === 'SECTION') secByName[s.name] = s
const isMain = (n) => n.type === 'COMPONENT_SET' || n.type === 'COMPONENT'
// 1) chuyển section theo bảng
const allMains = page.findAll((n) => n.type === 'COMPONENT_SET' || (n.type === 'COMPONENT' && n.parent.type !== 'COMPONENT_SET'))
for (const m of allMains) {
  const want = MOVES[m.name]; if (!want) continue
  let cur = null; for (let p = m.parent; p && p.type !== 'PAGE'; p = p.parent) if (p.type === 'SECTION') { cur = p; break }
  if (cur && cur.name === want) continue
  plan.moved.push(m.name + ': ' + (cur ? cur.name : '(ngoài section)') + ' → ' + want)
  if (APPLY) {
    let dst = secByName[want]
    if (!dst) { dst = figma.createSection(); page.appendChild(dst); dst.name = want; secByName[want] = dst; plan.created.push(want) }
    dst.appendChild(m)
  } else if (!secByName[want]) plan.created.push(want)
}
// 2) lưới variant trong set: trục 1 = cột, các trục còn lại gộp = hàng
function gridSet(set) {
  const defs = set.componentPropertyDefinitions || {}
  const axes = Object.entries(defs).filter(([, d]) => d.type === 'VARIANT').map(([k, d]) => ({ k, opts: d.variantOptions || [] }))
  const kids = set.children.filter((c) => c.type === 'COMPONENT')
  if (!kids.length) return
  const val = (c, k) => (c.variantProperties || {})[k]
  const cols = axes[0] ? axes[0].opts : ['_']
  const rowKey = (c) => axes.slice(1).map((a) => val(c, a.k)).join(' · ')
  const rows = [...new Set(kids.map(rowKey))]
  const cw = {}, rh = {}
  for (const c of kids) { const ci = axes[0] ? cols.indexOf(val(c, axes[0].k)) : 0, ri = rows.indexOf(rowKey(c)); cw[ci] = Math.max(cw[ci] || 0, c.width); rh[ri] = Math.max(rh[ri] || 0, c.height) }
  const cx = [], ry = []
  let x = T.setPad; for (let i = 0; i < cols.length; i++) { cx[i] = x; x += (cw[i] || 0) + (cw[i] ? T.setGap : 0) }
  let y = T.setPad; for (let i = 0; i < rows.length; i++) { ry[i] = y; y += (rh[i] || 0) + T.setGap }
  let moved = 0
  for (const c of kids) {
    const ci = axes[0] ? Math.max(0, cols.indexOf(val(c, axes[0].k))) : 0, ri = Math.max(0, rows.indexOf(rowKey(c)))
    if (Math.round(c.x) !== Math.round(cx[ci]) || Math.round(c.y) !== Math.round(ry[ri])) { moved++; if (APPLY) { c.x = cx[ci]; c.y = ry[ri] } }
  }
  const W = x - T.setGap + T.setPad, Hh = y - T.setGap + T.setPad
  plan.sets++; plan.variantsMoved += moved
  if (APPLY) set.resizeWithoutConstraints(Math.max(W, 1), Math.max(Hh, 1))
}
for (const s of page.findAll((n) => n.type === 'COMPONENT_SET')) gridSet(s)
// 3) xếp item trong từng section theo cột, rồi xếp section theo 2 tầng
const order = (name) => { const a = T.foundation.indexOf(name); if (a >= 0) return [0, a]; const b = T.features.indexOf(name); if (b >= 0) return [1, b]; return [1, 999] }
const secs = page.children.filter((n) => n.type === 'SECTION').sort((a, b) => { const A = order(a.name), B = order(b.name); return A[0] - B[0] || A[1] - B[1] || a.name.localeCompare(b.name) })
for (const s of secs) if (order(s.name)[1] === 999) plan.unknownSections.push(s.name)
const size = {}
for (const s of secs) {
  const items = s.children.slice().sort((a, b) => (a.y - b.y) || (a.x - b.x))
  let x = T.margin, y = T.margin, colW = 0, maxH = 0
  for (const it of items) {
    if (y > T.margin && y + it.height > T.colMax) { x += colW + T.itemGap; y = T.margin; colW = 0 }
    if (APPLY) { it.x = x; it.y = y }
    y += it.height + T.itemGap; colW = Math.max(colW, it.width); maxH = Math.max(maxH, y - T.itemGap)
  }
  size[s.id] = { w: x + colW + T.margin, h: maxH + T.margin }
}
let tx = 0, ty = 0, tierH = [0, 0], tier = 0
for (const s of secs) {
  const t = order(s.name)[0]
  if (t !== tier) { tier = t; tx = 0; ty = tierH[0] + T.tierGap }
  const z = size[s.id]
  plan.sections.push(s.name + ' (' + (t ? 'tính năng' : 'nền tảng') + ') ' + Math.round(z.w) + '×' + Math.round(z.h) + ' @' + tx + ',' + ty + ' · ' + s.children.length + ' item')
  if (APPLY) { s.x = tx; s.y = ty; s.resizeWithoutConstraints(Math.max(z.w, 1), Math.max(z.h, 1)) }
  tx += z.w + T.sectionGap; tierH[t] = Math.max(tierH[t], ty + z.h)
}
return plan`

const client = await openBridge()
let plan
try { plan = await evalCall(client, CODE, { pageId, T, apply: APPLY, moves }, `u2f tidy components ${APPLY ? 'APPLY' : 'dry-run (read-only)'}`, 280000) }
finally { client.close() }
console.log(`${APPLY ? 'ĐÃ SẮP' : 'CHẠY THỬ (chưa đổi gì)'} — ${plan.sets} set (variant cần dời: ${plan.variantsMoved}) · ${plan.sections.length} section`)
for (const s of plan.sections) console.log('  ' + s)
if (plan.moved.length) { console.log('chuyển section:'); for (const m of plan.moved) console.log('  ' + m) }
if (plan.created.length) console.log('section mới: ' + plan.created.join(', '))
if (plan.unknownSections.length) console.log('section không thuộc danh sách (xếp cuối tầng dưới): ' + plan.unknownSections.join(', '))
if (APPLY && argv.includes('--update-specs')) {
  let n = 0
  for (const [name, sec] of Object.entries(moves)) {
    const p = join(DATA, 'specs', name + '.json'); if (!existsSync(p)) continue
    const sp = JSON.parse(readFileSync(p, 'utf8')); if (sp.section === sec) continue
    sp.section = sec; writeFileSync(p, JSON.stringify(sp, null, 1)); n++
  }
  console.log(`spec cập nhật section: ${n}`)
}
mkdirSync(join(OUT, 'u2f'), { recursive: true })
writeFileSync(join(OUT, 'u2f', APPLY ? 'tidy.json' : 'tidy_dry.json'), JSON.stringify({ at: new Date().toISOString(), apply: APPLY, plan }, null, 1))
