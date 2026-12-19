// push_icons.mjs — đẩy bộ icon của project (manifest <data>/icons/manifest.json) lên page Icons (cấu hình figma.pages.icons) qua Figma Bridge.
// node push_icons.mjs [--steps upload,build,check,export,page] [--only Icon-Card,Icon-Item] [--force]
// Đầu vào: manifest.json (py -3 build_manifest.py). Ghi: state.json (hash, id), check/<section>.png, log ra stdout.
import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createHash } from 'node:crypto'
import { connect } from '../bridge-client.mjs'
import { DATA, CFG, FILE_KEY } from '../bridge_util.mjs'

// dữ liệu icon của project: <data>/icons/manifest.json (+ state.json ghi id set theo FILE Figma đang cấu hình)
const CODE = dirname(fileURLToPath(import.meta.url))
const HERE = join(DATA, 'icons')
const CHUNK = 4_500_000 // ký tự base64 tối đa mỗi eval upload
const argv = process.argv.slice(2)
const opt = (k, d) => { const i = argv.indexOf('--' + k); return i >= 0 && i + 1 < argv.length ? argv[i + 1] : d }
const flag = (k) => argv.includes('--' + k)
const STEPS = new Set(opt('steps', 'upload,build,check,export,page').split(','))
const ONLY = opt('only') ? new Set(opt('only').split(',')) : null
const FORCE = flag('force')

const M = JSON.parse(readFileSync(join(HERE, 'manifest.json'), 'utf8'))
const PAGE = (CFG.figma.pages && CFG.figma.pages.icons) || M.page
const V = M.variantSize
const statePath = join(HERE, 'state.json')
const state = existsSync(statePath) ? JSON.parse(readFileSync(statePath, 'utf8')) : { remap: {}, uploaded: 0, sets: {}, sections: {} }
const save = () => writeFileSync(statePath, JSON.stringify(state, null, 1))
const log = (o) => console.log(JSON.stringify(o))
const sections = M.sections.filter((s) => !ONLY || ONLY.has(s.name))
const BUILD = readFileSync(join(CODE, 'build_set.js'), 'utf8')
const CHECK = readFileSync(join(CODE, 'check_section.js'), 'utf8')
const fh = (sha) => state.remap[sha] || sha // hash Figma của ảnh nguồn

const t0 = Date.now()
const client = await connect({ fileKey: FILE_KEY, timeoutMs: 8000 })
const sleep = (ms) => new Promise((r) => setTimeout(r, ms))
async function evalCall(code, args, description, timeoutMs = 120000, atomic = false) {
  for (let attempt = 1; ; attempt++) {
    try {
      // client chờ thêm 10 phút cho hàng đợi bridge (agent khác có thể đang chạy lệnh dài)
      const r = await client.call('eval', { code, args, description, timeoutMs, atomic }, timeoutMs + 600000)
      return r?.value
    } catch (e) {
      log({ evalError: description, attempt, message: String(e.message).slice(0, 400) })
      if (attempt >= 3 || /SyntaxError|ReferenceError|TypeError|not found/.test(e.message)) throw e
      await sleep(30000 * attempt)
    }
  }
}

