// check_section.js — thân hàm async cho bridge `eval` (CHỈ ĐỌC): soát một section icon đã dựng.
// args: { pageId, V, section: {name, x, y, w, h}, sets: [{name, x, y, w, h, variants: [{name, hash, w, h}]}] }
// Trả: id section/set, số variant, property definitions đọc được không, lỗi từng variant, ảnh có tồn tại + cỡ khớp nguồn.
const A = args
const V = A.V || 180
const page = await figma.getNodeByIdAsync(A.pageId)
await page.loadAsync()
const sec = page.children.find((n) => n.type === 'SECTION' && n.name === A.section.name)
if (!sec) return { section: A.section.name, missing: true }
const out = { section: A.section.name, sectionId: sec.id, problems: [], sets: [] }
const P = (m) => { if (out.problems.length < 60) out.problems.push(m) }
if (sec.x !== A.section.x || sec.y !== A.section.y || Math.abs(sec.width - A.section.w) > 0.5 || Math.abs(sec.height - A.section.h) > 0.5)
  P(`section geom ${sec.x},${sec.y} ${sec.width}x${sec.height}`)
const expected = new Set(A.sets.map((s) => s.name))
for (const n of sec.children) if (!(n.type === 'COMPONENT_SET' && expected.has(n.name))) P(`thừa node trong section: ${n.type} ${n.name}`)
const sizeCache = new Map()
for (const S of A.sets) {
  const sets = sec.children.filter((n) => n.type === 'COMPONENT_SET' && n.name === S.name)
  if (sets.length !== 1) { P(`${S.name}: tìm thấy ${sets.length} set`); continue }
  const set = sets[0]
  const r = { name: S.name, id: set.id, n: set.children.length }
  try {
    const defs = set.componentPropertyDefinitions
    r.props = Object.keys(defs)
    r.options = defs.Type && defs.Type.variantOptions ? defs.Type.variantOptions.length : -1
  } catch (e) { P(`${S.name}: componentPropertyDefinitions lỗi: ${e.message}`); r.defsError = true }
  if (set.x !== S.x || set.y !== S.y || Math.abs(set.width - S.w) > 0.5 || Math.abs(set.height - S.h) > 0.5)
    P(`${S.name}: geom set ${set.x},${set.y} ${set.width}x${set.height} ≠ ${S.x},${S.y} ${S.w}x${S.h}`)
  if (set.x < 0 || set.y < 0 || set.x + set.width > sec.width || set.y + set.height > sec.height) P(`${S.name}: lòi khỏi section`)
  const kids = new Map(set.children.map((c) => [c.name, c]))
  if (set.children.length !== S.variants.length) P(`${S.name}: ${set.children.length} variant ≠ ${S.variants.length}`)
  let bad = 0
  const pos = new Set()
  for (const v of S.variants) {
    const c = kids.get('Type=' + v.name)
    const err = []
    if (!c) err.push('thiếu')
    else {
      if (c.type !== 'COMPONENT') err.push('type ' + c.type)
      if (Math.abs(c.width - V) > 0.01 || Math.abs(c.height - V) > 0.01) err.push(`cỡ ${c.width}x${c.height}`)
      if (c.fills.length) err.push('variant có fill')
      if (c.children.length !== 1) err.push(c.children.length + ' con')
      const k = `${c.x},${c.y}`
      if (pos.has(k)) err.push('chồng vị trí ' + k)
      pos.add(k)
      const rc = c.children[0]
      if (!rc || rc.type !== 'RECTANGLE' || rc.name !== 'Icon') err.push('con không phải RECT Icon')
      else {
        if (Math.abs(rc.width - V) > 0.01 || Math.abs(rc.height - V) > 0.01 || rc.x !== 0 || rc.y !== 0) err.push('rect lệch cỡ/vị trí')
        if (rc.constraints.horizontal !== 'SCALE' || rc.constraints.vertical !== 'SCALE') err.push('constraints')
        const f = rc.fills[0]
        if (rc.fills.length !== 1 || !f || f.type !== 'IMAGE') err.push('fill không phải IMAGE')
        else {
          if (f.scaleMode !== 'FIT') err.push('scaleMode ' + f.scaleMode)
          if (f.imageHash !== v.hash) err.push('hash khác')
          let sz = sizeCache.get(f.imageHash)
          if (sz === undefined) {
            try {
              const img = figma.getImageByHash(f.imageHash)
              sz = img ? await img.getSizeAsync() : null
            } catch (e) { sz = null }
            sizeCache.set(f.imageHash, sz)
          }
          if (!sz) err.push('ảnh không tồn tại')
          else if (sz.width !== v.w || sz.height !== v.h) err.push(`ảnh ${sz.width}x${sz.height} ≠ nguồn ${v.w}x${v.h}`)
        }
      }
    }
    if (err.length) { bad++; P(`${S.name}/${v.name}: ${err.join(', ')}`) }
  }
  r.bad = bad
  out.sets.push(r)
}
// các set trong section không chồng nhau
const ss = sec.children.filter((n) => n.type === 'COMPONENT_SET')
for (let i = 0; i < ss.length; i++)
  for (let j = i + 1; j < ss.length; j++) {
    const a = ss[i], b = ss[j]
    if (a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height) P(`set chồng nhau: ${a.name} / ${b.name}`)
  }
return out
