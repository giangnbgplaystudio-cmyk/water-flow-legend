// clean_eval.js — dọn layer rác TRONG FRAME MÀN ĐANG CÓ (gọi từ clean.mjs). args: { frames: [{key, id}], apply, maxEx }
// Luật = junkWhy của fig_lib (bước dựng): hidden · alpha0 (opacity 0) · transparent (lá không vẽ gì) · empty (khung rỗng) ·
// zero (lá < 0,5 px, gồm ô slice_i_j) · emptyText · emptyAfter (khung chỉ còn rỗng sau khi bỏ con).
// clipped (CHỈ khi args.clipped): node (kể cả instance hàng list) nằm HẲN ngoài vùng nhìn thấy = giao các khung clipsContent tổ tiên
// (khung cuộn, frame màn). Hàng ló một phần vẫn giữ — list chỉ cần đủ hàng cho 1 màn (user 2026-10-07).
// KHÔNG đụng: bên trong instance · main component · root frame · isMask · node khoá (locked, vd lớp world) · node có pluginData
// (trừ khi chỉ có 'i') — không xoá và không đi vào. Khung clipsContent còn con không bị xoá (chỉ xoá khi đã rỗng hẳn).
// Giữ quy ước 'i' (fig_lib nodeSeg): trước khi xoá X, anh em CÙNG TÊN đứng SAU X chưa có 'i' được ghi 'i' = số thứ tự cũ.
const APPLY = !!args.apply, MAXEX = args.maxEx || 3, CLIPPED = !!args.clipped
const inter = (a, b) => a && b && a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height
const clipTo = (vis, n) => { const b = n.absoluteBoundingBox; if (!b) return vis; const x = Math.max(vis.x, b.x), y = Math.max(vis.y, b.y)
  return { x, y, width: Math.max(0, Math.min(vis.x + vis.width, b.x + b.width) - x), height: Math.max(0, Math.min(vis.y + vis.height, b.y + b.height) - y) } }
const visiblePaint = (p) => p && p.visible !== false && (p.opacity === undefined || p.opacity > 0.001)
// figma.mixed (chữ nhiều màu / rich text tô từng đoạn) = CÓ vẽ — không coi là trong suốt (lỗi 2026-10-07: xoá nhầm 8 chữ note)
const hasVisible = (arr) => arr === figma.mixed || (Array.isArray(arr) && arr.some(visiblePaint))
const draws = (n) => hasVisible(n.fills) || (hasVisible(n.strokes) && (n.strokeWeight === figma.mixed || (n.strokeWeight || 0) > 0)) ||
  (Array.isArray(n.effects) && n.effects.some((e) => e.visible !== false))
const protectedNode = (n) => {
  if (n.locked || n.isMask) return true
  if (n.type === 'COMPONENT' || n.type === 'COMPONENT_SET') return true
  const keys = n.getPluginDataKeys ? n.getPluginDataKeys() : []
  return keys.some((k) => k !== 'i' && k !== 'u')
}
function junkOf(c) {
  if (protectedNode(c)) return null
  if (c.visible === false) return 'hidden'
  if (c.opacity === 0) return 'alpha0'
  if (c.type === 'INSTANCE') return null
  const kids = 'children' in c ? c.children : null
  if (c.type === 'TEXT') return !(c.characters || '').trim() ? 'emptyText' : (draws(c) ? null : 'transparent')
  if (kids && kids.length) return null
  if (c.width < 0.5 || c.height < 0.5) return 'zero'
  if (!draws(c)) return kids ? 'empty' : 'transparent'
  return null
}
const countSub = (n) => { let k = 1; if ('children' in n) for (const c of n.children) k += countSub(c); return k }
// vùng nhìn thấy để xét 'clipped' bên trong c: khung clip → vùng mới; khung bố cục thuần (không vẽ gì, không lặp, không 9-slice)
// → giữ vùng cũ để xét từng con; còn lại (hàng / ô lặp, instance, ảnh, chữ, 9-slice) là MỘT KHỐI: không cắt bên trong.
const srcName = (n) => n.getPluginData('u') || n.name
const isSlicedFrame = (n) => 'children' in n && n.children.length > 0 && n.children.every((k) => /^[Ss]lice[-_]\d+[-_]\d+$/.test(srcName(k)))
function childVis(c, sibs, vis) {
  if (!vis) return null
  if (c.clipsContent) return clipTo(vis, c)
  if (c.type === 'INSTANCE' || isSlicedFrame(c) || draws(c)) return null
  const sn = srcName(c)
  if (sibs.filter((k) => srcName(k) === sn).length > 1) return null   // hàng / ô lặp = khối nguyên
  return vis
}
const out = []
for (const f of args.frames) {
  const root = await figma.getNodeByIdAsync(f.id)
  if (!root || root.removed || root.type !== 'FRAME') { out.push({ key: f.key, id: f.id, error: 'không thấy frame' }); continue }
  const r = { key: f.key, id: f.id, name: root.name, removed: 0, nodes: 0, iWrites: 0, why: {}, ex: {}, probe: null }
  const note = (why, path, n) => {
    r.removed++; r.nodes += countSub(n); r.why[why] = (r.why[why] || 0) + 1
    ;(r.ex[why] = r.ex[why] || []).length < MAXEX && r.ex[why].push(path)
    if (!r.probe && n.id && !n.id.startsWith('I')) r.probe = n.id
  }
  // trả true nếu node P (sau khi dọn) đã rỗng hẳn và không vẽ gì → cha xoá nó (emptyAfter)
  function cleanIn(P, path, vis) {
    const kids = [...P.children]
    // dọn con trước (từ dưới lên), rồi xét con nào là rác
    const drop = new Map()
    for (const c of kids) {
      if (CLIPPED && !protectedNode(c) && c.visible !== false) {
        // absoluteRenderBounds = null khi Figma không vẽ node (bị khung cuộn che hết) → dùng khung bao để xét
        const rb = c.absoluteRenderBounds || c.absoluteBoundingBox
        if (rb && vis && !inter(rb, vis)) { drop.set(c, 'clipped'); continue }
      }
      const why = junkOf(c)
      if (why) { drop.set(c, why); continue }
      if (c.type === 'INSTANCE' || protectedNode(c) || !('children' in c)) continue
      const hadKids = c.children.length > 0
      if (cleanIn(c, path + '/' + c.name, childVis(c, kids, vis)) && hadKids && !draws(c)) drop.set(c, 'emptyAfter')
    }
    if (!drop.size) return false
    // quy ước 'i': số thứ tự cũ (theo JSON) của từng con trong nhóm cùng tên
    const pos = {}, idx = new Map()
    // gom anh em theo tên nguồn (pluginData 'u' sau `u2f names`, không thì tên hiện tại) — đúng như nodeSeg
    const src = (c) => c.getPluginData('u') || c.name
    for (const c of kids) { const q = pos[src(c)] = (pos[src(c)] ?? -1) + 1; const pi = c.getPluginData('i'); idx.set(c, pi !== '' ? +pi : q) }
    const removedBefore = {}
    for (const c of kids) {
      if (drop.has(c)) { removedBefore[src(c)] = true; continue }
      if (removedBefore[src(c)] && c.getPluginData('i') === '') { r.iWrites++; if (APPLY) c.setPluginData('i', String(idx.get(c))) }
    }
    for (const [c, why] of drop) { note(why, path + '/' + c.name, c); if (APPLY) c.remove() }
    if (!APPLY) return kids.length === drop.size
    return P.children.length === 0
  }
  cleanIn(root, root.name, root.absoluteBoundingBox)
  out.push(r)
}
return out
