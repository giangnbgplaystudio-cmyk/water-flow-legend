// build_screen.js — phần dựng frame màn; push_screen.mjs nối fig_lib.js + file này làm `code` của bridge `eval`.
// args: { screen (JSON từ unity_export.cs), frameName, x, y, pageId, frameId?, meta?, replaceByName?, section?: {name, x, y, w, h} }
// Dựng 1 frame (w×h của màn) từ cây node Unity: FRAME cho node có con / clip / mask / 9-slice, RECTANGLE cho ảnh lá,
// TEXT cho chữ lá. Effect dùng effect GỐC của Figma (drop shadow, stroke, gradient fill, layer blur, Linear Dodge).
// frameId (đã kiểm ở u2f resolve) → dựng lại TẠI CHỖ: giữ node frame (id, vị trí, comment ghim), xoá nội dung cũ.
// Không có frameId → tạo frame mới (KHÔNG xoá frame khác theo tên, trừ khi replaceByName — cách cũ).
const S = args.screen;
SKIP_HIDDEN = !!args.skipHidden;
PRUNE_OFFSCREEN = !!args.pruneOffscreen; SCREEN_W = S.w || 1080; SCREEN_H = S.h || 2400;
PRUNE_CLIPPED = !!args.pruneClipped;
const page = await figma.getNodeByIdAsync(args.pageId || '0:1');
if (!page || page.type !== 'PAGE') throw new Error('page not found: ' + args.pageId);
await page.loadAsync();
// ---------- frame gốc (+ section) ----------
let container = page;
let sectionId = null;
if (args.section) {
  let sec = page.children.find(n => n.type === 'SECTION' && n.name === args.section.name);
  if (!sec) {
    sec = figma.createSection();
    page.appendChild(sec);
    sec.name = args.section.name;
    sec.x = args.section.x; sec.y = args.section.y;
    sec.resizeWithoutConstraints(args.section.w, args.section.h);
  }
  container = sec;
  sectionId = sec.id;
}
let root = null, reused = false;
const replaced = [];
if (args.frameId) {
  const f = await figma.getNodeByIdAsync(args.frameId);
  if (f && !f.removed && f.type === 'FRAME') { root = f; reused = true; }
}
if (!root && args.replaceByName) for (const n of container.children.filter(c => c.name === args.frameName)) { replaced.push(n.id); n.remove(); }
if (root) {
  for (const c of [...root.children]) c.remove();
  root.effects = []; root.opacity = 1;
} else {
  root = figma.createFrame();
  container.appendChild(root);
  root.x = args.x; root.y = args.y;
}
root.name = args.frameName;
root.resizeWithoutConstraints(S.w, S.h);
root.fills = [{ type: 'SOLID', color: rgb(S.bg) }];
root.clipsContent = true;
root.setPluginData('unity', JSON.stringify({ prefab: S.prefab, screen: S.screen, at: new Date().toISOString() }));
if (args.meta) root.setPluginData('u2f', JSON.stringify(Object.assign({}, args.meta, { at: new Date().toISOString() })));
rootAbsPos.x = root.absoluteTransform[0][2];
rootAbsPos.y = root.absoluteTransform[1][2];
const R = { x: 0, y: 0, th: 0, clip: PRUNE_CLIPPED ? { x1: 0, y1: 0, x2: S.w || 1080, y2: S.h || 2400 } : null };   // khung màn clipsContent
// node gốc Unity = canvas cả màn: dựng con trực tiếp vào frame
const top = S.root;
if (top.g) {
  if (top.g.t === 'img' && (top.g.mode === 'simple' || top.g.mode === 'solid')) root.fills = [{ type: 'SOLID', color: rgb(S.bg) }, imgPaint(top.g)];
}
for (const k of top.ch || []) await build(k, root, R);
if (top.op != null) root.opacity = top.op;
// node VỪA TẠO trong lần dựng này (con đầu của frame) → u2f dùng làm mốc kiểm đồng bộ server (REST phải thấy id này)
const probeId = root.children.length ? root.children[0].id : root.id;
return { frameId: root.id, probeId, reused, sectionId, replaced, stats, warnings: warnings.slice(0, 40) };
