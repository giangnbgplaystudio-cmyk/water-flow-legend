// audit_eval.js — CHỈ ĐỌC (eval qua bridge, gọi từ audit.mjs). Nghiệm thu frame màn + component của file.
// args: { frames: [{key, id}], pages: {screens, components, icons}, maxEx, naming: {component, property} }
// Trả: { frames: [...], components: {...} } — số đếm + ví dụ đường dẫn (tối đa maxEx / loại).
const MAXEX = args.maxEx || 3
const RE_COMP = new RegExp(args.naming.component)
const RE_PROP = new RegExp(args.naming.property)
const RE_LAYER = new RegExp(args.naming.layer)

const visiblePaint = (p) => p && p.visible !== false && (p.opacity === undefined || p.opacity > 0.001) &&
  !(p.type === 'SOLID' && p.color && p.opacity === 0)
const hasVisiblePaints = (arr) => arr === figma.mixed || (Array.isArray(arr) && arr.some(visiblePaint))   // mixed = chữ nhiều màu, có vẽ
const hasVisibleEffects = (n) => Array.isArray(n.effects) && n.effects.some((e) => e.visible !== false)
function drawsSomething(n) {
  if (n.type === 'TEXT') return (n.characters || '').trim().length > 0 && (hasVisiblePaints(n.fills) || hasVisiblePaints(n.strokes))
  return hasVisiblePaints(n.fills) || (hasVisiblePaints(n.strokes) && (n.strokeWeight || 0) > 0) || hasVisibleEffects(n)
}
// khung 9-slice (con toàn slice_i_j) = MỘT ảnh, không phải cụm có cấu trúc
const isSliced = (n) => 'children' in n && n.children.length > 0 && n.children.every((c) => /^[Ss]lice[-_]\d+[-_]\d+$/.test(c.getPluginData('u') || c.name))
// khung chỉ chứa instance (hàng / lưới đã gắn component) = khung bố cục, không phải cụm phẳng — tính cả lồng nhiều tầng
// (vd section bộ sưu tập = instance đầu mục + khung lưới chỉ chứa instance; số ô mỗi section khác nhau nên không làm component)
// khung "bọc instance" (component mode background: instance nền phủ ≥ 80 % khung) cũng tính như instance — đã đếm ở cột bọc instance
const wrapsInstance = (c) => 'children' in c && c.children.some((k) => k.type === 'INSTANCE' && k.width >= c.width * 0.8 && k.height >= c.height * 0.8)
const onlyInstances = (n) => 'children' in n && n.children.length > 0 &&
  n.children.every((c) => c.type === 'INSTANCE' || ((c.type === 'FRAME' || c.type === 'GROUP') && (onlyInstances(c) || wrapsInstance(c))))
function sig(n) {
  if (!('children' in n) || isSliced(n)) return n.type
  return n.children.map((c) => (c.getPluginData('u') || c.name) + ':' + (isSliced(c) ? 'IMG' : c.type)).sort().join(',')
}

