// swap.mjs — tìm chỗ dùng nút chữ trong các màn ĐÃ import và đổi layer phẳng thành instance "Button".
// node swap.mjs --screens screen_resume,screen_revive [--colors Red] [--dry]
// Chỉ đổi khi cấu trúc khớp main: btn_container = 5 lớp plate + face (rỗng) + label (text template), lề label khớp ±1.5px.
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { OUT, HERE, CFG, openBridge, evalCall, evalCode, frameIdOf, pageOf } from './bridge_util.mjs'

const argv = process.argv.slice(2)
const opt = (k) => { const i = argv.indexOf('--' + k); return i >= 0 ? argv[i + 1] : null }
const screens = opt('screens').split(',')
const colors = opt('colors') ? new Set(opt('colors').split(',')) : null
const dry = argv.includes('--dry')
const rule = opt('rule') || 'button'   // 'button' | 'text'
const layout = JSON.parse(readFileSync(join(HERE, 'layout.json'), 'utf8'))
const reg = JSON.parse(readFileSync(join(OUT, 'components', 'registry.json'), 'utf8'))
const BUTTON = reg['Button'].id
const RB = (CFG.rules && CFG.rules.button) || {}
const PLATE = RB.plateLayers || []
const COLOR = RB.colorByPrefab || {}
// màu tấm nền theo SPRITE thật của lớp btn (10 ký tự đầu sha) — prefab có thể bị đè sprite (vd nút No đỏ trên prefab xanh)
const SHA_COLOR = RB.colorBySha || {}
const STYLE = (CFG.rules && CFG.rules.textStyleByPrefab) || {}
const base = (p) => (p || '').split('/').pop().replace('.prefab', '')

// lề của main Button (đo từ chỗ dùng mẫu)
// chỗ dùng mẫu của nút (cấu hình rules.button.templateOccurrence = { screen, path }) — đo lề main Button
const mainOcc = (() => { const t = RB.templateOccurrence; if (!t) throw new Error('thiếu rules.button.templateOccurrence trong u2f.config.json'); let n = JSON.parse(readFileSync(join(OUT, 'screens', t.screen + '.json'), 'utf8')).root; for (const s of t.path.split('/')) n = n.ch.find(c => c.n === s); return n })()
const insets = (outer, inner) => [inner.x - outer.x, inner.y - outer.y, outer.x + outer.w - inner.x - inner.w, outer.y + outer.h - inner.y - inner.h]
const mBc = mainOcc.ch.find(c => c.n === 'btn_container'), mLabel = mBc.ch.find(c => c.n === 'label')
const MAIN_BC = insets(mainOcc, mBc), MAIN_LABEL = insets(mBc, mLabel)
const near = (a, b) => a.every((v, i) => Math.abs(v - b[i]) <= 1.5)

