// comp_base.mjs [--force Text,Btn-Plate,Button] — dựng component NỀN (chữ, nền nút, nút) trên page component (figma.pages.components)
// từ prefab template đã export đứng riêng (out/components/<prefab>.json — exporter, chế độ component).
// Định nghĩa ở cấu hình components.base của project:
//   text:   { name, prop, section, defaultText, description, variants: { <giá trị>: <prefab> } }
//   plate:  { name, prop, section, description, variants: { <giá trị>: <prefab> } }
//   button: { name, section, description, plateVariant: "Color=Green", textVariant: "Style=Stroke", defaultLabel }
//           (chỗ dùng mẫu = rules.button.templateOccurrence)
// Ghi out/components/registry.json (comp_run / swap đọc). Đã có thì bỏ qua (trừ --force).
// Khoá registry = VAI TRÒ cố định trong code ('Text' · 'Btn-Plate' · 'Button'); tên hiện trên Figma = cấu hình (`name`, lưu ở
// registry[vai trò].name) → đổi tên theo quy ước của file (vd Text-Template, Btn-Color, Btn-Container) không phải sửa code.
import { readFileSync, writeFileSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, CFG, openBridge, evalCall, evalCode, collectHashes, ensureImages } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const forceArg = argv.indexOf('--force') >= 0 ? argv[argv.indexOf('--force') + 1].split(',') : []
const PAGE = (CFG.figma.pages && CFG.figma.pages.components) || '1:2'
const B = (CFG.components && CFG.components.base) || null
if (!B) { console.log(JSON.stringify({ skipped: 'cấu hình không có components.base' })); process.exit(0) }
const comp = (id) => JSON.parse(readFileSync(join(OUT, 'components', id + '.json'), 'utf8')).root
const screenNode = (screen, path) => {
  let n = JSON.parse(readFileSync(join(OUT, 'screens', screen + '.json'), 'utf8')).root
  for (const seg of path.split('/')) { n = (n.ch || []).find(c => c.n === seg); if (!n) throw new Error('không thấy ' + path) }
  return n
}
const setDef = (d, kind) => d && ({ name: d.name, kind, prop: d.prop, section: d.section, defaultText: d.defaultText, description: d.description || '',
  variants: Object.entries(d.variants).map(([value, id]) => ({ value, json: comp(id) })) })
const TEXT = setDef(B.text, 'text'), PLATE = setDef(B.plate, 'plate')

const regPath = join(OUT, 'components', 'registry.json')
const registry = existsSync(regPath) ? JSON.parse(readFileSync(regPath, 'utf8')) : {}
const client = await openBridge()
try {
  const hashes = new Set()
  for (const s of [TEXT, PLATE].filter(Boolean)) for (const v of s.variants) collectHashes(v.json, hashes)
  const t = (CFG.rules && CFG.rules.button && CFG.rules.button.templateOccurrence) || null
  const occ = B.button && t ? screenNode(t.screen, t.path) : null
  if (occ) collectHashes(occ, hashes)
  const up = await ensureImages(client, hashes, 'components')
  const code = evalCode('build_components.js')
  const sets = [TEXT, PLATE].filter(Boolean)
  const r1 = sets.length ? await evalCall(client, code, { pageId: PAGE, sets, force: forceArg }, 'build base sets', 300000, true) : { result: {} }
  const ROLE = { text: 'Text', plate: 'Btn-Plate', button: 'Button' }
  const keep = (res, def) => { if (def && res[def.name]) registry[ROLE[def.kind]] = Object.assign({}, res[def.name], { name: def.name }) }
  keep(r1.result, TEXT); keep(r1.result, PLATE)
  let r2 = { result: {} }
  if (occ) {
    const BUTTON = {
      name: B.button.name || 'Button', kind: 'button', section: B.button.section || 'Button', description: B.button.description || '',
      ref: { plate: registry['Btn-Plate'].variants[B.button.plateVariant], text: registry.Text.variants[B.button.textVariant], defaultLabel: B.button.defaultLabel || 'Button' },
      variants: [{ value: 'Text', json: occ }],
    }
    r2 = await evalCall(client, code, { pageId: PAGE, sets: [BUTTON], force: forceArg }, 'build Button component', 300000, true)
    keep(r2.result, BUTTON)
  }
  writeFileSync(regPath, JSON.stringify(registry, null, 1))
  console.log(JSON.stringify({ upload: { checked: up.checked, uploaded: up.uploaded }, base: Object.keys(registry), warnings: [...(r1.warnings || []), ...(r2.warnings || [])] }))
} finally { client.close() }
