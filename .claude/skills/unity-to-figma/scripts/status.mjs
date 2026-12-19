// status.mjs — hỏi plugin đang làm gì mà KHÔNG xếp hàng (khác probe.mjs: probe gửi eval, lúc kẹt chính nó nằm chờ trong hàng).
// node status.mjs            → in busy / số việc / việc chạy lâu nhất; exit 0 = rảnh, 1 = bận, 2 = không hỏi được
// node status.mjs --wait 600 → chờ tối đa 600 s cho tới lúc rảnh (exit 0) — dùng đầu các batch
import { openBridge } from './bridge_util.mjs'
const argv = process.argv.slice(2)
const waitS = argv.includes('--wait') ? +argv[argv.indexOf('--wait') + 1] : 0
const brief = (s) => {
  const jobs = s.jobs || []
  const run = jobs.filter(j => j.state !== 'queued').map(j => `${j.op}:${j.state}:${Math.round((j.runMs || 0) / 1000)}s`)
  return `busy=${!!s.busy} depth=${s.queueDepth ?? jobs.length} running=[${run.join(' ')}] queued=${jobs.filter(j => j.state === 'queued').length}`
}
let c
try { c = await openBridge() } catch (e) { console.log('STATUS_ERR ' + String(e.message || e).slice(0, 100)); process.exit(2) }
try {
  const t0 = Date.now()
  for (;;) {
    let s
    try { s = await c.call('status', {}, 15000) } catch (e) { console.log('STATUS_ERR ' + String(e.message || e).slice(0, 100)); process.exit(2) }
    if (!s.busy) { console.log('BRIDGE_IDLE ' + brief(s)); process.exit(0) }
    if (Date.now() - t0 >= waitS * 1000) { console.log('BRIDGE_BUSY ' + brief(s)); process.exit(1) }
    await new Promise(r => setTimeout(r, 10000))
  }
} finally { c.close() }