try {
  // ---------- 1) upload ảnh còn thiếu ----------
  if (STEPS.has('upload')) {
    const src = new Map()
    for (const s of sections) for (const t of s.sets) for (const v of t.variants) src.set(v.sha, v.src)
    const ask = [...src.keys()].map(fh)
    const missing = new Set()
    for (let i = 0; i < ask.length; i += 1500) {
      const part = await evalCall(
        'return args.h.filter(h => { try { return !figma.getImageByHash(h) } catch (e) { return true } })',
        { h: ask.slice(i, i + 1500) }, 'icons: check images exist')
      for (const h of part || []) missing.add(h)
    }
    const todo = [...src.entries()].filter(([sha]) => missing.has(fh(sha)))
    log({ step: 'upload', unique: src.size, missing: todo.length })
    let batch = {}, size = 0, n = 0
    const flush = async () => {
      const keys = Object.keys(batch)
      if (!keys.length) return
      const res = await evalCall(
        'const out = {}; for (const [h, b] of Object.entries(args.imgs)) { out[h] = figma.createImage(figma.base64Decode(b)).hash } return out',
        { imgs: batch }, `icons: upload ${keys.length} images`, 300000)
      for (const [h, f] of Object.entries(res || {})) {
        if (h !== f) state.remap[h] = f
        state.uploaded++
        n++
      }
      save()
      log({ uploaded: n, of: todo.length, batch: keys.length, mb: +(size / 1e6).toFixed(2) })
      batch = {}
      size = 0
    }
    for (const [sha, p] of todo) {
      const buf = readFileSync(p)
      if (createHash('sha1').update(buf).digest('hex') !== sha) throw new Error('sha lệch (file đổi?) ' + p)
      const b64 = buf.toString('base64')
      if (size + b64.length > CHUNK) await flush()
      batch[sha] = b64
      size += b64.length
    }
    await flush()
  }

  // ---------- 2) dựng set ----------
  if (STEPS.has('build')) {
    for (const s of sections) {
      const sec = { name: s.name, x: s.x, y: s.y, w: s.w, h: s.h }
      for (const t of s.sets) {
        const set = { name: t.name, desc: t.desc, x: t.x, y: t.y, w: t.w, h: t.h,
          variants: t.variants.map((v) => ({ name: v.name, hash: fh(v.sha), x: v.x, y: v.y })) }
        const t1 = Date.now()
        const r = await evalCall(BUILD, { pageId: PAGE, V, force: FORCE, section: sec, set },
          `icons: build ${t.name} (${t.variants.length} variants)`, 240000, true)
        state.sets[t.name] = r?.setId
        state.sections[s.name] = r?.sectionId
        save()
        log({ built: t.name, ...r, ms: Date.now() - t1 })
        if (!r || r.n !== t.variants.length || r.options !== t.variants.length || r.props?.join() !== 'Type')
          throw new Error('set dựng không khớp: ' + t.name + ' ' + JSON.stringify(r))
      }
    }
  }

  // ---------- 3) soát ----------
  const report = []
  if (STEPS.has('check')) {
    for (const s of sections) {
      const r = await evalCall(CHECK, { pageId: PAGE, V, section: { name: s.name, x: s.x, y: s.y, w: s.w, h: s.h },
        sets: s.sets.map((t) => ({ name: t.name, x: t.x, y: t.y, w: t.w, h: t.h,
          variants: t.variants.map((v) => ({ name: v.name, hash: fh(v.sha), w: v.w, h: v.h })) })) },
      `icons: check ${s.name}`, 240000)
      report.push(r)
      log({ checked: s.name, sectionId: r?.sectionId, sets: r?.sets?.map((x) => `${x.name}:${x.n}/${x.options}${x.bad ? ' bad=' + x.bad : ''}`), problems: r?.problems })
    }
    writeFileSync(join(HERE, 'check', 'check_report.json'), JSON.stringify(report, null, 1))
  }

  // ---------- 4) chụp mỗi section ----------
  if (STEPS.has('export')) {
    mkdirSync(join(HERE, 'check'), { recursive: true })
    for (const s of sections) {
      const id = state.sections[s.name]
      if (!id) { log({ exportSkip: s.name }); continue }
      const scale = +Math.min(0.5, 1800 / Math.max(s.w, s.h)).toFixed(3)
      const ex = await client.call('export', { nodeIds: [id], format: 'PNG', scale }, 600000)
      const f = ex?.files?.[0]
      if (!f?.base64) { log({ exportFail: s.name, failed: ex?.failed }); continue }
      const p = join(HERE, 'check', s.name + '.png')
      writeFileSync(p, Buffer.from(f.base64, 'base64'))
      log({ exported: s.name, scale, path: p })
    }
  }

  // ---------- 5) soát cả page: section không chồng nhau, không node lạ ----------
  if (STEPS.has('page')) {
    const r = await evalCall(`
      const page = await figma.getNodeByIdAsync(args.pageId); await page.loadAsync()
      const secs = page.children.map(n => ({ id: n.id, type: n.type, name: n.name, x: n.x, y: n.y, w: n.width, h: n.height,
        sets: n.type === 'SECTION' ? n.children.filter(c => c.type === 'COMPONENT_SET').length : 0 }))
      const overlaps = []
      for (let i = 0; i < secs.length; i++) for (let j = i + 1; j < secs.length; j++) {
        const a = secs[i], b = secs[j]
        if (a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h) overlaps.push(a.name + ' / ' + b.name)
      }
      return { count: secs.length, secs, overlaps }`, { pageId: PAGE }, 'icons: page overview (read-only)', 60000)
    mkdirSync(join(HERE, 'check'), { recursive: true })
    writeFileSync(join(HERE, 'check', 'page.json'), JSON.stringify(r, null, 1))
    log({ page: PAGE, sections: r?.count, overlaps: r?.overlaps, other: r?.secs?.filter((x) => x.type !== 'SECTION') })
  }
  log({ done: true, ms: Date.now() - t0 })
} finally {
  client.close()
}
