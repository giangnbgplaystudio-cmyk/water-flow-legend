// bridge_util.mjs — tiện ích dùng chung cho mọi script của skill unity-to-figma (Figma Bridge, WebSocket 39410).
// Tách CODE (thư mục scripts/ của skill = SKILL) khỏi DỮ LIỆU project (DATA = thư mục có u2f.config.json):
//   DATA lấy theo: biến môi trường U2F_DATA → --data <dir> → đi ngược từ thư mục hiện tại tìm u2f.config.json.
//   HERE giữ tên cũ = DATA (các script cũ đọc layout.json / specs / icons qua HERE).
import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { connect } from './bridge-client.mjs'

export const SKILL = dirname(fileURLToPath(import.meta.url))
function findData() {
  if (process.env.U2F_DATA) return resolve(process.env.U2F_DATA)
  const i = process.argv.indexOf('--data')
  if (i >= 0 && process.argv[i + 1]) return resolve(process.argv[i + 1])
  for (let d = process.cwd(); ; d = dirname(d)) {
    if (existsSync(join(d, 'u2f.config.json'))) return d
    if (dirname(d) === d) break
  }
  // chỉ in hướng dẫn (--help / không đối số) thì không cần thư mục data
  if (process.argv.some(a => a === '--help' || a === '-h') || process.argv.length <= 2) return null
  throw new Error('không tìm thấy u2f.config.json — đặt U2F_DATA=<thư mục data của project> hoặc chạy trong thư mục đó')
}
const DATA0 = findData()
export const DATA = DATA0 || process.cwd()
export const HERE = DATA
export const OUT = join(DATA, 'out')
export const CFG = DATA0 ? JSON.parse(readFileSync(join(DATA, 'u2f.config.json'), 'utf8')) : { figma: {} }
export const FILE_KEY = CFG.figma.fileKey
export const PAGE = (CFG.figma.pages && CFG.figma.pages.screens) || '0:1'
const CHUNK = 5_000_000

export async function openBridge() { return connect({ fileKey: FILE_KEY, timeoutMs: 8000 }) }

// code eval = fig_lib.js + phần chính (file code nằm trong thư mục scripts của skill)
export function evalCode(mainFile) {
  return readFileSync(join(SKILL, 'fig_lib.js'), 'utf8') + '\n' + readFileSync(join(SKILL, mainFile), 'utf8')
}

export async function evalCall(client, code, args, description, timeoutMs = 120000, atomic = false) {
  const reply = await client.call('eval', { code, args, description, timeoutMs, atomic }, timeoutMs + 15000)
  evalCall.last = reply?.stats || null
  return reply?.value
}

// ---------- layout + map frame (key màn → id frame Figma) ----------
export function loadLayout() { return JSON.parse(readFileSync(join(DATA, CFG.layoutFile || 'layout.json'), 'utf8')) }
const FRAMES = join(OUT, 'u2f', 'frames.json')
export function frameMap() { return existsSync(FRAMES) ? JSON.parse(readFileSync(FRAMES, 'utf8')) : {} }
export function saveFrameMap(m) { mkdirSync(dirname(FRAMES), { recursive: true }); writeFileSync(FRAMES, JSON.stringify(m, null, 1)) }
// id frame đã kiểm (u2f.mjs resolve ghi); script con nhận frameId để không tìm theo tên (tên trùng / bản sao tạm làm sai frame)
export function frameIdOf(key) { const e = frameMap()[key]; return e && e.id ? e.id : null }
export function pageOf(L) { return (L && L.page) || PAGE }

