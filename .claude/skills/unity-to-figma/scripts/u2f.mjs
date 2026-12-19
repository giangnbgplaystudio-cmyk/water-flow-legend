#!/usr/bin/env node
// u2f.mjs — lệnh chính của skill unity-to-figma. Chạy từ thư mục data của project (có u2f.config.json) hoặc đặt U2F_DATA.
//   node u2f.mjs doctor                         kiểm môi trường (node/python, bridge, file Figma, cấu hình, thư mục)
//   node u2f.mjs unity <việc> [key|job ...]     in đoạn C# cho Claude chạy bằng mcp__unity__unity_execute_code:
//        load | export <key...> (prefab) | open <key...> (mở lúc chạy) | watch | harness [tên] <job...> | rm2d
//   node u2f.mjs hook <tên> [đối số]            bước riêng của project (cấu hình hooks), vd ghép FTUE, suy trạng thái
//   node u2f.mjs place <key...> [--section S] [--page-name N] [--move] [--source S]   chỗ đặt frame (ô lưới trống trong section)
//   node u2f.mjs rename <Cũ> <Mới> [--dry]        đổi tên component đồng bộ (Figma theo id + specs + reg + cấu hình + spec lồng nó)
//   node u2f.mjs drop <Tên…> [--dry]             gỡ component ĐÃ XOÁ trên Figma khỏi data (specs / reg → archive, cấu hình, coveredBy)
//   node u2f.mjs pages                          tạo / đặt tên page Screens · UI Components · Icons, ghi id vào cấu hình (file mới)
//   node u2f.mjs discover [key…] [--min 2]      tìm cụm lặp cùng cấu trúc chưa thành component (vd hàng cài đặt) → out/u2f/candidates.json
//        discover [key…] --spec <id> --name <Tên> --desc "<là gì, ở màn nào>" [--section S] [--dry]   sinh specs/<Tên>.json + .occ.json,
//        thêm vào components.order ([id] lùi sau mỗi --spec → liệt kê lại trước lần sau)
//   node u2f.mjs make [--base] [--icons <section,…|all>] [--specs A,B | --for <key…>] [--force | --grow]   dựng component nền / icon / main theo spec
//        --grow: main đã có → chỉ thêm variant còn thiếu (giữ id, instance đang dùng không mồ côi); --force: dựng lại từ đầu (instance cũ mồ côi)
//   node u2f.mjs run <key...> [--force] [--components] [--skip A,B] [--no-components] [--no-check] [--no-audit] [--plan]
//        chuẩn hoá JSON → tìm frame (mapping) → dựng lại tại chỗ nếu đổi → gắn component → khớp chữ → so ảnh → checkpoint
//        frame đã bị sửa ngoài u2f (dấu vân tay khác) → giữ nguyên, chỉ --force mới dựng đè; chỉ code dựng đổi → không dựng lại
//        --plan: chỉ in quyết định (dựng lại / không đổi / giữ / nhận frame cũ) từng màn, không ghi gì lên Figma
//   node u2f.mjs check <key...>                 chỉ xuất ảnh + so (không dựng)
//   node u2f.mjs audit [key...] [--all]         nghiệm thu frame trên Figma (CHỈ ĐỌC): rác, cụm lặp phẳng, detach, component file
//   node u2f.mjs names <key...> [--all] [--dry] [--comp all|components|icons|A,B]   tên layer theo quy ước (PascalCase-…, KHÔNG '_'),
//        luật <data>/adapter/names.json; tên Unity giữ ở pluginData 'u' (mapping đọc 'u'). run / make tự chạy (build.names: false để tắt)
//   node u2f.mjs stamp <key...>                 coi frame hiện tại là chuẩn u2f (cho phép run dựng đè lần sau khi Unity đổi)
//   node u2f.mjs fpdiff <key...>                node nào khác so với lần u2f ghi dấu vân tay (khi run báo "đã bị sửa ngoài u2f")
//   node u2f.mjs clean [key...] [--all] [--apply]   dọn layer rác trong frame ĐANG CÓ (không dựng lại), mặc định chạy thử
//   node u2f.mjs tidy [--apply] [--update-specs]    sắp lại page UI Components theo components.md §5 (chỉ vị trí / cỡ), mặc định chạy thử
//   node u2f.mjs report [key...]                báo cáo từ checkpoint: out/u2f/report.md + report.json
// Mọi bước gọi lại script có sẵn trong thư mục này; mỗi màn xong ghi checkpoint (out/u2f/state.json) → lỗi giữa chừng chạy lại tiếp.
import { readFileSync, writeFileSync, existsSync, mkdirSync, readdirSync, statSync, unlinkSync } from 'node:fs'
import { join } from 'node:path'
import { createHash } from 'node:crypto'
import { spawnSync } from 'node:child_process'
import { SKILL, DATA, OUT, CFG, PAGE, openBridge, evalCall, loadLayout, frameMap, saveFrameMap, FP_JS, fpStamp, fpCheck, fpLines, fpDiff } from './bridge_util.mjs'

const argv = process.argv.slice(2).filter((a, i, all) => a !== '--data' && all[i - 1] !== '--data')
const cmd = argv.includes('--help') || argv.includes('-h') ? null : argv[0]   // --help ở bất kỳ đâu: chỉ in hướng dẫn, KHÔNG chạy lệnh
const rest = argv.slice(1)
const flag = (k) => rest.includes('--' + k)
const opt = (k, d) => { const i = rest.indexOf('--' + k); return i >= 0 && rest[i + 1] && !rest[i + 1].startsWith('--') ? rest[i + 1] : d }
const VALUE_OPTS = ['--section', '--page-name', '--source', '--prefab', '--open', '--preset', '--live', '--icons', '--specs', '--skip', '--ex', '--comp']
const keysArg = () => rest.filter((a, i) => !a.startsWith('--') && !VALUE_OPTS.includes(rest[i - 1]))
const U = join(OUT, 'u2f'); mkdirSync(U, { recursive: true })
const STATE = join(U, 'state.json')
const loadState = () => existsSync(STATE) ? JSON.parse(readFileSync(STATE, 'utf8')) : {}
const saveState = (s) => writeFileSync(STATE, JSON.stringify(s, null, 1))
const sha1 = (b) => createHash('sha1').update(b).digest('hex')
const PY = (CFG.python || 'py -3').split(' ')
const env = Object.assign({}, process.env, { U2F_DATA: DATA, PYTHONIOENCODING: 'utf-8' })
const sec = (ms) => (ms / 1000).toFixed(1) + 's'

function run(exe, args, label) {
  const t0 = Date.now()
  const r = spawnSync(exe, args, { cwd: DATA, env, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 })
  const ms = Date.now() - t0
  if (r.error) throw new Error(`${label}: ${r.error.message}`)
  return { ms, code: r.status, out: r.stdout || '', err: r.stderr || '' }
}
const node = (script, args, label) => run(process.execPath, [join(SKILL, script), ...args], label || script)
const py = (script, args, label) => run(PY[0], [...PY.slice(1), script.includes('/') || script.includes('\\') ? script : join(SKILL, script), ...args], label || script)
// JSON cuối trong stdout (1 dòng hoặc in đẹp nhiều dòng): thử từ dòng bắt đầu bằng '{' gần cuối nhất, parse tới hết
const lastJson = (s) => {
  const ls = s.replace(/\r/g, '').split('\n')
  for (let i = ls.length - 1; i >= 0; i--) {
    if (!ls[i].startsWith('{')) continue
    try { return JSON.parse(ls.slice(i).join('\n')) } catch (e) {}
    try { return JSON.parse(ls[i]) } catch (e) {}
  }
  return null
}
const allJson = (s) => s.split('\n').filter(l => l.trim().startsWith('{')).map(l => { try { return JSON.parse(l) } catch (e) { return null } }).filter(Boolean)

// nguồn layout của màn (điểm 3): runtime | sample (dữ liệu mẫu) | prefab | derived (suy ra) | figma-old
function sourceOf(L) {
  if (L.source) return L.source
  if (L.derived) return 'derived'
  if (L.harness) return 'sample'
  if (L.runtime) return 'runtime'
  return 'prefab'
}
const SRC_VI = { runtime: 'runtime', sample: 'dữ liệu mẫu', prefab: 'prefab', derived: 'suy ra từ frame khác', 'figma-old': 'frame Figma cũ' }
const codeHash = () => sha1(readFileSync(join(SKILL, 'fig_lib.js')) + readFileSync(join(SKILL, 'build_screen.js')) + JSON.stringify(CFG.build || {}))

// ---------------- doctor ----------------
async function doctor() {
  const rows = []
  const ok = (k, v, good) => rows.push(`${good ? 'OK ' : 'LỖI'} ${k}: ${v}`)
  ok('node', process.version, +process.versions.node.split('.')[0] >= 18)
  const p = run(PY[0], [...PY.slice(1), '-c', 'import PIL, numpy; print("PIL", PIL.__version__, "numpy", numpy.__version__)'], 'python')
  ok('python + PIL + numpy', (p.out || p.err).trim().split('\n').pop(), p.code === 0)
  ok('thư mục data', DATA, true)
  for (const d of ['screens', 'img', 'ref']) ok('out/' + d, existsSync(join(OUT, d)) ? readdirSync(join(OUT, d)).length + ' file' : 'chưa có', existsSync(join(OUT, d)))
  ok('layout', CFG.layoutFile || 'layout.json', existsSync(join(DATA, CFG.layoutFile || 'layout.json')))
  try {
    const c = await openBridge()
    try {
      const st = await c.call('status', {}, 15000)
      const running = (st.jobs || []).filter(j => j.state !== 'queued')
      ok('Figma Bridge', `busy=${st.busy} đang chạy ${running.map(j => j.op + ' ' + Math.round(j.runMs / 1000) + 's').join(', ') || '0'}`, !running.some(j => j.op === 'export' && j.runMs > 120000))
      const r = await evalCall(c, 'return { key: figma.fileKey, pages: figma.root.children.map(p => p.id + " " + p.name) }', {}, 'u2f doctor', 20000)
      ok('file Figma', `${r.key} — ${r.pages.join(' | ')}`, r.key === CFG.figma.fileKey)
    } finally { c.close() }
  } catch (e) { ok('Figma Bridge', String(e.message).slice(0, 120) + ' → mở plugin Figma bridge, tab MCP, bấm "Kết nối tới MCP server"', false) }
  rows.push('Unity: Claude tự kiểm bằng mcp__unity__unity_list_instances / unity_editor_state (script node không gọi được Unity).')
  console.log(rows.join('\n'))
}