const frames = []
for (const f of args.frames) {
  const root = await figma.getNodeByIdAsync(f.id)
  if (!root) { frames.push({ key: f.key, id: f.id, error: 'không thấy frame' }); continue }
  const r = { key: f.key, id: f.id, name: root.name, nodes: 0, own: 0, inInstances: 0, instances: 0,
    hidden: { roots: 0, nodes: 0, ex: [] }, opacity0: { n: 0, ex: [] }, invisible: { n: 0, ex: [] }, empty: { n: 0, ex: [] },
    zero: { n: 0, ex: [] }, emptyText: { n: 0, ex: [] }, detached: { n: 0, ex: [] }, badName: { n: 0, ex: [] }, flat: [], wrapped: [] }
  const push = (o, path) => { o.n++; if (o.ex.length < MAXEX) o.ex.push(path) }
  const countSub = (n) => { let c = 1; if ('children' in n) for (const k of n.children) c += countSub(k); return c }
  const walk = (n, path, inInst) => {
    r.nodes++
    if (inInst) { r.inInstances++; if ('children' in n) for (const c of n.children) walk(c, path + '/' + c.name, true); return }
    r.own++
    if (n.type === 'INSTANCE') { r.instances++; if ('children' in n) for (const c of n.children) walk(c, path + '/' + c.name, true); return }
    if (n !== root) {
      if (n.visible === false) { r.hidden.roots++; const k = countSub(n); r.hidden.nodes += k; r.nodes += k - 1; if (r.hidden.ex.length < MAXEX) r.hidden.ex.push(path); return }
      if (n.opacity === 0) push(r.opacity0, path)
      const kids = 'children' in n ? n.children : null
      // cỡ 0: chỉ lá / khung không còn con hiện (khung layout cỡ 0 của Unity chứa con vẫn hiện là hợp lệ)
      if ((n.width < 0.5 || n.height < 0.5) && !(kids && kids.some((k) => k.visible !== false))) push(r.zero, path)
      if (n.type === 'TEXT' && !(n.characters || '').trim()) push(r.emptyText, path)
      if (!kids && n.type !== 'TEXT' && !n.isMask && !drawsSomething(n)) push(r.invisible, path)
      if (kids && kids.length === 0 && !drawsSomething(n)) push(r.empty, path)
      if (n.type === 'FRAME' && n.detachedInfo) push(r.detached, path)
      // tên layer theo quy ước đặt tên: PascalCase nối "-", không "_", không "(Clone)" (tên Unity chỉ nằm trong pluginData 'u')
      if (!RE_LAYER.test(n.name)) push(r.badName, path)
    }
    if ('children' in n) {
      // cụm lặp phẳng: anh em FRAME/GROUP cùng tên, hoặc cùng chữ ký cây con (≥ 2 con) mà khác tên
      const byName = {}, bySig = {}
      for (const c of n.children) {
        if (c.visible === false || (c.type !== 'FRAME' && c.type !== 'GROUP') || isSliced(c) || onlyInstances(c)) continue
        if (c.width < 0.5 || c.height < 0.5) continue // cỡ 0 đã tính ở mục zero
        const src = c.getPluginData('u') || c.name   // sau `u2f names` anh em mang hậu tố -1..k → gom theo tên Unity
        ;(byName[src] = byName[src] || []).push(c)
        if ('children' in c && c.children.length >= 2) (bySig[sig(c)] = bySig[sig(c)] || []).push(c)
      }
      const seen = new Set()
      const report = (list, label) => {
        if (list.length < 2 || list.every((c) => seen.has(c.id))) return
        list.forEach((c) => seen.add(c.id))
        // mode background: frame hàng chỉ bọc 1 instance phủ gần kín → "bọc instance", không tính phẳng
        const wrapped = list.filter((c) => 'children' in c && c.children.some((k) => k.type === 'INSTANCE' && k.width >= c.width * 0.8 && k.height >= c.height * 0.8)).length
        const item = { path: path, name: label, count: list.length, wrapped, w: Math.round(list[0].width), h: Math.round(list[0].height) }
        if (wrapped === list.length) r.wrapped.push(item); else r.flat.push(item)
      }
      for (const [nm, list] of Object.entries(byName)) report(list, nm)
      for (const list of Object.values(bySig)) report(list, list.map((c) => c.name).slice(0, 3).join(' | ') + (list.length > 3 ? ' …' : ''))
      for (const c of n.children) walk(c, path + '/' + c.name, false)
    }
  }
  walk(root, root.name, false)
  frames.push(r)
}

// ---- component của file ----
const comp = { sets: 0, singles: 0, dupNames: [], outsideSection: [], strayMains: [], unused: [], noDescription: [], badNames: [], badProps: [] }
const used = {}
const mainsAll = []
for (const pid of [args.pages.screens, args.pages.components, args.pages.icons].filter(Boolean)) {
  const page = await figma.getNodeByIdAsync(pid); if (!page) continue
  await page.loadAsync()
  for (const i of page.findAll((n) => n.type === 'INSTANCE')) {
    const m = await i.getMainComponentAsync()
    if (!m) continue
    const k = m.parent && m.parent.type === 'COMPONENT_SET' ? m.parent.id : m.id
    if (!(i.parent && (i.parent.id === k || (i.parent.parent && i.parent.parent.id === k)))) used[k] = (used[k] || 0) + 1
  }
  for (const m of page.findAll((n) => n.type === 'COMPONENT_SET' || (n.type === 'COMPONENT' && n.parent.type !== 'COMPONENT_SET'))) mainsAll.push({ m, page })
}
const names = {}
for (const { m, page } of mainsAll) {
  if (m.type === 'COMPONENT_SET') comp.sets++; else comp.singles++
  const tag = `${m.name} (${m.id}, ${page.name})`
  ;(names[m.name] = names[m.name] || []).push(m.id)
  let sec = null; for (let p = m.parent; p && p.type !== 'PAGE'; p = p.parent) if (p.type === 'SECTION') { sec = p; break }
  if (page.id === args.pages.screens) comp.strayMains.push(tag)
  else if (!sec) comp.outsideSection.push(tag)
  if (page.id !== args.pages.icons) {
    if (!used[m.id]) comp.unused.push(tag)
    if (!(m.description || '').trim()) comp.noDescription.push(tag)
    if (!RE_COMP.test(m.name)) comp.badNames.push(tag)
    const defs = m.componentPropertyDefinitions || {}
    for (const k of Object.keys(defs)) { const nm = k.split('#')[0]; if (!RE_PROP.test(nm)) comp.badProps.push(`${m.name}: ${nm}`) }
  }
}
for (const [nm, ids] of Object.entries(names)) if (ids.length > 1) comp.dupNames.push(`${nm}: ${ids.join(', ')}`)
return { frames, components: comp }