// ---------- dấu vân tay frame (fp): chặn dựng đè frame đã bị sửa ngoài u2f ----------
// u2f ghi fp vào pluginData 'u2f' SAU khi xử lý xong (dựng + component + chữ). Lần sau fp khác = có người / script khác sửa
// frame → `run` giữ nguyên, chỉ dựng đè khi --force. Không đi vào trong instance (sửa main / đổi tên component không tính).
// FP_JS định nghĩa u2fFp(frame) để nối vào code eval.
export const FP_JS = `function u2fFpLines(root) {
  const out = [];
  const r = (v) => Math.round(v * 2) / 2;
  const paints = (p) => p === figma.mixed ? 'mixed' : (p || []).map(q => q.type + (q.imageHash || (q.color ? [q.color.r, q.color.g, q.color.b].map(v => Math.round(v * 255)).join(',') : '')) + (q.visible === false ? '-' : '') + r((q.opacity ?? 1) * 100)).join(';');
  const walk = (x) => {
    out.push(x.id + '|' + (x.type === 'INSTANCE' ? '' : x.name) + '|' + x.type + '|' + r(x.x) + ',' + r(x.y) + ',' + r(x.width) + ',' + r(x.height) + '|' + (x.visible ? 1 : 0) + r(x.opacity * 100) + '|' + ('fills' in x ? paints(x.fills) : '') + '|' + (x.type === 'TEXT' ? x.characters : ''));
    if (x.type !== 'INSTANCE' && 'children' in x) for (const c of x.children) walk(c);
  };
  for (const c of root.children) walk(c);
  return out;
}
function u2fFp(root) {
  let h = 0;
  const ls = u2fFpLines(root);
  for (const s of ls) for (let i = 0; i < s.length; i++) h = (Math.imul(h, 31) + s.charCodeAt(i)) | 0;
  return ls.length + ':' + (h >>> 0).toString(36);
}
`
// dòng fp từng node lưu ở out/u2f/fp/<id>.txt khi stamp → lần sau lệch thì diff được (node nào, trường nào đổi)
const FPDIR = join(OUT, 'u2f', 'fp')
const fpFile = (id) => join(FPDIR, String(id).replace(/[:;]/g, '_') + '.txt')
export function fpSaveLines(id, lines) { try { mkdirSync(FPDIR, { recursive: true }); writeFileSync(fpFile(id), lines.join('\n')) } catch (e) {} }
// so dòng fp hiện tại với bản đã lưu → [{ kind: 'đổi'|'thêm'|'mất', id, old?, now? }]
export function fpDiff(id, lines) {
  if (!existsSync(fpFile(id))) return null
  const old = readFileSync(fpFile(id), 'utf8').split('\n')
  const key = (l) => l.split('|')[0]
  const O = new Map(old.map(l => [key(l), l])), N = new Map(lines.map(l => [key(l), l]))
  const out = []
  for (const [k, l] of N) { if (!O.has(k)) out.push({ kind: 'thêm', id: k, now: l }); else if (O.get(k) !== l) out.push({ kind: 'đổi', id: k, old: O.get(k), now: l }) }
  for (const [k, l] of O) if (!N.has(k)) out.push({ kind: 'mất', id: k, old: l })
  if (!out.length && old.join('\n') !== lines.join('\n')) out.push({ kind: 'thứ tự', id: '-' })
  return out
}
export async function fpLines(client, ids) {
  if (!ids.length) return {}
  return evalCall(client, FP_JS + `const out = {}; for (const id of args.ids) { const f = await figma.getNodeByIdAsync(id); if (f && !f.removed) out[id] = u2fFpLines(f) } return out`, { ids }, 'u2f fp lines ' + ids.length + ' (read-only)', 60000)
}
// ghi fp hiện tại (+ trường meta thêm) vào pluginData 'u2f' của các frame — gọi SAU khi script của mình sửa frame xong.
// Script sửa frame ngoài `run` (vd dọn rác) chỉ nên stamp frame mà fpCheck TRƯỚC khi sửa báo chưa bị sửa (edited = false).
export async function fpStamp(client, items) {   // items: [{ id, meta?: {...} }]
  if (!items.length) return {}
  const res = evalCall(client, FP_JS + `const out = {};
    for (const it of args.items) { const f = await figma.getNodeByIdAsync(it.id); if (!f || f.removed || f.type !== 'FRAME') continue;
      let m = {}; try { m = JSON.parse(f.getPluginData('u2f') || '{}') || {} } catch (e) {}
      Object.assign(m, it.meta || {}, { fp: u2fFp(f), fpAt: new Date().toISOString() }); f.setPluginData('u2f', JSON.stringify(m)); out[it.id] = { fp: m.fp, lines: u2fFpLines(f) } }
    return out`, { items }, 'u2f stamp fp ' + items.length, 60000)
  const r = await res
  for (const [id, v] of Object.entries(r || {})) fpSaveLines(id, v.lines)
  return Object.fromEntries(Object.entries(r || {}).map(([id, v]) => [id, v.fp]))
}
// đọc fp đã ghi + fp hiện tại: { id: { stored, now, edited } } (stored rỗng = frame chưa có fp, edited = false)
export async function fpCheck(client, ids) {
  if (!ids.length) return {}
  return evalCall(client, FP_JS + `const out = {};
    for (const id of args.ids) { const f = await figma.getNodeByIdAsync(id); if (!f || f.removed || f.type !== 'FRAME') continue;
      let m = {}; try { m = JSON.parse(f.getPluginData('u2f') || '{}') || {} } catch (e) {}
      const now = u2fFp(f); out[id] = { stored: m.fp || null, now, edited: !!m.fp && m.fp !== now } }
    return out`, { ids }, 'u2f fp check ' + ids.length, 60000)
}