// ---------------- unity: in đoạn C# ----------------
function unity() {
  const what = rest[0]
  const outDir = OUT.replace(/\\/g, '/')
  const files = []
  let tail = ''
  const ex = (f) => join(SKILL, 'unity', f).replace(/\\/g, '/')
  if (what === 'load') files.push(ex('unity_export.cs'))
  else if (what === 'watch') {
    files.push(ex('unity_export.cs'), ex('watch.cs'))
  } else if (what === 'rm2d') {
    const ps = new Set()
    for (const f of readdirSync(join(OUT, 'screens')).filter(f => f.endsWith('.json'))) { try { const d = JSON.parse(readFileSync(join(OUT, 'screens', f), 'utf8')); if (d.prefab) ps.add(d.prefab) } catch (e) {} }
    writeFileSync(join(U, 'prefabs.txt'), [...ps].sort().join('\n') + '\n')
    files.push(ex('rm2d_collect.cs'))
  } else if (what === 'export') {
    const layout = loadLayout().screens
    const lines = []
    for (const k of rest.slice(1)) {
      const L = layout[k]; const cap = (L && L.capture) || {}
      if (!cap.prefab) { console.error(`${k}: chưa khai capture.prefab trong layout (prefab nguồn) — bỏ`); continue }
      const id = k.includes('@') ? k.split('@')[1] : null
      lines.push(cap.prefab + (id ? '|id=' + id : '') + (cap.live ? '|live=' + cap.live : ''))
    }
    writeFileSync(join(U, 'unity_req.txt'), lines.join('\n') + '\n')
    files.push(ex('unity_export.cs'))
    tail = `var f = System.AppDomain.CurrentDomain.GetData("u2f.export") as System.Func<string, string>;\nvar t0 = System.Diagnostics.Stopwatch.StartNew(); var r = f(OUT + "/u2f/unity_req.txt");\nSystem.IO.File.AppendAllText(OUT + "/u2f/unity_log.txt", System.DateTime.Now.ToString("s") + " export " + t0.ElapsedMilliseconds + "ms\\n" + r + "\\n");\nsb.AppendLine(r);`
  } else if (what === 'harness') {
    // harness = dựng màn bằng dữ liệu mẫu (adapter của project); unity.harness.<tên> = { file, jobsFile }
    const HS = (CFG.unity && CFG.unity.harness) || {}
    const named = !!HS[rest[1]]
    const H = named ? HS[rest[1]] : HS[Object.keys(HS)[0]]
    if (!H) { console.error('cấu hình chưa có unity.harness'); process.exit(2) }
    writeFileSync(join(DATA, H.jobsFile), rest.slice(named ? 2 : 1).join('\n') + '\n')
    files.push(ex('unity_export.cs'), join(DATA, H.file).replace(/\\/g, '/'))
  } else if (what === 'open') {
    // mở màn lúc đang chạy bằng code của project (adapter driver) rồi export bản đang chạy; layout[key].capture = { open, prefab, data }
    const D = CFG.unity && CFG.unity.driver
    if (!D) { console.error('cấu hình chưa có unity.driver (script mở màn của adapter)'); process.exit(2) }
    const layout = loadLayout().screens
    const lines = rest.slice(1).map(k => { const c = (layout[k] || {}).capture || {}; if (!c.open || !c.prefab) { console.error(`${k}: thiếu capture.open / capture.prefab`); return null } return [k, c.open, c.prefab, c.data || ''].join('|') }).filter(Boolean)
    writeFileSync(join(DATA, D.reqFile), lines.join('\n') + '\n')
    files.push(ex('unity_export.cs'), join(DATA, D.file).replace(/\\/g, '/'))
  } else { console.error('u2f unity load | export <key...> | open <key...> | watch | harness [tên] <job...> | rm2d'); process.exit(2) }
  const list = files.map(f => `"${f}"`).join(', ')
  const needPlay = what === 'watch' || what === 'harness' || what === 'open' || (what === 'export' && rest.slice(1).some(k => ((loadLayout().screens[k] || {}).capture || {}).live))
  console.log(`// ==== u2f: dán NGUYÊN đoạn này vào mcp__unity__unity_execute_code (Unity Editor đang mở${needPlay ? ', ĐANG Play mode' : ''}) ====
var OUT = "${outDir}";
System.Type t = null;
foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "AnkleBreaker.UnityMCP.Editor") { t = a.GetType("UnityMCP.Editor.MCPEditorCommands"); break; }
if (t == null) return "LOADER_UNAVAILABLE: không có AnkleBreaker.UnityMCP.Editor — dán thẳng nội dung từng file (thay __U2F_OUT__ = " + OUT + ")";
var m = t.GetMethod("ExecuteCode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
var sb = new System.Text.StringBuilder();
foreach (var file in new[] { ${list} })
{
    var code = System.IO.File.ReadAllText(file).Replace("__U2F_OUT__", OUT);
    var res = m.Invoke(null, new object[] { new System.Collections.Generic.Dictionary<string, object> { { "code", code } } });
    var line = res is System.Collections.IDictionary d ? (d.Contains("result") ? (d["result"] ?? "").ToString() : "") + (d.Contains("error") && d["error"] != null ? " LỖI " + d["error"] : "") : (res ?? "").ToString();
    sb.AppendLine(System.IO.Path.GetFileName(file) + ": " + line.Trim());
}
${tail}
return sb.ToString();`)
}

// ---------------- place ----------------
async function place() {
  const keys = keysArg()
  const lf = join(DATA, CFG.layoutFile || 'layout.json')
  const LJ = JSON.parse(readFileSync(lf, 'utf8'))
  const G = Object.assign({ fw: 1080, fh: 2400, gap: 160, rowGap: 240, pad: 160, padTop: 200, cols: 6 }, CFG.grid || {})
  let pageId = PAGE
  const pageName = opt('page-name')
  if (pageName) {
    const c = await openBridge()
    try {
      pageId = await evalCall(c, `let p = figma.root.children.find(x => x.name === args.n); if (!p) { p = figma.createPage(); p.name = args.n; } return p.id`, { n: pageName }, 'u2f page ' + pageName, 30000)
    } finally { c.close() }
  }
  const section = opt('section', CFG.figma.defaultSection || 'u2f')
  for (const k of keys) {
    if (!LJ.screens[k]) LJ.screens[k] = {}
    const L = LJ.screens[k]
    // --move: chuyển sang page / section mới (vd page test), xếp lại ô lưới
    if (flag('move')) { L.section = section; L.page = pageId !== PAGE ? pageId : undefined; for (const f of ['x', 'y', 'sx', 'sy', 'sw', 'sh']) delete L[f] }
    L.section = L.section || section
    L.page = L.page || (pageId !== PAGE ? pageId : undefined)
    L.frameName = L.frameName || k
    if (opt('source')) L.source = opt('source')
    // cách lấy dữ liệu bước 1: --prefab <Assets/…prefab> [--open <Feature> --preset <dữ liệu đặt sẵn>] [--live <tên GO>] [--popup]
    if (opt('prefab') || opt('open') || opt('live') || opt('preset')) L.capture = Object.assign({}, L.capture, opt('prefab') ? { prefab: opt('prefab') } : {}, opt('open') ? { open: opt('open') } : {}, opt('preset') ? { data: opt('preset') } : {}, opt('live') ? { live: opt('live') } : {})
    if (flag('popup')) L.popup = true
    if (flag('runtime')) L.runtime = true
    if (flag('harness')) L.harness = true
  }
  // đặt frame mới vào ô lưới TRỐNG đầu tiên của section (frame đã có giữ nguyên chỗ), rồi nới khung section cho vừa
  for (const k of keys) {
    const L = LJ.screens[k]
    if (L.x != null && L.y != null) continue
    const same = Object.entries(LJ.screens).filter(([kk, v]) => kk !== k && v.section === L.section && (v.page || PAGE) === (L.page || PAGE) && v.x != null && v.y != null)
    const used = new Set(same.map(([, v]) => Math.round((v.x - G.pad) / (G.fw + G.gap)) + ',' + Math.round((v.y - G.padTop) / (G.fh + G.rowGap))))
    let cell = 0; while (used.has((cell % G.cols) + ',' + Math.floor(cell / G.cols))) cell++
    L.x = G.pad + (cell % G.cols) * (G.fw + G.gap); L.y = G.padTop + Math.floor(cell / G.cols) * (G.fh + G.rowGap)
    const ref = same.find(([, v]) => v.sx != null)
    L.sx = ref ? ref[1].sx : (L.sx ?? 0); L.sy = ref ? ref[1].sy : (L.sy ?? 0)
    const all = [...same.map(([, v]) => v), L]
    const w = Math.max(...all.map(v => v.x + G.fw)) + G.pad, h = Math.max(...all.map(v => v.y + G.fh)) + G.pad
    for (const v of all) { v.sw = Math.max(v.sw || 0, w); v.sh = Math.max(v.sh || 0, h) }
  }
  writeFileSync(lf, JSON.stringify(LJ, null, 1))
  for (const k of keys) { const L = LJ.screens[k]; console.log(`${k} → page ${L.page || PAGE} · section "${L.section}" · (${L.x}, ${L.y}) · frame "${L.frameName}"`) }
}