const client = await openBridge()
const code = evalCode('swap_main.js')
const report = []
try {
  for (const screen of screens) {
    const root = JSON.parse(readFileSync(join(OUT, 'screens', screen + '.json'), 'utf8')).root
    const items = [], skipped = []
    ;(function walk(n, segs, parent) {
      // luật 'text': node chữ là prefab text template, lá, không xoay → instance set Text đúng Style, đặt đúng rect Unity
      if (rule === 'text') {
        const style = STYLE[base(n.pf)]
        if (style && n.g && n.g.t === 'txt' && !(n.ch || []).length) {
          if (n.r != null || !parent) skipped.push({ path: segs.join('/'), why: 'chữ xoay' })
          else {
            const g = n.g
            const fs = (g.best && g.fsu > 0 ? g.fsu / (g.sf || 1) : g.fsb) * (g.sy || 1)
            items.push({ kind: 'text', path: segs, comp: reg['Text'].variants['Style=' + style], rect: [n.x - parent.x, n.y - parent.y, n.w, n.h], ink: g.ink || null,
              label: { text: g.s, lc: g.lc || 1, sy: g.sy || 1, fontSize: Math.round(fs * 100) / 100, g: { c: g.c, fx: g.fx, al: g.al } } })
          }
          return
        }
        const counts = {}
        for (const c of n.ch || []) { const k = counts[c.n] = (counts[c.n] ?? -1) + 1; walk(c, segs.concat(k ? `${c.n}[${k}]` : c.n), n) }
        return
      }
      const bc0 = COLOR[base(n.pf)] && (n.ch || []).find(c => c.n === 'btn_container')
      const btnG = bc0 && ((bc0.ch || []).find(c => c.n === 'btn') || {}).g
      const color = COLOR[base(n.pf)] && ((btnG && SHA_COLOR[(btnG.sha || '').slice(0, 10)]) || COLOR[base(n.pf)])
      // lớp btn có alpha 0 trong Unity (nền trong suốt) → ẩn btn trong tấm nền instance
      const plateBtnHidden = !!(btnG && btnG.c && /00$/i.test(btnG.c))
      if (color && (!colors || colors.has(color))) {
        const bc = (n.ch || []).find(c => c.n === 'btn_container')
        const allNames = (bc?.ch || []).map(c => c.n)
        const hasShine = allNames[2] === 'shine_mask'
        const names = hasShine ? allNames.filter((x, i) => i !== 2) : allNames
        const label = bc?.ch?.find(c => c.n === 'label')
        const face = bc?.ch?.find(c => c.n === 'face')
        const okShape = bc && (n.ch || []).length === 1 && names.length === 7 && PLATE.every((p, i) => names[i] === p) && names[5] === 'face' && names[6] === 'label'
          && face && !(face.ch || []).length && label && STYLE[base(label.pf)] && !(label.ch || []).length
        const plateOnly = bc && (n.ch || []).length === 1 && names.length === 5 && PLATE.every((p, i) => names[i] === p)
        if (plateOnly && near(insets(n, bc), MAIN_BC)) {
          // nút chỉ có tấm nền (không chữ) → Button với Label = off
          items.push({ path: segs, comp: BUTTON, shine: hasShine, shineKey: reg['Button'].shineKey, plate: { Color: color }, plateBtnHidden, labelOff: true, labelKey: reg['Button'].labelKey })
          return
        }
        if (!okShape) skipped.push({ path: segs.join('/'), why: 'cấu trúc khác main (' + names.join(',') + ')' })
        else if (!near(insets(n, bc), MAIN_BC) || !near(insets(bc, label), MAIN_LABEL)) skipped.push({ path: segs.join('/'), why: 'lề label/btn_container khác main' })
        else {
          const g = label.g
          const fs = (g.best && g.fsu > 0 ? g.fsu / (g.sf || 1) : g.fsb) * (g.sy || 1)
          items.push({ path: segs, comp: BUTTON, shine: hasShine, shineKey: reg['Button'].shineKey, plate: { Color: color }, plateBtnHidden, label: { style: STYLE[base(label.pf)], text: g.s, fontSize: Math.round(fs * 100) / 100, g: { c: g.c, fx: g.fx, al: g.al } } })
          return
        }
      }
      const counts = {}
      for (const c of n.ch || []) { const k = counts[c.n] = (counts[c.n] ?? -1) + 1; walk(c, segs.concat(k ? `${c.n}[${k}]` : c.n), n) }
    })(root, [], null)
    let r = { swapped: [], missing: [], failed: [] }
    if (!dry && items.length) r = await evalCall(client, code, { frameName: layout.screens[screen].frameName, frameId: frameIdOf(screen), pageId: pageOf(layout.screens[screen]), items }, `swap ${items.length} ${rule} in ${screen}`, 300000, true)
    report.push({ screen, found: items.length, swapped: r.swapped.length, reverted: r.reverted || [], missing: r.missing, failed: r.failed, skipped, insideInstance: r.inside || 0 })
  }
  console.log(JSON.stringify(report, null, 1))
} finally { client.close() }