// ---------- khoá export: KHÔNG export song song (2 export cả frame chạy cùng lúc từng kẹt 85 phút, exportAsync không huỷ được) ----------
// chờ tới khi không còn export nào (của mọi phiên) đang chạy; quá hạn → ném lỗi, KHÔNG gửi export mới
export async function waitNoExport(client, maxMs = 120000) {
  const t0 = Date.now()
  for (;;) {
    let st = null
    try { st = await client.call('status', {}, 15000) } catch (e) { st = null }
    const running = st ? (st.jobs || []).filter(j => j.op === 'export' && j.state !== 'queued') : []
    if (!running.length) return
    if (Date.now() - t0 > maxMs) throw new Error(`export khác đang chạy ${Math.round(Math.max(...running.map(j => j.runMs || 0)) / 1000)} s — dừng, không chồng thêm`)
    await new Promise(r => setTimeout(r, 3000))
  }
}
// export 1 node PNG: chờ khoá, hạn 60 s, thử lại tối đa 1 lần (chỉ khi lần đầu lỗi KHÔNG phải do quá hạn)
export async function exportPng(client, nodeId, timeoutMs = 60000) {
  for (let attempt = 0; attempt < 2; attempt++) {
    await waitNoExport(client)
    try {
      const ex = await client.call('export', { nodeIds: [nodeId], format: 'PNG', scale: 1 }, timeoutMs)
      const f = ex && ex.files && ex.files[0]
      if (f && f.base64) return Buffer.from(f.base64, 'base64')
      throw new Error('export rỗng: ' + JSON.stringify(ex && ex.failed))
    } catch (e) {
      if (/timed out/i.test(String(e.message)) || attempt === 1) throw e   // quá hạn: export còn treo bên plugin → không thử lại
    }
  }
}

// mọi sha ảnh trong một cây node
export function collectHashes(root, set = new Set()) {
  ;(function walk(d) {
    if (d.g) { if (d.g.sha) set.add(d.g.sha); if (d.g.msha) set.add(d.g.msha); if (d.g.bake && d.g.bake.sha) set.add(d.g.bake.sha) }
    for (const c of d.ch || []) walk(c)
  })(root)
  return set
}

// upload ảnh file chưa có (hash Figma = SHA1 byte PNG, trùng tên file trong out/img) — ảnh trùng giữa các màn chỉ lên 1 lần
export async function ensureImages(client, hashes, label = '') {
  const missing = await evalCall(client,
    'return args.h.filter(h => { try { return !figma.getImageByHash(h) } catch (e) { return true } })',
    { h: [...hashes] }, `check images ${label}`)
  let batch = {}, size = 0, uploaded = 0, bytes = 0
  const remap = {}
  const flush = async () => {
    if (!Object.keys(batch).length) return
    const res = await evalCall(client,
      'const out = {}; for (const [h, b] of Object.entries(args.imgs)) { out[h] = figma.createImage(figma.base64Decode(b)).hash } return out',
      { imgs: batch }, `upload ${Object.keys(batch).length} images ${label}`, 300000)
    for (const [h, fh] of Object.entries(res || {})) if (h !== fh) remap[h] = fh
    uploaded += Object.keys(batch).length
    batch = {}; size = 0
  }
  const lost = []
  for (const h of missing || []) {
    const p = join(OUT, 'img', h + '.png')
    if (!existsSync(p)) { lost.push(h); continue }
    const b64 = readFileSync(p).toString('base64')
    if (size + b64.length > CHUNK) await flush()
    batch[h] = b64; size += b64.length; bytes += b64.length
  }
  await flush()
  return { checked: hashes.size, missing: (missing || []).length, uploaded, bytes, remap, lost }
}