// ---------------- resolve: key → frame (mapping, kiểm còn sống + đúng màn) ----------------
async function resolve(client, keys, layout) {
  const fm = frameMap()
  const items = keys.map(k => ({ key: k, id: fm[k] && fm[k].id, name: layout[k].frameName, page: layout[k].page || PAGE, section: layout[k].section,
    screen: JSON.parse(readFileSync(join(OUT, 'screens', k + '.json'), 'utf8')).screen }))
  const r = await evalCall(client, FP_JS + `
    const out = {};
    const meta = (f) => { try { return JSON.parse(f.getPluginData('u2f') || 'null') } catch (e) { return null } };
    const old = (f) => { try { return JSON.parse(f.getPluginData('unity') || 'null') } catch (e) { return null } };
    const pages = {};
    for (const it of args.items) {
      let hit = null, how = null;
      if (it.id) { const f = await figma.getNodeByIdAsync(it.id); if (f && !f.removed && f.type === 'FRAME') { const m = meta(f); if (m && m.key === it.key) { hit = f; how = 'id' } } }
      if (!pages[it.page]) { const p = await figma.getNodeByIdAsync(it.page); await p.loadAsync(); pages[it.page] = p }
      const all = [];
      for (const s of pages[it.page].children) { const kids = s.type === 'SECTION' ? s.children : [s]; for (const f of kids) if (f.type === 'FRAME') all.push(f) }
      const byMeta = all.filter(f => { const m = meta(f); return m && m.key === it.key });
      if (!hit && byMeta.length) { hit = byMeta[0]; how = 'pluginData' }
      // frame dựng trước khi có u2f: cùng tên + pluginData 'unity'.screen trùng màn export (không nhận frame lạ chỉ vì trùng tên)
      const legacy = all.filter(f => !meta(f) && f.name === it.name && (!old(f) || old(f).screen === it.screen) && (!it.section || (f.parent.type === 'SECTION' && f.parent.name === it.section)));
      if (!hit && legacy.length === 1) { hit = legacy[0]; how = 'tên (frame cũ)' }
      const dupes = byMeta.filter(f => f !== hit).map(f => f.id).concat(!hit ? [] : legacy.filter(f => f !== hit).map(f => f.id));
      // dh / ch: hash dữ liệu / code lúc dựng; fp: dấu vân tay lúc u2f xử lý xong, fpNow: hiện tại (khác = frame bị sửa ngoài u2f)
      const M = meta(hit) || {};
      const fpNow = hit && M.fp ? u2fFp(hit) : null;
      out[it.key] = hit ? { id: hit.id, how, hash: M.hash || null, dh: M.dh || null, ch: M.ch || null, at: M.at || null, fp: M.fp || null, fpNow,
        fpLines: fpNow && fpNow !== M.fp ? u2fFpLines(hit) : null,   // lệch → gửi dòng fp để chỉ ra node nào đổi
        uat: (old(hit) || {}).at || null, dupes, ambiguous: false } : { id: null, how: null, dupes, ambiguous: legacy.length > 1 };
    }
    return out`, { items }, 'u2f resolve ' + keys.length, 60000)
  for (const k of keys) if (r[k] && r[k].id) fm[k] = { id: r[k].id, page: items.find(i => i.key === k).page, at: new Date().toISOString() }
  saveFrameMap(fm)
  return r
}

// ---------------- lớp sân trận (render camera, không UI) làm nền khoá của frame ----------------
// nguồn: layout[key].world (đường dẫn trong <data>) → out/u2f/world/<key>.png → out/runtime/auto/<key>_world.png (watcher)
function worldOf(k, L) {
  for (const p of [L.world && join(DATA, L.world), join(OUT, 'u2f', 'world', k + '.png'), join(OUT, 'runtime', 'auto', k + '_world.png')]) if (p && existsSync(p)) return p
  return null
}
async function addWorld(frameId, png) {
  const bytes = readFileSync(png)
  const c = await openBridge()
  try {
    return await evalCall(c, `
      let h = null; try { h = figma.getImageByHash(args.sha) ? args.sha : null; } catch (e) {}
      if (!h) h = figma.createImage(figma.base64Decode(args.b64)).hash;
      const f = await figma.getNodeByIdAsync(args.id); if (!f || f.type !== 'FRAME') throw new Error('không thấy frame ' + args.id);
      let w = f.children.find(x => x.getPluginData('world') === '1');
      if (!w) { w = figma.createRectangle(); f.insertChild(0, w); }
      w.name = 'world · ảnh render camera (sân, không phải UI)'; w.resize(f.width, f.height); w.x = 0; w.y = 0;
      w.fills = [{ type: 'IMAGE', imageHash: h, scaleMode: 'FILL' }]; w.setPluginData('world', '1'); w.locked = true;
      w.constraints = { horizontal: 'SCALE', vertical: 'SCALE' };
      return w.id;`, { sha: sha1(bytes), b64: bytes.toString('base64'), id: frameId }, 'u2f world layer', 120000)
  } finally { c.close() }
}

