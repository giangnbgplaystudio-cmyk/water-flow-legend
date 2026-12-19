// build_set.js — thân hàm async cho bridge `eval`: dựng (hoặc tái dùng) MỘT component set icon trong section của nó.
// args: { pageId, V, force, section: {name, x, y, w, h}, set: {name, desc, x, y, w, h, variants: [{name, hash, x, y}]} }
// Idempotent: set cùng tên trong section bị xoá rồi dựng lại (trừ khi đã khớp y hệt tên + hash + FIT → chỉ chỉnh vị trí/cỡ).
const A = args
const V = A.V || 180
const page = await figma.getNodeByIdAsync(A.pageId)
if (!page || page.type !== 'PAGE') throw new Error('page not found: ' + A.pageId)
const prev = figma.currentPage
const SET_STROKE = [{ type: 'SOLID', color: { r: 151 / 255, g: 71 / 255, b: 1 } }]
const want = A.set.variants
let res = {}
// combineAsVariants đòi các node cùng page với trang hiện hành → chuyển sang page Icons, xong trả lại page cũ
if (prev.id !== page.id) await figma.setCurrentPageAsync(page)
try {
  let sec = page.children.find((n) => n.type === 'SECTION' && n.name === A.section.name)
  if (!sec) {
    sec = figma.createSection()
    page.appendChild(sec)
    sec.name = A.section.name
    res.newSection = true
  }
  sec.x = A.section.x
  sec.y = A.section.y
  sec.resizeWithoutConstraints(A.section.w, A.section.h)

  const same = (s) => {
    if (s.children.length !== want.length) return false
    for (let i = 0; i < want.length; i++) {
      const c = s.children[i]
      if (c.type !== 'COMPONENT' || c.name !== 'Type=' + want[i].name || c.children.length !== 1) return false
      const r = c.children[0]
      if (r.type !== 'RECTANGLE' || r.name !== 'Icon') return false
      const f = r.fills && r.fills[0]
      if (!f || f.type !== 'IMAGE' || f.imageHash !== want[i].hash || f.scaleMode !== 'FIT') return false
    }
    return true
  }
  const old = sec.children.filter((n) => n.type === 'COMPONENT_SET' && n.name === A.set.name)
  let set = null
  if (old.length === 1 && !A.force && same(old[0])) {
    set = old[0]
    res.reused = true
  } else {
    for (const o of old) o.remove()
    // component lẻ còn sót từ lần chạy hỏng trước
    for (const n of sec.children.filter((n) => n.type === 'COMPONENT' && n.name.startsWith('Type='))) n.remove()
    const comps = []
    for (const v of want) {
      const c = figma.createComponent()
      sec.appendChild(c)
      c.name = 'Type=' + v.name
      c.resizeWithoutConstraints(V, V)
      c.fills = []
      c.x = A.set.x + v.x
      c.y = A.set.y + v.y
      const r = figma.createRectangle()
      c.appendChild(r)
      r.name = 'Icon'
      r.resize(V, V)
      r.x = 0
      r.y = 0
      r.fills = [{ type: 'IMAGE', scaleMode: 'FIT', imageHash: v.hash }]
      r.constraints = { horizontal: 'SCALE', vertical: 'SCALE' }
      comps.push(c)
    }
    set = figma.combineAsVariants(comps, sec)
    set.name = A.set.name
    res.reused = false
  }
  // lưới đều: vị trí variant (toạ độ trong set) → cỡ set → vị trí set trong section
  const byName = new Map(set.children.map((c) => [c.name, c]))
  for (const v of want) {
    const c = byName.get('Type=' + v.name)
    c.x = v.x
    c.y = v.y
  }
  set.resizeWithoutConstraints(A.set.w, A.set.h)
  set.x = A.set.x
  set.y = A.set.y
  set.fills = []
  set.strokes = SET_STROKE
  set.strokeWeight = 1
  set.dashPattern = [10, 5]
  set.cornerRadius = 5
  set.description = A.set.desc || ''
  const defs = set.componentPropertyDefinitions
  const t = defs.Type
  res.setId = set.id
  res.sectionId = sec.id
  res.n = set.children.length
  res.props = Object.keys(defs)
  res.options = t && t.variantOptions ? t.variantOptions.length : 0
} finally {
  if (prev.id !== page.id) await figma.setCurrentPageAsync(prev)
}
return res
