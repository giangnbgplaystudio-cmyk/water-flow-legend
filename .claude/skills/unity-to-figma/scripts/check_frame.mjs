// check_frame.mjs <key> [<key>...] — chụp lại frame ĐANG CÓ trên Figma (không dựng lại) rồi so với ảnh Unity (compare.py,
// + popup_cmp.py cho màn có cờ popup). Frame lấy theo id trong out/u2f/frames.json (u2f.mjs resolve ghi); thiếu thì tìm theo
// pluginData u2f.key rồi tới tên trong section. Export TUẦN TỰ qua khoá (bridge_util.exportPng: chờ không còn export nào chạy,
// hạn 60 s, thử lại tối đa 1 lần); export quá hạn → dừng cả lô (export của plugin không huỷ được, chồng thêm chỉ kẹt thêm).
import { writeFileSync, mkdirSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { execFileSync } from 'node:child_process'
import { OUT, SKILL, DATA, CFG, openBridge, evalCall, exportPng, loadLayout, frameIdOf, pageOf } from './bridge_util.mjs'

const layout = loadLayout().screens
const screens = process.argv.slice(2).filter(a => !a.startsWith('--') && a !== DATA)
const PY = (CFG.python || 'py -3').split(' ')
const py = (script, args) => execFileSync(PY[0], [...PY.slice(1), join(SKILL, script), ...args], { encoding: 'utf8', env: Object.assign({}, process.env, { U2F_DATA: DATA }) })
const client = await openBridge()
try {
  // frame chưa có id trong map → 1 eval tra theo pluginData / tên (duyệt con trực tiếp của section, không findOne cả page)
  const need = screens.filter(s => layout[s] && !frameIdOf(s))
  const found = need.length ? await evalCall(client, `
    const out = {};
    for (const pid of [...new Set(args.items.map(i => i.page))]) {
      const p = await figma.getNodeByIdAsync(pid); await p.loadAsync();
      for (const s of p.children) { const kids = s.type === 'SECTION' ? s.children : [s];
        for (const f of kids) { if (f.type !== 'FRAME') continue;
          let m = null; try { m = JSON.parse(f.getPluginData('u2f') || 'null') } catch (e) {}
          for (const it of args.items) if (it.page === pid && !out[it.key] && ((m && m.key === it.key) || f.name === it.name)) out[it.key] = f.id } }
    }
    return out`, { items: need.map(s => ({ key: s, name: layout[s].frameName, page: pageOf(layout[s]) })) }, 'find frames x' + need.length) : {}
  for (const screen of screens) {
    const L = layout[screen]
    if (!L) { console.log(JSON.stringify({ screen, error: 'không có trong layout' })); continue }
    const id = frameIdOf(screen) || found[screen]
    if (!id) { console.log(JSON.stringify({ screen, error: 'không thấy frame ' + L.frameName })); continue }
    const t0 = Date.now()
    let png
    try { png = await exportPng(client, id) }
    catch (e) { console.log(JSON.stringify({ screen, frameId: id, error: 'export lỗi → dừng lô: ' + String(e.message || e).slice(0, 140) })); break }
    const exportMs = Date.now() - t0
    mkdirSync(join(OUT, 'figma'), { recursive: true })
    writeFileSync(join(OUT, 'figma', screen + '.png'), png)
    if (!existsSync(join(OUT, 'ref', screen + '.png'))) { console.log(JSON.stringify({ screen, frameId: id, exportMs, note: 'không có ảnh Unity (frame suy ra) — chỉ xuất PNG, CHƯA KIỂM CHỨNG' })); continue }
    let c, pp = null
    try { c = JSON.parse(py('compare.py', [screen])) }
    catch (e) { console.log(JSON.stringify({ screen, frameId: id, exportMs, error: 'compare lỗi: ' + String(e.message || e).slice(0, 120) })); continue }
    // popup: layout `popup: true`, hoặc tự nhận khi vùng nội dung (hộp bao node hiện, bỏ lớp phủ cả màn) < 85 % màn; `popup: false` = tắt
    if (L.popup !== false) {
      try {
        const out = py('popup_cmp.py', [screen])
        const m = /pct>48 = ([0-9.]+)/.exec(out), b = /vùng popup -?\d+,-?\d+ (\d+)x(\d+)/.exec(out)
        const small = b && (+b[1]) * (+b[2]) < 0.85 * 1080 * 2400
        if (m && (L.popup || small)) pp = +m[1]
      } catch (e) {}
    }
    console.log(JSON.stringify({ screen, frameId: id, exportMs, mean: c.meanDiff, pct: c.pctOverThr, popupPct: pp, masked: (c.masked || []).length, top: c.regions.slice(0, 3) }))
  }
} finally { client.close() }
