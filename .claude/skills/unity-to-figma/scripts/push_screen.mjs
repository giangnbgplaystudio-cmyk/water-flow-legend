// push_screen.mjs — đẩy 1 màn đã export lên Figma qua Figma Bridge (WebSocket thẳng, dữ liệu ảnh không đi qua model).
// node push_screen.mjs --screen <key> [--frame-id <id>] [--meta '{"key":..,"hash":..,"source":..}'] [--export] [--replace-by-name]
// Vị trí / tên frame / section / page lấy từ layout.json của project (u2f.mjs place ghi). Gọi bởi u2f.mjs; chạy tay được.
// In JSON: frameId, reused (dựng lại tại chỗ), images {checked, missing, uploaded, bytes}, timing {connect, images, build, buildPlugin, export}.
import { readFileSync, writeFileSync, mkdirSync, existsSync, readdirSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, CFG, SKILL, openBridge, evalCall, ensureImages, collectHashes, exportPng, loadLayout, pageOf } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const opt = (k, d) => { const i = argv.indexOf('--' + k); return i >= 0 && i + 1 < argv.length && !argv[i + 1].startsWith('--') ? argv[i + 1] : d }
const flag = (k) => argv.includes('--' + k)
const screenName = opt('screen')
if (!screenName) { console.error('thiếu --screen'); process.exit(2) }
const L = loadLayout().screens[screenName]
if (!L) { console.error('layout.json không có ' + screenName + ' (chạy u2f.mjs place trước)'); process.exit(2) }
const frameName = L.frameName
const section = L.section ? { name: L.section, x: L.sx, y: L.sy, w: L.sw, h: L.sh } : null
const screen = JSON.parse(readFileSync(join(OUT, 'screens', screenName + '.json'), 'utf8'))

// chữ gán theo khoá localize → thay chữ mẫu trong prefab bằng bản đã dịch (cấu hình localization của project, tuỳ chọn)
const LC = CFG.localization || {}
const loc = new Map()
if (LC.dir && existsSync(LC.dir)) {
  const sep = LC.sep || '~'
  for (const f of readdirSync(LC.dir).filter(f => f.endsWith(LC.ext || '.csv'))) {
    for (const line of readFileSync(join(LC.dir, f), 'utf8').split(/\r?\n/).slice(LC.skipHeader === false ? 0 : 1)) {
      const i = line.indexOf(sep)
      if (i > 0 && !loc.has(line.slice(0, i).trim())) loc.set(line.slice(0, i).trim(), line.slice(i + sep.length).replace(/\\n/g, '\n'))
    }
  }
}
const keyRe = new RegExp(LC.keyPattern || 'Key=([^;]+)')
const locReport = { resolved: 0, missing: [] }
;(function walk(d) {
  const g = d.g
  if (g && g.loc && loc.size) {
    const m = keyRe.exec(g.loc)
    if (m && loc.has(m[1])) { if (loc.get(m[1]) !== g.s) { g.s = loc.get(m[1]); g.locResolved = 1 } locReport.resolved++ }
    else if (m) locReport.missing.push(m[1])
  }
  for (const c of d.ch || []) walk(c)
})(screen.root)

const t0 = Date.now()
const client = await openBridge()
const T = { connect: Date.now() - t0, images: 0, build: 0, buildPlugin: 0, export: 0 }
try {
  // 1) ảnh: chỉ upload ảnh file chưa có (SHA1 byte PNG = hash Figma → ảnh trùng giữa các màn lên 1 lần)
  let ts = Date.now()
  const img = await ensureImages(client, collectHashes(screen.root), screenName)
  if (Object.keys(img.remap).length) {
    ;(function walk(d) {
      if (d.g) { if (img.remap[d.g.sha]) d.g.sha = img.remap[d.g.sha]; if (d.g.bake && img.remap[d.g.bake.sha]) d.g.bake.sha = img.remap[d.g.bake.sha] }
      for (const c of d.ch || []) walk(c)
    })(screen.root)
  }
  T.images = Date.now() - ts
  // 2) dựng frame (tại chỗ nếu có frameId)
  const code = readFileSync(join(SKILL, 'fig_lib.js'), 'utf8') + '\n' + readFileSync(join(SKILL, 'build_screen.js'), 'utf8')
  ts = Date.now()
  const meta = opt('meta') ? JSON.parse(opt('meta')) : null
  const built = await evalCall(client, code, { screen, frameName, x: L.x, y: L.y, pageId: pageOf(L), section, frameId: opt('frame-id'), meta, replaceByName: flag('replace-by-name'), skipHidden: !(CFG.build && (CFG.build.pruneJunk === false || CFG.build.skipHidden === false)), pruneOffscreen: !!(CFG.build && CFG.build.pruneOffscreen), pruneClipped: !(CFG.build && CFG.build.pruneClipped === false) },
    `build ${frameName} from ${screenName}`, 600000, true)
  T.build = Date.now() - ts; T.buildPlugin = evalCall.last?.elapsedMs ?? null
  // 3) (tuỳ chọn) chụp lại frame — u2f.mjs check làm bước này riêng
  let exported = null
  if (flag('export') && built?.frameId) {
    ts = Date.now()
    const png = await exportPng(client, built.frameId)
    mkdirSync(join(OUT, 'figma'), { recursive: true })
    exported = join(OUT, 'figma', screenName + '.png'); writeFileSync(exported, png)
    T.export = Date.now() - ts
  }
  console.log(JSON.stringify({ screen: screenName, frameName, frameId: built?.frameId, probeId: built?.probeId, reused: built?.reused, images: { checked: img.checked, missing: img.missing, uploaded: img.uploaded, bytes: img.bytes, lost: img.lost.length },
    loc: { resolved: locReport.resolved, missing: locReport.missing.length }, stats: built?.stats, warnings: built?.warnings, exported, ms: Date.now() - t0, timing: T }))
} finally {
  client.close()
}