// ---------------- make: component nền, bộ icon, main component theo spec (+ patch riêng project) ----------------
// node u2f.mjs make [--base] [--icons <section,…|all>] [--specs A,B | --for <key…>] [--force]
async function make() {
  const tt = {}
  if (flag('base')) { const r = node('comp_base.mjs', flag('force') ? ['--force', 'Text,Btn-Plate,Button'] : [], 'comp_base'); tt.base = r.ms; console.log(`base: ${sec(r.ms)} ${(lastJson(r.out) && JSON.stringify(lastJson(r.out).base)) || r.err.slice(-300)}`) }
  const ic = opt('icons')
  if (ic) {
    const r = node('icons/push_icons.mjs', ['--steps', 'upload,build,page', ...(ic === 'all' ? [] : ['--only', ic]), ...(flag('force') ? ['--force'] : [])], 'icons')
    tt.icons = r.ms; console.log(`icons: ${sec(r.ms)} exit ${r.code}${r.code ? ' ' + r.err.slice(-300) : ''}`)
  }
  let names = opt('specs') ? opt('specs').split(',') : []
  if (flag('for')) {
    const keys = rest.filter((a, i) => !a.startsWith('--') && rest[i - 1] !== '--icons' && rest[i - 1] !== '--specs')
    const bases = new Set(keys.map(k => k.split('@')[0]))
    for (const name of (CFG.components && CFG.components.order) || []) {
      const f = join(DATA, 'specs', name + '.json'); if (!existsSync(f)) continue
      const sp = JSON.parse(readFileSync(f, 'utf8'))
      const occ = typeof sp.occurrences === 'string' && existsSync(join(DATA, sp.occurrences)) ? JSON.parse(readFileSync(join(DATA, sp.occurrences), 'utf8')).occurrences : []
      if (occ.some(o => bases.has(o.screen.split('@')[0]))) names.push(name)
    }
  }
  // phụ thuộc: component lồng (spec khác) + bộ icon (prop INSTANCE_SWAP / nested Icon-*) → dựng trước, con trước cha
  const specFile = (n) => existsSync(join(DATA, 'specs', n + '.json')) ? 'specs/' + n + '.json' : existsSync(join(DATA, 'specs', n + '.rt.json')) ? 'specs/' + n + '.rt.json' : null
  const depsOf = (n) => {
    const f = specFile(n); if (!f) return { specs: [], icons: [] }
    const sp = JSON.parse(readFileSync(join(DATA, f), 'utf8'))
    const comps = [...(sp.nested || []).map(x => x.component), ...(sp.props || []).filter(p => p.type === 'INSTANCE_SWAP').map(p => p.default)].filter(Boolean)
    return { specs: comps.filter(c => !c.startsWith('Icon-') && c !== 'Text' && c !== 'Button' && specFile(c)), icons: comps.filter(c => c.startsWith('Icon-')).map(c => c.split('/')[0]) }
  }
  const ordered = [], seen = new Set(), iconSets = new Set(), madeIds = []
  const visit = (n) => { if (seen.has(n)) return; seen.add(n); const d = depsOf(n); d.icons.forEach(i => iconSets.add(i)); d.specs.forEach(visit); ordered.push(n) }
  names.forEach(visit)
  // bộ icon còn thiếu trong file → dựng section chứa nó (manifest <data>/icons/manifest.json)
  if (iconSets.size && !flag('no-icons') && existsSync(join(DATA, 'icons', 'manifest.json'))) {
    const st = existsSync(join(DATA, 'icons', 'state.json')) ? JSON.parse(readFileSync(join(DATA, 'icons', 'state.json'), 'utf8')) : { sets: {} }
    const man = JSON.parse(readFileSync(join(DATA, 'icons', 'manifest.json'), 'utf8'))
    const secs = man.sections.filter(s => s.sets.some(x => iconSets.has(x.name) && !(st.sets || {})[x.name])).map(s => s.name)
    if (secs.length) {
      const r = node('icons/push_icons.mjs', ['--steps', 'upload,build,page', '--only', secs.join(',')], 'icons')
      tt.icons = (tt.icons || 0) + r.ms
      console.log(`icons ${secs.join(', ')}: ${sec(r.ms)} exit ${r.code}${r.code ? ' ' + r.err.slice(-300) : ''}`)
    }
  }
  if (ordered.length && !existsSync(join(OUT, 'components', 'registry.json'))) {
    const r = node('comp_base.mjs', [], 'comp_base'); tt.base = r.ms; console.log(`base: ${sec(r.ms)}`)
  }
  for (const name of ordered) {
    const f = specFile(name)
    if (!f) { console.log(`✗ ${name}: không có specs/${name}.json`); continue }
    // --force / --grow chỉ cho component GHI TÊN trong lệnh — component lồng (phụ thuộc) dựng lại sẽ làm mồ côi instance của nó khắp file
    const asked = names.includes(name)
    const r = node('comp_run.mjs', [f, '--make-only', ...(flag('force') && asked ? ['--force'] : []), ...(flag('grow') && asked ? ['--grow'] : [])], 'make ' + name)
    const j = allJson(r.out).find(x => x.make)
    let patch = ''
    const P = (CFG.components && CFG.components.patches || {})[name]
    if (j && P) { const rp = run(process.execPath, [join(DATA, P)], 'patch ' + name); patch = ` · patch ${sec(rp.ms)}${rp.code ? ' LỖI ' + rp.err.slice(-200) : ''}`; r.ms += rp.ms }
    tt[name] = r.ms
    console.log(`${j ? '✓' : '✗'} ${name}: ${sec(r.ms)}${j ? ` · ${j.grown && j.grown.length ? 'thêm variant ' + j.grown.join(' · ') + ' ·' : j.reused ? 'đã có' : 'dựng mới'} ${j.variants} variant` : ' ' + (r.err || r.out).slice(-300)}${patch}`)
    if (j && !j.reused && j.id) madeIds.push(j.id)
  }
  // tên lớp bên trong main vừa dựng theo quy ước file (không '_'); tên Unity giữ ở 'u'
  if (CFG.build?.names !== false) {
    const ids = [...madeIds]
    if (tt.base && existsSync(join(OUT, 'components', 'registry.json'))) for (const v of Object.values(JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8')))) if (v && v.id) ids.push(v.id)
    if (ids.length) {
      const c = await openBridge(), t0 = Date.now()
      try { const r = await namesRun(c, { compIds: ids }); tt.names = Date.now() - t0; console.log(`tên lớp (quy ước): ${r.comps.reduce((a, x) => a + (x.renamed || 0), 0)} lớp trong ${ids.length} component · ${sec(tt.names)}`) }
      catch (e) { console.log('! đặt tên lớp lỗi: ' + String(e.message || e).slice(0, 200)) } finally { c.close() }
    }
  }
  syncProbe(madeIds)
  writeFileSync(join(U, 'make_timing.json'), JSON.stringify(tt, null, 1))
}

// ---------------- run ----------------
function specsFor(keys) {
  const order = (CFG.components && CFG.components.order) || []
  const out = []
  for (const name of order) {
    const f = existsSync(join(DATA, 'specs', name + '.rt.json')) ? 'specs/' + name + '.rt.json' : 'specs/' + name + '.json'
    if (!existsSync(join(DATA, f))) continue
    const sp = JSON.parse(readFileSync(join(DATA, f), 'utf8'))
    const occ = typeof sp.occurrences === 'string' && existsSync(join(DATA, sp.occurrences)) ? JSON.parse(readFileSync(join(DATA, sp.occurrences), 'utf8')).occurrences : (sp.occurrences || [])
    const n = occ.filter(o => keys.includes(o.screen) && !o.coveredBy && !o.keepFlat).length
    if (!n) continue
    // main chưa dựng trong file đang cấu hình → bỏ qua, báo (u2f make --specs <Name>)
    if (!existsSync(join(OUT, 'components', 'reg', name + '.json'))) { out.missing = (out.missing || []).concat(name + ' (' + n + ')'); continue }
    out.push({ name, file: f, n })
  }
  return out
}

async function runKeys(onlyCheck) {
  const keys = keysArg()
  if (!keys.length) { console.error('cần ít nhất 1 key màn'); process.exit(2) }
  // `unity open` chạy bất đồng bộ trong Editor (execute_code trả về ngay): log chưa DONE mà còn mới → chờ tối đa 60 s, khỏi dựng JSON cũ
  const OL = join(U, 'open_log.txt')
  if (existsSync(OL) && Date.now() - statSync(OL).mtimeMs < 180000) {
    const t0 = Date.now()
    while (!/DONE\s*$/.test(readFileSync(OL, 'utf8')) && Date.now() - t0 < 60000) await new Promise(r => setTimeout(r, 500))
    if (!/DONE\s*$/.test(readFileSync(OL, 'utf8'))) console.log('! out/u2f/open_log.txt chưa DONE sau 60 s — bước chụp Unity có thể chưa xong / lỗi, xem log')
  }
  const layout = loadLayout().screens
  const st = loadState()
  const ready = []
  for (const k of keys) {
    if (!layout[k]) { console.log(`✗ ${k}: chưa có trong layout → node u2f.mjs place ${k} [--section S] [--page-name N]`); continue }
    if (!existsSync(join(OUT, 'screens', k + '.json'))) { console.log(`✗ ${k}: chưa có out/screens/${k}.json → chạy bước Unity (node u2f.mjs unity export|harness|watch …) rồi chạy lại`); continue }
    ready.push(k)
  }
  if (!ready.length) return
  // 1) chuẩn hoá (idempotent): chữ scale 0 → ẩn, softness RectMask2D, hook riêng project (vd giá IAP fake store)
  const T = {}; ready.forEach(k => T[k] = { normalize: 0, images: 0, build: 0, components: 0, text: 0, names: 0, check: 0 })
  if (!onlyCheck) {
    const files = ready.map(k => join(OUT, 'screens', k + '.json'))
    let r = py('fix_scale0.py', files); ready.forEach(k => T[k].normalize += r.ms / ready.length)
    r = py('add_csoft.py', files); ready.forEach(k => T[k].normalize += r.ms / ready.length)
    for (const h of (CFG.post || [])) { r = py(join(DATA, h), files, h); ready.forEach(k => T[k].normalize += r.ms / ready.length); if (r.code) console.log(`! hook ${h}: ${r.err.slice(0, 200)}`) }
  }
  const client = await openBridge()
  let res
  try { res = await resolve(client, ready, layout) } finally { client.close() }
  const ch = codeHash()
  // stamp: id frame → meta ghi thêm; cuối bước sửa frame ghi kèm dấu vân tay (fp) — lần sau fp khác = frame bị sửa ngoài u2f
  const built = [], probes = [], keep = new Set(), stamp = new Map()
  for (const k of ready) {
    const L = layout[k]
    const wp = worldOf(k, L)
    const jf = join(OUT, 'screens', k + '.json')
    const where = JSON.stringify([L.frameName, L.page || PAGE, L.section]), wsha = wp ? sha1(readFileSync(wp)) : ''
    const dh = sha1(readFileSync(jf) + where + wsha)              // DỮ LIỆU: JSON màn + chỗ đặt + ảnh sân trận
    const h = sha1(readFileSync(jf) + ch + where + wsha)          // hash gộp kiểu cũ (frame dựng trước khi tách dữ liệu / code)
    const R = res[k] || {}
    if (R.ambiguous) { console.log(`✗ ${k}: nhiều frame cùng tên "${L.frameName}" chưa gắn mapping — xoá / đổi tên bản thừa rồi chạy lại`); continue }
    if (R.dupes && R.dupes.length) console.log(`! ${k}: bản trùng ${R.dupes.join(', ')} (giữ ${R.id}, không tự xoá)`)
    const S = st[k] = Object.assign(st[k] || {}, { key: k, source: sourceOf(L), frameName: L.frameName })
    if (onlyCheck) continue
    // dữ liệu như lần dựng? frame cũ chưa có dh: hash gộp trùng, hoặc JSON không mới hơn lần dựng (chỉ code đổi)
    const sameData = R.dh ? R.dh === dh : (R.hash === h || (!!R.hash && !!R.at && statSync(jf).mtimeMs <= Date.parse(R.at)))
    // frame bị sửa ngoài u2f (người / script khác) → KHÔNG dựng đè, không gắn component (trừ --force)
    if (R.id && R.fp && R.fpNow !== R.fp && !flag('force')) {
      keep.add(k); S.frameId = R.id; S.build = 'giữ: frame đã bị sửa ngoài u2f'
      console.log(`! ${k}: frame đã bị sửa ngoài u2f (dấu vân tay khác lần u2f ghi)${sameData ? '' : ' và Unity ĐÃ ĐỔI'} → giữ nguyên. ` +
        `Dựng đè (mất phần sửa): --force · coi bản hiện tại là chuẩn: node u2f.mjs stamp ${k}`)
      const d = R.fpLines ? fpDiff(R.id, R.fpLines) : null
      if (d) { S.editedDiff = d.slice(0, 20); for (const x of d.slice(0, 5)) console.log(`     ${x.kind} ${x.id}: ${x.old ? x.old.slice(0, 110) : ''}${x.now ? ' → ' + x.now.slice(0, 110) : ''}`); if (d.length > 5) console.log(`     … ${d.length} node khác (state.json → editedDiff)`) }
      continue
    }
    // code dựng đổi mà dữ liệu không đổi → không dựng lại (khỏi dựng đè hàng loạt khi sửa script); áp code mới: --force
    if (R.id && sameData && !flag('force')) {
      const codeNew = R.dh ? R.ch !== ch : R.hash !== h
      S.build = 'không đổi' + (codeNew ? ' (code dựng mới hơn: --force để dựng lại)' : ''); S.frameId = R.id
      if (!R.fp || !R.dh) stamp.set(R.id, R.dh ? {} : { dh, ch: R.hash === h ? ch : null })
      continue
    }
    // frame dựng trước khi có u2f (khớp tên + pluginData 'unity'): JSON không mới hơn lần dựng → chỉ gắn mapping, KHÔNG dựng lại
    // (giữ component đã gắn). Muốn dựng lại bằng code mới: --force
    if (R.id && R.how === 'tên (frame cũ)' && !flag('force') && R.uat && statSync(jf).mtimeMs <= Date.parse(R.uat)) {
      if (flag('plan')) { S.build = 'SẼ nhận frame cũ (không dựng lại)'; S.frameId = R.id; continue }
      stamp.set(R.id, { key: k, hash: h, dh, ch: null, source: S.source, adopted: true, at: new Date().toISOString() })
      S.build = 'nhận frame cũ (không dựng lại)'; S.frameId = R.id; continue
    }
    // frame có sẵn nhưng CHƯA có dấu vân tay (dựng trước khi có chốt chặn): không biết đã bị sửa tay chưa → giữ, trừ --force
    if (R.id && !R.fp && !flag('force')) {
      keep.add(k); S.frameId = R.id; S.build = 'giữ: dữ liệu đổi, frame chưa có dấu vân tay'
      console.log(`! ${k}: Unity đã đổi (${R.dh ? 'dh khác' : 'JSON mới hơn lần dựng'}) nhưng frame dựng trước khi có chốt chặn (chưa có dấu vân tay) — ` +
        `không biết đã bị sửa tay chưa → giữ nguyên. Dựng lại (mất phần sửa nếu có): --force`)
      continue
    }
    if (flag('plan')) { S.build = (R.id ? 'SẼ dựng lại tại chỗ' : 'SẼ tạo mới') + (R.id ? (R.dh ? ' (dh khác)' : ' (JSON mới hơn lần dựng)') : ''); S.frameId = R.id || null; continue }
    const meta = { key: k, hash: h, dh, ch, source: S.source }
    const p = node('push_screen.mjs', ['--screen', k, ...(R.id ? ['--frame-id', R.id] : []), '--meta', JSON.stringify(meta)], 'push ' + k)
    const j = lastJson(p.out)
    if (!j || !j.frameId) { console.log(`✗ ${k}: dựng lỗi ${(p.err || p.out).slice(-300)}`); S.error = 'build'; saveState(st); continue }
    T[k].images = j.timing.images; T[k].build = j.timing.build
    S.frameId = j.frameId; S.build = R.id ? 'dựng lại tại chỗ' : 'tạo mới'; S.images = j.images; S.stats = j.stats; S.hash = h; delete S.error
    if (j.probeId) probes.push(j.probeId)
    if (wp) { const tw = Date.now(); S.world = await addWorld(j.frameId, wp); T[k].images += Date.now() - tw }
    const fm = frameMap(); fm[k] = { id: j.frameId, page: L.page || PAGE, at: new Date().toISOString() }; saveFrameMap(fm)
    stamp.set(j.frameId, {})
    built.push(k); saveState(st)
  }
  // 2) component (chỉ màn vừa dựng, hoặc --components): rt_occ → comp_run theo thứ tự cấu hình → nút / chữ → khớp chữ
  // --plan: chỉ in quyết định từng màn, KHÔNG ghi Figma, không lưu checkpoint
  if (flag('plan')) {
    for (const k of ready) if (st[k]) console.log(`${k} | ${st[k].frameId || '(chưa có frame)'} | ${st[k].build || '-'}${stamp.has(st[k].frameId) ? ' · sẽ ghi dấu vân tay' : ''}`)
    return
  }
  const compKeys = (flag('components') ? ready : built).filter(k => !keep.has(k) && st[k] && st[k].frameId && !st[k].error)
  if (!onlyCheck && !flag('no-components') && compKeys.length) {
    let r = py('rt_occ.py', [])
    for (const k of compKeys) T[k].components += r.ms / compKeys.length
    // chỗ dùng của component dựng riêng (script occ của project) — chạy lại để có màn mới
    for (const h of (CFG.components && CFG.components.occHooks) || []) {
      r = py(join(DATA, h), [], h); for (const k of compKeys) T[k].components += r.ms / compKeys.length
      if (r.code) console.log(`! occ hook ${h}: ${r.err.slice(-200)}`)
    }
    const swaps = {}
    const skipSpecs = new Set((opt('skip') || '').split(',').filter(Boolean))   // --skip A,B: bỏ component này (vd thử rồi gỡ)
    const SP0 = specsFor(compKeys), SP = SP0.filter(x => !skipSpecs.has(x.name)); SP.missing = SP0.missing
    if (SP.missing) console.log(`! component chưa dựng trong file (chỗ dùng giữ phẳng): ${SP.missing.join(', ')} → node u2f.mjs make --specs <tên>`)
    for (const sp of SP) {
      r = node('comp_run.mjs', [sp.file, '--swap-only', '--screens', compKeys.join(',')], 'comp ' + sp.name)
      const j = lastJson(r.out)
      for (const k of compKeys) T[k].components += r.ms / compKeys.length
      if (j) swaps[sp.name] = { perScreen: j.perScreen || [], keptFlat: j.keptFlat || [] }
      else swaps[sp.name] = { error: (r.err || r.out).slice(-200) }
    }
    const baseReg = existsSync(join(OUT, 'components', 'registry.json')) ? JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8')) : {}
    for (const rule of ((CFG.rules && CFG.rules.swapRules) || []).filter(r => (r === 'button' ? baseReg.Button : baseReg.Text) || (console.log(`! luật ${r}: chưa có component nền → node u2f.mjs make --base`), false))) {
      r = node('swap.mjs', ['--rule', rule, '--screens', compKeys.join(',')], 'swap ' + rule)
      for (const k of compKeys) T[k].components += r.ms / compKeys.length
      // swap.mjs in mảng [{ screen, found, swapped, … }] (in đẹp nhiều dòng)
      let arr = null; const i0 = r.out.indexOf('\n['); try { arr = JSON.parse(i0 >= 0 ? r.out.slice(i0 + 1) : r.out.trim()) } catch (e) {}
      swaps['rule:' + rule] = Array.isArray(arr) ? { perScreen: arr.map(x => ({ screen: x.screen, items: x.found || 0, swapped: x.swapped || 0, reverted: (x.reverted || []).length || 0, missing: (x.missing || []).length || 0 })) } : { error: (r.err || r.out).slice(-200) }
    }
    r = node('text_fix.mjs', compKeys, 'text_fix'); for (const k of compKeys) T[k].text += r.ms / compKeys.length
    const tf = allJson(r.out)
    for (const k of compKeys) {
      // kết quả component THEO TỪNG MÀN (comp_run trả perScreen; keptFlat = chỗ dùng giữ phẳng vì Image.Filled dở)
      const mine = Object.entries(swaps).map(([n, s]) => [n, s.error ? { error: s.error }
        : Object.assign({}, (s.perScreen || []).find(p => p.screen === k) || {}, { keptFlat: (s.keptFlat || []).filter(x => x.startsWith(k + ' ')) })])
        .filter(([, v]) => v.error || v.items || (v.keptFlat || []).length)
      st[k].components = Object.fromEntries(mine)
      const sum = (f) => mine.reduce((a, [, v]) => a + (v[f] || 0), 0)
      st[k].componentTotals = { items: sum('items'), swapped: sum('swapped'), reverted: sum('reverted'), missing: sum('missing'), failed: sum('failed'),
        keptFlat: mine.reduce((a, [, v]) => a + (v.keptFlat || []).length, 0), errors: mine.filter(([, v]) => v.error).map(([n]) => n) }
      st[k].textFix = tf.find(x => x.screen === k) || null
    }
    saveState(st)
    for (const k of compKeys) if (!stamp.has(st[k].frameId)) stamp.set(st[k].frameId, {})
  }
  // tên layer theo quy ước file (không '_', tên Unity giữ ở 'u') cho frame vừa dựng / gắn component trong lần chạy này
  const nameIds = [...new Set([...built, ...compKeys].map(k => st[k] && st[k].frameId).filter(Boolean))]
  if (CFG.build?.names !== false && nameIds.length) {
    const c = await openBridge(), t0 = Date.now()
    try {
      const r = await namesRun(c, { frameIds: nameIds })
      for (const x of r.frames) {
        const k = Object.keys(st).find(q => st[q] && st[q].frameId === x.id)
        if (k) { st[k].names = { renamed: x.renamed, total: x.total, bad: x.bad.length }; if (T[k]) T[k].names = (Date.now() - t0) / nameIds.length }
      }
    } catch (e) { console.log('! đặt tên layer lỗi: ' + String(e.message || e).slice(0, 200)) } finally { c.close() }
  }
  // ghi dấu vân tay (fp) của trạng thái u2f vừa xử lý xong (+ meta nhận frame cũ / nâng cấp dh)
  if (stamp.size) {
    const c = await openBridge()
    try { await fpStamp(c, [...stamp].map(([id, meta]) => ({ id, meta }))) } catch (e) { console.log('! ghi dấu vân tay lỗi: ' + String(e.message || e).slice(0, 200)) }
    finally { c.close() }
  }
  // 3) so ảnh (tuần tự, khoá export)
  if (!flag('no-check')) {
    const r = node('check_frame.mjs', ready, 'check')
    for (const j of allJson(r.out)) {
      const S = st[j.screen]; if (!S) continue
      T[j.screen].check = j.exportMs || 0
      S.check = { pct: j.pct ?? null, popupPct: j.popupPct ?? null, masked: j.masked || 0, error: j.error || null, note: j.note || null, at: new Date().toISOString() }
      const pass = (CFG.check && CFG.check.pctPass) || 2
      const val = j.popupPct != null ? j.popupPct : j.pct
      S.verified = S.source !== 'derived' && S.source !== 'figma-old' && val != null && val <= pass
    }
  }
  // 4) nghiệm thu frame trên Figma (CHỈ ĐỌC, scripts/audit.mjs): rác còn sót, cụm lặp phẳng, detach + component của file
  const audited = new Set()
  if (!onlyCheck && !flag('no-audit')) {
    const ak = ready.filter(k => st[k] && st[k].frameId && !st[k].error)
    const ms = auditKeys(ak, st)
    for (const k of ak) { T[k].audit = ms / ak.length; if (st[k].audit) audited.add(k) }
  }
  for (const k of ready) {
    const S = st[k]; if (!S) continue
    S.timing = Object.fromEntries(Object.entries(T[k]).map(([a, b]) => [a, Math.round(b)]))
    if (/^(tạo mới|dựng lại)/.test(S.build || '')) S.lastBuild = { at: new Date().toISOString(), build: S.build, timing: S.timing }
    S.at = new Date().toISOString()
    const c = S.check || {}
    const ct = S.componentTotals
    console.log(`${S.error ? '✗' : '✓'} ${k} | ${SRC_VI[S.source] || S.source}${S.verified ? ' · đã đối chiếu Unity' : ' · CHƯA KIỂM CHỨNG'} | ${S.build || '-'}${S.images && /^(tạo mới|dựng lại)/.test(S.build || '') ? ` (ảnh lên ${S.images.uploaded}/${S.images.checked})` : ''} | ${ct ? `component ${ct.swapped} gắn / ${ct.reverted + (ct.keptFlat || 0)} giữ phẳng${ct.missing ? ` / ${ct.missing} nằm trong instance cha` : ''}${ct.errors && ct.errors.length ? ' / LỖI ' + ct.errors.join(',') : ''}` : 'component -'} | lệch ${c.pct ?? '-'}%${c.popupPct != null ? ` (popup ${c.popupPct}%)` : ''}${c.masked ? ` · bỏ ${c.masked} vùng hook sửa` : ''}${c.error ? ' LỖI ' + c.error : ''}${audited.has(k) ? ' | ' + auditText(S.audit) : ''} | ` +
      Object.entries(S.timing).filter(([, v]) => v).map(([a, v]) => `${a} ${sec(v)}`).join(' · '))
  }
  saveState(st)
  // cụm lặp cùng cấu trúc (hàng / thẻ / ô) chưa thành component → nhắc tạo (user 2026-10-07: "những row như này nên tạo component")
  if (!onlyCheck) {
    const d = py('discover.py', ready, 'discover')
    const hits = d.out.split(/\r?\n/).filter(l => /^\[\d+\]/.test(l))
    if (hits.length) console.log(`GỢI Ý COMPONENT: ${hits.length} cụm lặp chưa thành component — ${hits.slice(0, 3).map(l => l.replace(/^\[(\d+)\] ([^·]+)·.*/, '[$1] $2').trim()).join(' · ')}` +
      ` → node u2f.mjs discover ${ready.join(' ')} (xem chi tiết), rồi --spec <id> --name <Tên> → make --specs → run --components`)
  }
  syncProbe(probes)
}

// ---------------- kiểm đồng bộ server ----------------
// App Figma desktop có thể ngừng lưu lên server mà không báo (2026-10-06: mất cả buổi chiều, file vượt giới hạn bộ nhớ).
// Sau mỗi lô có ghi: lấy 1 node VỪA TẠO, ghi out/u2f/sync_probe.json + in lệnh cho Claude hỏi REST (script node không có token REST).
function syncProbe(ids) {
  if (!ids.length) return
  const probe = { fileKey: CFG.figma.fileKey, nodeId: ids[ids.length - 1], at: new Date().toISOString() }
  writeFileSync(join(U, 'sync_probe.json'), JSON.stringify(probe, null, 1))
  console.log(`ĐỒNG BỘ: kiểm server bằng mcp__figma-user__get_metadata(fileKey=${probe.fileKey}, nodeId=${probe.nodeId}) — ` +
    'không thấy → đợi 60 s hỏi lại; vẫn không thấy → DỪNG mọi lệnh ghi, báo người dùng (app có thể đã ngừng lưu lên server)')
}

// ---------------- report ----------------
function report() {
  // report.md / .json luôn gồm MỌI màn trong checkpoint; key truyền vào chỉ chọn dòng in ra màn hình
  const st = loadState(); const pick = keysArg()
  const rows = Object.keys(st).map(k => st[k]).filter(Boolean)
  const md = ['# Báo cáo Unity → Figma', '', `Thư mục data: \`${DATA}\` · ${new Date().toISOString()}`, '',
    '| màn | nguồn layout | kiểm chứng | lần chạy cuối | component gắn / giữ phẳng | lệch % (popup %) | nghiệm thu | lần dựng gần nhất (s) | lần chạy cuối (s) | lỗi |', '|---|---|---|---|---|---|---|---|---|---|',
    ...rows.map(S => { const c = S.check || {}; const ct = S.componentTotals || {}; const t = S.timing || {}
      return `| \`${S.key}\` | ${SRC_VI[S.source] || S.source} | ${S.verified ? 'đã đối chiếu' : '**chưa**'} | ${S.build || '-'} | ${ct.swapped ?? '-'} / ${ct.reverted ?? '-'} | ${c.pct ?? '-'}${c.popupPct != null ? ` (${c.popupPct})` : ''} | ${S.audit ? auditText(S.audit).replace(/^nghiệm thu:? ?/, '') : '-'} | ${S.lastBuild ? Object.entries(S.lastBuild.timing).filter(([, v]) => v).map(([a, v]) => `${a} ${(v / 1000).toFixed(1)}`).join(', ') : '-'} | ${Object.entries(t).filter(([, v]) => v).map(([a, v]) => `${a} ${(v / 1000).toFixed(1)}`).join(', ')} | ${S.error || c.error || ''} |` }),
    '', '## Component giữ phẳng (lý do)', '',
    ...rows.flatMap(S => Object.entries(S.components || {}).flatMap(([n, v]) => [
      ...(v.revertedWhy || []).map(r => `- \`${S.key}\` ${n} \`${r.path}\`: ${(r.why || [r.layer + ' lệch ' + r.worst]).join('; ')}`),
      ...(v.keptFlat || []).map(x => `- \`${S.key}\` ${n}: ${x.slice(S.key.length + 1)} (Image.Filled dở)`),
      ...(v.error ? [`- \`${S.key}\` ${n}: LỖI ${String(v.error).slice(0, 160)}`] : [])])),
    '', '## Nghiệm thu frame (rác còn sót, cụm lặp phẳng) — `node u2f.mjs audit`', '',
    ...rows.filter(S => S.audit && !S.audit.clean).flatMap(S => [`- \`${S.key}\` (${S.audit.at}): ${auditText(S.audit).replace(/^nghiệm thu:? ?/, '')}`,
      ...(S.audit.flat || []).slice(0, 8).map(x => `  - cụm lặp phẳng: ${x}`),
      ...Object.entries(S.audit.ex || {}).map(([k, v]) => `  - ${k}: ${v.map(p => '`' + p.split('/').slice(-3).join('/') + '`').join(', ')}`)]),
    ...auditComponentsMd()]
  writeFileSync(join(U, 'report.md'), md.join('\n') + '\n')
  writeFileSync(join(U, 'report.json'), JSON.stringify(rows, null, 1))
  console.log(join(U, 'report.md'))
  if (pick.length) for (const l of md) if (pick.some(k => l.includes('`' + k + '`'))) console.log(l)
}

// pages: tạo / đặt tên page theo cấu hình (figma.pageNames = { screens, components, icons }) rồi ghi id vào u2f.config.json
async function pages() {
  const names = Object.assign({ screens: 'Screens', components: 'UI Components', icons: 'Icons' }, CFG.figma.pageNames || {})
  const c = await openBridge()
  let ids
  try {
    ids = await evalCall(c, `const out = {}; const all = figma.root.children;
      for (const [k, name] of Object.entries(args.names)) {
        let p = all.find(x => x.name === name) || (args.ids[k] && all.find(x => x.id === args.ids[k]));
        if (!p && k === 'screens' && all.length === 1 && /^Page 1$/.test(all[0].name)) p = all[0];
        if (!p) p = figma.createPage();
        if (p.name !== name) p.name = name;
        out[k] = p.id;
      } return out`, { names, ids: CFG.figma.pages || {} }, 'u2f pages', 30000)
  } finally { c.close() }
  const cf = join(DATA, 'u2f.config.json'); const raw = JSON.parse(readFileSync(cf, 'utf8'))
  raw.figma.pages = Object.assign({}, raw.figma.pages, ids); writeFileSync(cf, JSON.stringify(raw, null, 1))
  console.log('pages', JSON.stringify(ids))
}
// rename: đổi tên component đồng bộ — Figma (theo id) + specs (+ .occ / .rt / .rt.occ) + reg + cấu hình + spec khác lồng / phủ nó.
// `make` tìm main theo TÊN để dùng lại → đổi lệch một chỗ là lần make sau dựng main TRÙNG. --dry: chỉ in việc sẽ làm.
// Component nền (Text · Btn-Plate · Button): khoá registry là VAI TRÒ, chỉ đổi tên hiện (registry[vai trò].name + components.base.*.name).
// Không có reg → tìm trên page component đúng 1 main cùng tên (≥ 2 → từ chối).
const coverName = (cb) => (cb && typeof cb === 'object') ? cb.component : cb
const rjf = (f) => JSON.parse(readFileSync(f, 'utf8'))
async function mainIdByName(name) {
  const c = await openBridge()
  try {
    return await evalCall(c, `const p = await figma.getNodeByIdAsync(args.page); await p.loadAsync();
      const hits = p.findAll(n => (n.type === 'COMPONENT_SET' || (n.type === 'COMPONENT' && n.parent.type !== 'COMPONENT_SET')) && n.name === args.name);
      return hits.map(n => n.id)`, { page: (CFG.figma.pages && CFG.figma.pages.components) || '1:2', name }, 'u2f find main ' + name, 60000)
  } finally { c.close() }
}
async function rename() {
  const [from, to] = keysArg()
  if (!from || !to) { console.error('u2f rename <Tên cũ> <Tên mới> [--dry]'); process.exit(2) }
  const dry = flag('dry'), plan = []
  const SP = join(DATA, 'specs'), REG = join(OUT, 'components', 'reg'), RF = join(OUT, 'components', 'registry.json')
  const wj = (f, o) => { if (!dry) writeFileSync(f, JSON.stringify(o, null, 1)) }
  const cf = join(DATA, 'u2f.config.json'), cfg = rjf(cf), C = cfg.components = cfg.components || {}
  const registry = existsSync(RF) ? rjf(RF) : {}
  const ROLE_CFG = { Text: 'text', 'Btn-Plate': 'plate', Button: 'button' }
  const role = Object.keys(ROLE_CFG).find(r => registry[r] && (registry[r].name || r) === from)
  let id = null
  if (role) {
    // component nền: specs / code dùng khoá vai trò → không đụng; chỉ đổi tên hiện
    id = registry[role].id
    plan.push(`registry.json: ${role}.name ${from} → ${to} (khoá vai trò giữ nguyên)`)
    registry[role].name = to; wj(RF, registry)
    const B = C.base && C.base[ROLE_CFG[role]]
    if (B) { B.name = to; plan.push(`u2f.config.json: components.base.${ROLE_CFG[role]}.name`) }
    wj(cf, cfg)
  } else {
    if (existsSync(join(SP, to + '.json')) || existsSync(join(REG, to + '.json'))) { console.error(`đã có ${to} (spec hoặc reg) — chọn tên khác`); process.exit(2) }
    // 1) file spec của chính nó
    for (const suf of ['.json', '.occ.json', '.rt.json', '.rt.occ.json']) {
      const f = join(SP, from + suf); if (!existsSync(f)) continue
      const o = rjf(f)
      if (o.name === from) o.name = to
      if (typeof o.occurrences === 'string') o.occurrences = o.occurrences.replace(`specs/${from}.`, `specs/${to}.`)
      plan.push(`specs/${from}${suf} → specs/${to}${suf}`)
      if (!dry) { writeFileSync(join(SP, to + suf), JSON.stringify(o, null, 1)); unlinkSync(f) }
    }
    // 2) spec khác: nested / coveredBy (chuỗi hoặc { component, path }) trỏ tới tên cũ
    for (const f of readdirSync(SP).filter(f => f.endsWith('.json'))) {
      if (dry && f.startsWith(from + '.')) continue
      const p = join(SP, f)
      let o; try { o = rjf(p) } catch (e) { continue }
      let n = 0
      for (const x of o.nested || []) if (x.component === from) { x.component = to; n++ }
      for (const x of Array.isArray(o.occurrences) ? o.occurrences : []) {
        if (x.coveredBy === from) { x.coveredBy = to; n++ } else if (x.coveredBy && typeof x.coveredBy === 'object' && x.coveredBy.component === from) { x.coveredBy.component = to; n++ }
      }
      if (n) { plan.push(`specs/${f}: ${n} chỗ trỏ ${from} → ${to}`); wj(p, o) }
    }
    // 3) reg (id main / variant / property)
    for (const suf of ['.json', '.swap.json']) {
      const f = join(REG, from + suf); if (!existsSync(f)) continue
      let o = rjf(f)
      if (suf === '.json') { id = o[from] && o[from].id; o = { [to]: o[from] } }
      plan.push(`reg/${from}${suf} → reg/${to}${suf}`)
      if (!dry) { writeFileSync(join(REG, to + suf), JSON.stringify(o, null, 1)); unlinkSync(f) }
    }
    // 4) cấu hình
    if ((C.order || []).includes(from)) { C.order = C.order.map(x => x === from ? to : x); plan.push('u2f.config.json: components.order') }
    if (C.patches && C.patches[from]) { C.patches[to] = C.patches[from]; delete C.patches[from]; plan.push('u2f.config.json: components.patches') }
    wj(cf, cfg)
  }
  // 5) Figma: theo id (reg / registry); không có id → đúng 1 main cùng tên trên page component
  if (!id) {
    const ids = await mainIdByName(from)
    if (ids.length === 1) { id = ids[0]; plan.push(`(không có reg — tìm theo tên trên page component: ${id})`) }
    else plan.push(ids.length ? `! ${ids.length} main tên "${from}" (${ids.join(', ')}) → KHÔNG đổi trên Figma, gộp / xoá bản thừa trước` : `! không thấy main "${from}" trên page component`)
  }
  if (id) {
    plan.push(`Figma: đổi tên ${id} ${from} → ${to}`)
    if (!dry) {
      const c = await openBridge()
      try { await evalCall(c, `const n = await figma.getNodeByIdAsync(args.id); if (!n) throw new Error('không thấy ' + args.id); n.name = args.to; return n.id`, { id, to }, `u2f rename ${from} → ${to}`, 30000) }
      finally { c.close() }
    }
  }
  // script riêng của project còn nhắc tên cũ → chỉ báo, không tự sửa code (component nền: code dùng khoá vai trò, khỏi báo)
  const warn = []
  for (const dir of role ? [] : ['adapter/patch', 'adapter', '.']) {
    const d = join(DATA, dir); if (!existsSync(d)) continue
    for (const f of readdirSync(d).filter(f => /\.(mjs|js|py)$/.test(f))) if (readFileSync(join(d, f), 'utf8').includes(from)) warn.push(join(dir, f))
  }
  console.log((dry ? '[dry] ' : '') + plan.join('\n' + (dry ? '[dry] ' : '')))
  if (warn.length) console.log(`! script riêng còn nhắc "${from}" (sửa tay nếu nó đọc reg / spec theo tên): ${warn.join(', ')}`)
  // tên layer instance trên màn do `names` đặt theo {comp} → không tự theo tên main mới
  if (!dry && id) console.log(`tiếp: node u2f.mjs names <các màn dùng ${to}> để tên layer instance theo tên mới`)
  if (!dry && id) syncProbe([id])
}
// drop: gỡ component ĐÃ XOÁ trên Figma khỏi data — specs + reg chuyển vào archive/<ngày>/, bỏ khỏi components.order / patches,
// bỏ dấu coveredBy trỏ nó (chỗ dùng bên trong thành chỗ dùng riêng, lần gắn sau sẽ gắn). Main còn trên Figma → từ chối (trừ --force).
// Main đã xoá vẫn lấy được theo id (Figma giữ để khôi phục instance) nhưng không còn nằm trong page nào → coi là đã xoá.
async function drop() {
  const names = keysArg(), dry = flag('dry')
  if (!names.length) { console.error('u2f drop <Tên…> [--dry] [--force]'); process.exit(2) }
  const SP = join(DATA, 'specs'), REG = join(OUT, 'components', 'reg')
  const AR = join(DATA, 'archive', new Date().toISOString().slice(0, 10))
  const cf = join(DATA, 'u2f.config.json'), cfg = rjf(cf), C = cfg.components = cfg.components || {}
  const plan = []
  // còn sống trên Figma?
  const ids = Object.fromEntries(names.map(n => { const f = join(REG, n + '.json'); return [n, existsSync(f) ? (rjf(f)[n] || {}).id : null] }))
  const c = await openBridge()
  let alive = {}
  try { alive = await evalCall(c, `const o = {}; for (const [n, id] of Object.entries(args.ids)) { if (!id) continue; const x = await figma.getNodeByIdAsync(id); let pg = x; while (pg && pg.type !== 'PAGE') pg = pg.parent; o[n] = !!(x && !x.removed && pg) } return o`, { ids }, 'u2f drop check', 30000) }
  finally { c.close() }
  for (const n of names) {
    if (alive[n] && !flag('force')) { console.log(`✗ ${n}: main ${ids[n]} vẫn còn trên Figma — xoá trên Figma trước (hỏi người dùng), hoặc --force`); continue }
    for (const [dir, sub] of [[SP, 'specs'], [REG, 'reg']]) {
      if (!existsSync(dir)) continue
      for (const f of readdirSync(dir).filter(f => f.startsWith(n + '.'))) {
        plan.push(`${sub}/${f} → archive/${AR.slice(-10)}/${sub}/`)
        if (!dry) { mkdirSync(join(AR, sub), { recursive: true }); writeFileSync(join(AR, sub, f), readFileSync(join(dir, f))); unlinkSync(join(dir, f)) }
      }
    }
    if ((C.order || []).includes(n)) { C.order = C.order.filter(x => x !== n); plan.push(`u2f.config.json: bỏ ${n} khỏi components.order`) }
    if (C.patches && C.patches[n]) { plan.push(`u2f.config.json: bỏ components.patches.${n} (${C.patches[n]})`); delete C.patches[n] }
  }
  const gone = new Set(names.filter(n => !(alive[n] && !flag('force'))))
  if (!dry) writeFileSync(cf, JSON.stringify(cfg, null, 1))
  for (const f of existsSync(SP) ? readdirSync(SP).filter(f => f.endsWith('.json')) : []) {
    const p = join(SP, f); let o; try { o = rjf(p) } catch (e) { continue }
    let n = 0
    for (const x of Array.isArray(o.occurrences) ? o.occurrences : []) if (x.coveredBy && gone.has(coverName(x.coveredBy))) { delete x.coveredBy; n++ }
    const nest = (o.nested || []).filter(x => gone.has(x.component)).map(x => x.layer || (x.layers || []).join('+'))
    if (nest.length) plan.push(`! specs/${f} còn lồng component đã xoá ở ${nest.join(', ')} — sửa spec tay`)
    if (n) { plan.push(`specs/${f}: bỏ ${n} dấu coveredBy (chỗ dùng thành chỗ dùng riêng)`); if (!dry) writeFileSync(p, JSON.stringify(o, null, 1)) }
  }
  console.log((dry ? '[dry] ' : '') + plan.join('\n' + (dry ? '[dry] ' : '')))
  const warn = []
  for (const dir of ['adapter/patch', 'adapter', '.']) {
    const d = join(DATA, dir); if (!existsSync(d)) continue
    for (const f of readdirSync(d).filter(f => /\.(mjs|js|py)$/.test(f))) if (names.some(n => readFileSync(join(d, f), 'utf8').includes(n))) warn.push(join(dir, f))
  }
  if (warn.length) console.log(`! script riêng còn nhắc tên đã gỡ (không còn dùng thì chuyển vào archive tay): ${warn.join(', ')}`)
}
// ---------------- nghiệm thu (scripts/audit.mjs, CHỈ ĐỌC) → gộp theo màn vào checkpoint ----------------
const AUDIT_VI = { hidden: 'ẩn', alpha0: 'α0', invisible: 'vô hình', empty: 'khung rỗng', zero: 'cỡ 0', emptyText: 'chữ rỗng', detached: 'detach', flat: 'cụm lặp phẳng' }
const auditText = (A) => !A ? 'nghiệm thu -' : A.error ? 'nghiệm thu LỖI ' + A.error : A.clean ? 'nghiệm thu sạch'
  : 'nghiệm thu: ' + Object.entries(A.n).filter(([k, v]) => v && AUDIT_VI[k]).map(([k, v]) => `${AUDIT_VI[k]} ${v}`).join(' · ')
function auditKeys(keys, st, extra = [], echo = false) {
  if (!keys.length && !extra.includes('--all') && !echo) return 0   // lệnh `audit` không key = mọi frame trong frames.json
  const t0 = Date.now(), r = node('audit.mjs', [...keys, ...extra], 'audit')
  if (echo) { process.stdout.write(r.out); process.stderr.write(r.err) }
  const f = join(U, 'audit.json')
  if (r.code === 2 || !existsSync(f) || statSync(f).mtimeMs < t0) { console.log('! nghiệm thu lỗi: ' + (r.err || r.out).trim().slice(-200)); return r.ms }
  const a = JSON.parse(readFileSync(f, 'utf8'))
  for (const x of a.frames || []) {
    const S = st[x.key]; if (!S) continue
    if (x.error) { S.audit = { at: a.at, error: x.error }; continue }
    const n = { hidden: x.hidden.roots, alpha0: x.opacity0.n, invisible: x.invisible.n, empty: x.empty.n, zero: x.zero.n, emptyText: x.emptyText.n,
      detached: x.detached.n, flat: x.flat.length, wrapped: x.wrapped.length }
    S.audit = { at: a.at, n, clean: !Object.entries(n).some(([k, v]) => v && AUDIT_VI[k]),
      flat: x.flat.map(g => `${g.name} × ${g.count} @ ${g.path.startsWith(x.name + '/') ? g.path.slice(x.name.length + 1) : g.path}`),   // tên frame có thể chứa '/'
      ex: Object.fromEntries(['hidden', 'opacity0', 'invisible', 'empty', 'zero', 'emptyText', 'detached'].filter(k => x[k].ex.length).map(k => [k, x[k].ex])) }
  }
  saveState(st)
  const c = a.components || {}
  const issues = ['dupNames', 'outsideSection', 'strayMains', 'unused', 'noDescription', 'badNames', 'badProps'].filter(k => (c[k] || []).length)
  if (issues.length && !echo) console.log('NGHIỆM THU component của file: ' + issues.map(k => `${k} ${c[k].length}`).join(' · ') + ' → node u2f.mjs audit (chi tiết)')
  return r.ms
}
// mục component của file trong report (lần nghiệm thu gần nhất)
function auditComponentsMd() {
  const f = join(U, 'audit.json'); if (!existsSync(f)) return []
  const c = JSON.parse(readFileSync(f, 'utf8')).components || {}
  const ks = ['dupNames', 'outsideSection', 'strayMains', 'unused', 'noDescription', 'badNames', 'badProps']
  return ['', `## Component của file (nghiệm thu ${JSON.parse(readFileSync(f, 'utf8')).at})`, '', `${c.sets || 0} set + ${c.singles || 0} lẻ`,
    ...ks.filter(k => (c[k] || []).length).map(k => `- ${k} (${c[k].length}): ${c[k].slice(0, 12).join(' · ')}`)]
}
// stamp: coi trạng thái HIỆN TẠI của frame là chuẩn u2f (sau khi sửa có chủ đích / chạy script sửa frame ngoài run).
// Sau đó `run` lại được phép dựng đè frame khi Unity đổi (phần sửa sẽ mất) — chỉ stamp khi chấp nhận điều đó.
// fpdiff: node nào khác so với lần u2f ghi dấu vân tay (đọc dòng fp đã lưu ở out/u2f/fp/)
async function fpdiffCmd() {
  const keys = keysArg(), fm = frameMap(), ids = keys.map(k => fm[k] && fm[k].id).filter(Boolean)
  const c = await openBridge()
  try {
    const L = await fpLines(c, ids)
    for (const k of keys) {
      const id = fm[k] && fm[k].id; if (!id || !L[id]) { console.log(`✗ ${k}: không thấy frame`); continue }
      const d = fpDiff(id, L[id])
      if (d == null) { console.log(`? ${k}: chưa có dòng fp đã lưu (stamp trước)`); continue }
      console.log(`${d.length ? '!' : '✓'} ${k}: ${d.length} node khác`)
      for (const x of d.slice(0, 20)) console.log(`     ${x.kind} ${x.id}: ${x.old || ''}${x.now ? ' → ' + x.now : ''}`)
    }
  } finally { c.close() }
}
async function stampCmd() {
  const keys = keysArg(); if (!keys.length) { console.error('u2f stamp <key…>'); process.exit(2) }
  const fm = frameMap(), miss = keys.filter(k => !(fm[k] && fm[k].id))
  if (miss.length) console.log('! chưa có mapping (chạy run trước): ' + miss.join(', '))
  const c = await openBridge()
  try { const r = await fpStamp(c, keys.filter(k => !miss.includes(k)).map(k => ({ id: fm[k].id }))); console.log(`stamp ${Object.keys(r || {}).length} frame`) }
  finally { c.close() }
}
// ---------------- tên layer theo quy ước file (scripts/names.js) ----------------
// luật: <data>/adapter/names.json → rules (đường dẫn khác: cấu hình names.rules); không có file → chỉ luật có sẵn + đổi kiểu chung
function namesRules() {
  const f = join(DATA, (CFG.names && CFG.names.rules) || join('adapter', 'names.json'))
  return existsSync(f) ? (JSON.parse(readFileSync(f, 'utf8')).rules || []) : []
}
async function namesRun(client, { frameIds = [], compIds = [], pageIds = [], dry = false }) {
  return evalCall(client, readFileSync(join(SKILL, 'names.js'), 'utf8'), { frameIds, compIds, pageIds, rules: namesRules(), dry, maxEx: flag('all-ex') ? 100000 : 8 },
    `u2f names ${frameIds.length} frame · ${compIds.length + pageIds.length} comp/page${dry ? ' (dry)' : ''}`, 280000)
}
// names <key…> [--dry] [--comp all|components|icons|A,B]: đổi tên layer frame màn / lớp trong main. Frame chưa bị sửa ngoài u2f
// (có fp, khớp) được ghi lại fp sau khi đổi; frame chưa có fp giữ nguyên "chưa có fp" (chốt chặn của run không đổi)
async function namesCmd() {
  const keys = keysArg(), dry = flag('dry'), fm = frameMap(), cs = opt('comp')
  const miss = keys.filter(k => !(fm[k] && fm[k].id)); if (miss.length) console.log('! chưa có mapping (chạy run trước): ' + miss.join(', '))
  const ids = keys.filter(k => !miss.includes(k)).map(k => fm[k].id)
  const P2 = CFG.figma.pages || {}, compIds = [], pageIds = []
  if (cs === 'all') pageIds.push(...[P2.components, P2.icons].filter(Boolean))
  else if (cs === 'components' || cs === 'icons') { if (P2[cs]) pageIds.push(P2[cs]) }
  else if (cs) {
    const reg = existsSync(join(OUT, 'components', 'registry.json')) ? JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8')) : {}
    for (const n of cs.split(',')) {
      const f = join(OUT, 'components', 'reg', n + '.json')
      const id = existsSync(f) ? (JSON.parse(readFileSync(f, 'utf8'))[n] || {}).id : (reg[n] || Object.values(reg).find(v => v && v.name === n) || {}).id
      if (id) compIds.push(id); else console.log(`! ${n}: không thấy id (reg / registry)`)
    }
  }
  const c = await openBridge(), t0 = Date.now()
  try {
    // --all: thêm mọi frame cấp 1 trong section của page Screens (kể cả frame chưa có key trong frames.json)
    if (flag('all')) {
      const all = await evalCall(c, `const p = await figma.getNodeByIdAsync(args.page); await p.loadAsync(); const out = [];
        for (const s of p.children) if (s.type === 'SECTION') for (const f of s.children) if (f.type === 'FRAME') out.push(f.id); return out`, { page: PAGE }, 'u2f names: list frames (read-only)', 60000)
      for (const id of all) if (!ids.includes(id)) ids.push(id)
    }
    if (!ids.length && !compIds.length && !pageIds.length) { console.error('u2f names <key…> [--all] [--dry] [--comp all|components|icons|A,B]'); process.exit(2) }
    const before = dry || !ids.length ? {} : await fpCheck(c, ids)
    const r = await namesRun(c, { frameIds: ids, compIds, pageIds, dry })
    const keyOf = Object.fromEntries(keys.filter(k => !miss.includes(k)).map(k => [fm[k].id, k]))
    for (const x of [...r.frames, ...r.comps]) {
      if (x.error) { console.log(`✗ ${keyOf[x.id] || x.name || x.id}: ${x.error}`); continue }
      console.log(`${dry ? '[dry] ' : ''}${keyOf[x.id] || x.name}: đổi ${x.renamed}/${x.total}${x.bad.length ? ` · ${x.bad.length} tên không hợp lệ` : ''}`)
      for (const e of x.ex) console.log('     ' + e)
      for (const b of x.bad) console.log('   ! ' + b)
    }
    if (!dry) {
      const ok = ids.filter(id => before[id] && before[id].stored && !before[id].edited)
      if (ok.length) await fpStamp(c, ok.map(id => ({ id })))
      const ed = ids.filter(id => before[id] && before[id].edited)
      if (ed.length) console.log(`! ${ed.length} frame đã bị sửa ngoài u2f từ trước — đổi tên xong vẫn giữ trạng thái "đã sửa" (không stamp)`)
    }
    console.log(`names: ${sec(Date.now() - t0)}`)
  } finally { c.close() }
}
// bước riêng của project (cấu hình hooks.<tên> = [script, đối số…]), vd ghép lớp FTUE lên nền HUD, suy trạng thái từ màn chụp
function hook() {
  const h = (CFG.hooks || {})[rest[0]]
  if (!h) { console.error('không có hook ' + rest[0] + ' — có: ' + Object.keys(CFG.hooks || {}).join(', ')); process.exit(2) }
  const [script, ...args] = h
  const r = py(join(DATA, script), [...args, ...rest.slice(1)], 'hook ' + rest[0])
  process.stdout.write(r.out); process.stderr.write(r.err)
  console.log(`hook ${rest[0]}: exit ${r.code} · ${sec(r.ms)}`)
  process.exit(r.code || 0)
}
if (cmd === 'doctor') await doctor()
else if (cmd === 'hook') hook()
else if (cmd === 'make') await make()
else if (cmd === 'names') await namesCmd()
else if (cmd === 'discover') { const r = py('discover.py', rest, 'discover'); process.stdout.write(r.out); process.stderr.write(r.err); process.exit(r.code || 0) }
else if (cmd === 'pages') await pages()
else if (cmd === 'rename') await rename()
else if (cmd === 'drop') await drop()
else if (cmd === 'unity') unity()
else if (cmd === 'place') await place()
else if (cmd === 'run') await runKeys(false)
else if (cmd === 'check') await runKeys(true)
else if (cmd === 'report') report()
else if (cmd === 'audit') { const st = loadState(); auditKeys(keysArg(), st, rest.filter(a => a === '--all' || a === '--ex' || /^\d+$/.test(a)), true); process.exit(0) }
else if (cmd === 'stamp') await stampCmd()
else if (cmd === 'fpdiff') await fpdiffCmd()
// script dọn (dọn rác frame cũ / sắp page component) — u2f chỉ chuyển lệnh, giữ nguyên cờ
else if (cmd === 'clean' || cmd === 'tidy') { const r = node(cmd === 'clean' ? 'clean.mjs' : 'tidy_components.mjs', rest, cmd); process.stdout.write(r.out); process.stderr.write(r.err); process.exit(r.code || 0) }
else { const ls = readFileSync(new URL(import.meta.url), 'utf8').split('\n').slice(1); console.log(ls.slice(0, ls.findIndex(l => !l.startsWith('//'))).map(l => l.replace(/^\/\/ ?/, '')).join('\n')); process.exit(cmd ? 2 : 0) }
