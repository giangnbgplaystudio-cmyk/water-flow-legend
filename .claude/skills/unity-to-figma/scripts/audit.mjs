// audit.mjs [key…] [--all] [--ex N] — NGHIỆM THU file Figma (CHỈ ĐỌC, không ghi gì lên Figma).
// Frame lấy theo id trong out/u2f/frames.json (không tìm theo tên); --all: thêm mọi frame cấp 1 trong section của page Screens.
// In bảng theo màn + mục component, ghi out/u2f/audit.json (run / report đọc). Exit 0 = sạch, 1 = còn lỗi, 2 = lỗi chạy.
// Quy ước tên lấy ở u2f.config.json → audit.naming.{component, property} (regex); thiếu thì dùng mặc định bên dưới.
import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { SKILL, OUT, CFG, PAGE, openBridge, evalCall } from './bridge_util.mjs'

const argv = process.argv.slice(2)
if (argv.includes('--help')) { console.log(readFileSync(new URL(import.meta.url), 'utf8').split('\n').slice(0, 4).join('\n')); process.exit(0) }
const keysArg = argv.filter((a, i) => !a.startsWith('--') && !(i > 0 && argv[i - 1] === '--ex'))
const exi = argv.indexOf('--ex'); const maxEx = exi >= 0 ? +argv[exi + 1] : 3
const NAMING = Object.assign({
  component: '^(Icon-)?[A-Z][A-Za-z0-9]*(-[A-Z0-9][A-Za-z0-9]*)*(/[A-Z][A-Za-z0-9-]*)?$', // Pascal-Kebab, tuỳ chọn /Biến-thể
  property: '^[A-Z][A-Za-z0-9]*( [A-Za-z0-9%]+)*$',                                    // "State", "Show Label", "Shard Fill"
  layer: '^[A-Z][A-Za-z0-9]*(-[A-Za-z0-9]+)*$',                                         // "Row-Task-1", "Bg-Row", "Content" — không "_"
}, (CFG.audit && CFG.audit.naming) || {})

const framesPath = join(OUT, 'u2f', 'frames.json')
const known = existsSync(framesPath) ? JSON.parse(readFileSync(framesPath, 'utf8')) : {}
let frames = Object.entries(known).map(([key, v]) => ({ key, id: v.id }))
if (keysArg.length) frames = frames.filter((f) => keysArg.includes(f.key))
const pages = { screens: PAGE, components: CFG.figma.pages && CFG.figma.pages.components, icons: CFG.figma.pages && CFG.figma.pages.icons }

const client = await openBridge()
let res
try {
  if (argv.includes('--all')) {
    const ids = await evalCall(client, `const p = await figma.getNodeByIdAsync(args.page); await p.loadAsync()
      const out = []; for (const s of p.children) if (s.type === 'SECTION') for (const f of s.children) if (f.type === 'FRAME') out.push([f.id, f.name]); return out`,
    { page: PAGE }, 'u2f audit: list frames (read-only)', 60000)
    const have = new Set(frames.map((f) => f.id))
    for (const [id, name] of ids) if (!have.has(id)) frames.push({ key: '(frame) ' + name, id })
  }
  if (!frames.length) { console.error('không có frame nào để kiểm (frames.json trống / key không khớp)'); process.exit(2) }
  const code = readFileSync(join(SKILL, 'audit_eval.js'), 'utf8')
  res = await evalCall(client, code, { frames, pages, maxEx, naming: NAMING }, `u2f audit: ${frames.length} frame (read-only)`, 280000)
} finally { client.close() }

// ---- in bảng ----
const cnt = (o) => (o && (o.n ?? o.roots)) || 0
const bad = (r) => cnt(r.hidden) + cnt(r.opacity0) + cnt(r.invisible) + cnt(r.empty) + cnt(r.zero) + cnt(r.emptyText) + cnt(r.detached) + cnt(r.badName) + r.flat.length
let dirty = 0
console.log('màn | node (riêng/instance) | ẩn | α0 | vô hình | rỗng | cỡ0 | chữ rỗng | detach | tên sai | cụm phẳng | bọc instance')
for (const r of res.frames) {
  if (r.error) { console.log(`✗ ${r.key}: ${r.error}`); dirty++; continue }
  const b = bad(r); if (b) dirty++
  console.log(`${b ? '✗' : '✓'} ${r.key} | ${r.nodes} (${r.own}/${r.inInstances}) | ${r.hidden.roots}/${r.hidden.nodes} | ${cnt(r.opacity0)} | ${cnt(r.invisible)} | ${cnt(r.empty)} | ${cnt(r.zero)} | ${cnt(r.emptyText)} | ${cnt(r.detached)} | ${cnt(r.badName)} | ${r.flat.length} | ${r.wrapped.length}`)
  if (cnt(r.badName)) console.log(`     tên sai (vd): ${r.badName.ex.map((p) => p.split('/').pop()).join(', ')}`)
  for (const g of r.flat.slice(0, 6)) console.log(`     cụm phẳng: ${g.name} × ${g.count} (${g.w}x${g.h}) @ ${g.path.split('/').slice(-3).join('/')}`)
}
const c = res.components
const issues = ['dupNames', 'outsideSection', 'strayMains', 'unused', 'noDescription', 'badNames', 'badProps']
console.log(`component: ${c.sets} set + ${c.singles} lẻ` + issues.map((k) => ` · ${k} ${c[k].length}`).join(''))
for (const k of issues) for (const x of c[k].slice(0, 8)) console.log(`   ${k}: ${x}`)
const compBad = issues.reduce((s, k) => s + c[k].length, 0)
mkdirSync(join(OUT, 'u2f'), { recursive: true })
writeFileSync(join(OUT, 'u2f', 'audit.json'), JSON.stringify({ at: new Date().toISOString(), fileKey: CFG.figma.fileKey, naming: NAMING, ...res }, null, 1))
console.log(`→ out/u2f/audit.json · ${res.frames.length - dirty}/${res.frames.length} màn sạch · component ${compBad ? compBad + ' mục cần xem' : 'sạch'}`)
process.exit(dirty || compBad ? 1 : 0)
