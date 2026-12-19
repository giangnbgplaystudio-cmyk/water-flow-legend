// clean.mjs [key…] [--all] [--apply] [--clipped] [--ex N] — dọn layer rác trong FRAME MÀN ĐANG CÓ, không dựng lại (giữ patch tay).
// Mặc định CHẠY THỬ (--dry): chỉ in số node sẽ xoá theo loại + ví dụ đường dẫn từng màn, không ghi gì. --apply mới xoá thật.
// Frame lấy theo id trong out/u2f/frames.json; --all thêm mọi frame cấp 1 trong section của page Screens.
// Luật + vùng cấm: xem đầu clean_eval.js (giống junkWhy của bước dựng). Giữ quy ước pluginData 'i' của nodeSeg.
// Chốt chặn: fpCheck TRƯỚC khi dọn; dọn xong chỉ fpStamp frame ĐÃ CÓ fp và edited === false. Frame chưa có fp (dựng trước u2f) và frame
// người đã sửa tay không stamp → vẫn được luật giữ frame của `run` bảo vệ.
// Sau --apply: in dòng ĐỒNG BỘ (xoá) — get_metadata(fileKey, nodeId) của 1 node vừa xoá phải KHÔNG còn sau ~60 s.
import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { SKILL, OUT, CFG, PAGE, openBridge, evalCall, fpCheck, fpStamp } from './bridge_util.mjs'

const argv = process.argv.slice(2)
if (argv.includes('--help')) { console.log(readFileSync(new URL(import.meta.url), 'utf8').split('\n').slice(0, 7).join('\n')); process.exit(0) }
const APPLY = argv.includes('--apply')
const CLIPPED = argv.includes('--clipped')   // thêm luật 'clipped': bỏ node nằm hẳn ngoài vùng nhìn thấy của khung cuộn / màn
const exi = argv.indexOf('--ex'); const maxEx = exi >= 0 ? +argv[exi + 1] : 3
const keysArg = argv.filter((a, i) => !a.startsWith('--') && !(i > 0 && argv[i - 1] === '--ex'))
const framesPath = join(OUT, 'u2f', 'frames.json')
const known = existsSync(framesPath) ? JSON.parse(readFileSync(framesPath, 'utf8')) : {}
let frames = Object.entries(known).map(([key, v]) => ({ key, id: v.id }))
if (keysArg.length) frames = frames.filter((f) => keysArg.includes(f.key))

const client = await openBridge()
const results = []
try {
  if (argv.includes('--all')) {
    const ids = await evalCall(client, `const p = await figma.getNodeByIdAsync(args.page); await p.loadAsync()
      const out = []; for (const s of p.children) if (s.type === 'SECTION') for (const f of s.children) if (f.type === 'FRAME') out.push([f.id, f.name]); return out`,
    { page: PAGE }, 'u2f clean: list frames (read-only)', 60000)
    const have = new Set(frames.map((f) => f.id))
    for (const [id, name] of ids) if (!have.has(id)) frames.push({ key: '(frame) ' + name, id })
  }
  if (!frames.length) { console.error('không có frame nào (frames.json trống / key không khớp)'); process.exit(2) }
  const fp = await fpCheck(client, frames.map((f) => f.id))
  const code = readFileSync(join(SKILL, 'clean_eval.js'), 'utf8')
  for (let i = 0; i < frames.length; i += 8) {
    const batch = frames.slice(i, i + 8)
    const r = await evalCall(client, code, { frames: batch, apply: APPLY, maxEx, clipped: CLIPPED },
      `u2f clean ${APPLY ? 'APPLY' : 'dry-run (read-only)'}: ${batch.length} frame`, 280000)
    results.push(...r)
  }
  for (const r of results) { r.edited = !!(fp[r.id] && fp[r.id].edited); r.hadFp = !!(fp[r.id] && fp[r.id].stored) }
  if (APPLY) {
    // CHỈ stamp frame đã có fp từ trước và chưa bị sửa tay. Frame chưa có fp (dựng từ bản cũ trước u2f) KHÔNG stamp:
    // luật "chưa có fp + dữ liệu đổi → giữ" của run phải còn tác dụng, không thì lần run sau dựng đè mất patch tay.
    const stamp = results.filter((r) => !r.error && r.removed > 0 && r.hadFp && !r.edited).map((r) => ({ id: r.id, meta: { cleanedAt: new Date().toISOString() } }))
    if (stamp.length) await fpStamp(client, stamp)
    for (const r of results) r.stamped = stamp.some((s) => s.id === r.id)
  }
} finally { client.close() }

let tot = 0, totNodes = 0, iw = 0
const byWhy = {}
console.log(`${APPLY ? 'ĐÃ XOÁ' : 'CHẠY THỬ (chưa xoá gì)'} — màn | layer gốc bị xoá (tổng node) | ghi 'i' | theo loại`)
for (const r of results) {
  if (r.error) { console.log(`✗ ${r.key}: ${r.error}`); continue }
  tot += r.removed; totNodes += r.nodes; iw += r.iWrites
  for (const [k, v] of Object.entries(r.why)) byWhy[k] = (byWhy[k] || 0) + v
  if (!r.removed) continue
  const fpNote = r.edited ? ' | frame đã bị sửa tay: KHÔNG stamp' : !r.hadFp ? ' | chưa có fp: KHÔNG stamp' : APPLY ? ' | stamp fp' : ''
  console.log(`${r.edited ? '!' : '·'} ${r.key} | ${r.removed} (${r.nodes}) | ${r.iWrites} | ${Object.entries(r.why).map(([k, v]) => k + ' ' + v).join(' · ')}${fpNote}`)
  for (const [k, ex] of Object.entries(r.ex)) for (const p of ex) console.log(`     ${k}: ${p.split('/').slice(-4).join('/')}`)
}
console.log(`tổng: ${tot} layer gốc (${totNodes} node) · ghi 'i' ${iw} · ${Object.entries(byWhy).map(([k, v]) => k + ' ' + v).join(' · ')}`)
const probe = results.find((r) => r.probe)
if (APPLY && probe) console.log(`ĐỒNG BỘ (xoá): get_metadata(fileKey=${CFG.figma.fileKey}, nodeId=${probe.probe}) phải KHÔNG còn sau ~60 s`)
mkdirSync(join(OUT, 'u2f'), { recursive: true })
writeFileSync(join(OUT, 'u2f', APPLY ? 'clean.json' : 'clean_dry.json'), JSON.stringify({ at: new Date().toISOString(), apply: APPLY, results }, null, 1))
