// names.js — đặt tên layer theo quy ước file: PascalCase nối bằng '-', KHÔNG '_' (user 2026-10-07). Tên Unity gốc lưu ở pluginData
// 'u' (chỉ ghi lần đầu) → mọi chỗ tra node theo đường dẫn Unity đọc `'u' || name` (nodeSeg / nodeAt…) nên mapping vẫn chạy.
// Eval qua bridge (u2f.mjs names / run / make). args: { frameIds?: [id], compIds?: [id], pageIds?: [id], rules: [...], dry, maxEx }
//   frameIds: frame màn — đi mọi node, KHÔNG vào trong instance (lớp trong instance ăn tên + 'u' của main).
//   compIds : component / set trên page component — đi lớp bên trong từng variant, không vào instance lồng; không đổi tên set / variant.
// Luật (args.rules = <data>/adapter/names.json → rules, khớp ĐẦU TIÊN thắng). Điều kiện (đều tuỳ chọn, regex KHÔNG phân biệt hoa thường):
//   type: loại node Figma · match: regex trên tên Unity · parent: regex tên Unity của cha · component: regex tên main (instance)
//   leaf: true/false (không con; khung chỉ chứa ô 9-slice tính là lá) · sliced: true/false (khung chỉ chứa ô 9-slice) · keep: giữ tên
// Mẫu `name`: {comp} tên main (bỏ variant) · {1}..{9} nhóm regex · {u} cả tên Unity · {parent} tên Unity của cha — các chỗ này viết
//   PascalCase nối '-', bỏ "(Clone)" / "template", nhóm không khớp ra rỗng · {n} số thứ tự 1..k trong anh em CÙNG TÊN NGUỒN ·
//   {-n} = "-n" chỉ khi có ≥ 2 anh em cùng tên nguồn, không thì rỗng.
// Không luật nào khớp → luật có sẵn (slice / #bg / #text / #mask / #csoft / lớp sân) rồi đổi kiểu chung (row_template → Row).
// Tên cuối trùng anh em → thêm -2, -3… cho bản sau. Chạy lại ra cùng kết quả (nguồn luôn là 'u').
const MAXEX = args.maxEx || 8;
const uName = (n) => n.getPluginData('u') || n.name;
const ascii = (s) => String(s).normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D');
function P(s) {
  const t = ascii(s == null ? '' : s).replace(/\(clone\)/ig, ' ').replace(/[^A-Za-z0-9]+/g, ' ').trim();
  const ws = t ? t.split(/\s+/).filter(w => !/^template$/i.test(w)) : [];
  return ws.map(w => w[0].toUpperCase() + w.slice(1)).join('-');   // đoạn tên (nhóm regex có thể là số, vd slice 0_1)
}
const BUILTIN = [
  [/^slice_(\d+)_(\d+)$/i, (m) => `Slice-${m[1]}-${m[2]}`],
  [/^(.*)#bg$/i, (m) => 'Bg' + (P(m[1]) ? '-' + P(m[1]) : '')],
  [/^(.*)#text$/i, (m) => 'Text' + (P(m[1]) ? '-' + P(m[1]) : '')],
  [/^(.*)#mask$/i, (m) => 'Mask' + (P(m[1]) ? '-' + P(m[1]) : '')],
  [/^(.*)#csoft(?:-([xy]))?$/i, (m) => 'Mask-Soft' + (m[2] ? '-' + m[2].toUpperCase() : '')],
];
const RULES = (args.rules || []).map(r => Object.assign({}, r, {
  re: r.match ? new RegExp(r.match, 'i') : null, pre: r.parent ? new RegExp(r.parent, 'i') : null, cre: r.component ? new RegExp(r.component, 'i') : null }));
const LAYER_RE = /^[A-Z][A-Za-z0-9]*(-[A-Za-z0-9]+)*$/;
const isSlice = (c) => /^slice_\d+_\d+$/i.test(uName(c)) || /^Slice-\d+-\d+$/.test(c.name);
const sliced = (n) => n.type !== 'INSTANCE' && 'children' in n && n.children.length > 0 && n.children.every(isSlice);
const leaf = (n) => n.type === 'INSTANCE' || !('children' in n) || n.children.length === 0 || sliced(n);

async function compOf(n) {
  if (n.type !== 'INSTANCE') return '';
  try { const m = await n.getMainComponentAsync(); return m ? (m.parent && m.parent.type === 'COMPONENT_SET' ? m.parent.name : m.name) : ''; } catch (e) { return ''; }
}
// tên mới cho 1 node; idx / count = thứ tự / số anh em cùng tên nguồn
async function render(n, idx, count) {
  const src = uName(n);
  if (n.getPluginData('world')) return 'Bg-World';
  const comp = await compOf(n);
  const fill = (tpl, m) => String(tpl).replace(/\{comp\}/g, comp).replace(/\{u\}/g, P(src)).replace(/\{parent\}/g, n.parent ? P(uName(n.parent)) : '')
    .replace(/\{(\d)\}/g, (_, i) => (m && m[+i] ? P(m[+i]) : '')).replace(/\{-n\}/g, count > 1 ? '-' + idx : '').replace(/\{n\}/g, String(idx));
  for (const r of RULES) {
    if (r.type && r.type !== n.type) continue;
    if (r.leaf != null && r.leaf !== leaf(n)) continue;
    if (r.sliced != null && r.sliced !== sliced(n)) continue;
    let m = null;
    if (r.re) { m = r.re.exec(src); if (!m) continue; }
    if (r.pre && !(n.parent && r.pre.test(uName(n.parent)))) continue;
    if (r.cre && !r.cre.test(comp)) continue;
    if (r.keep) return n.name;
    return fill(r.name || '{u}{-n}', m);
  }
  for (const [re, f] of BUILTIN) { const m = re.exec(src); if (m) return f(m); }
  return (P(src) || 'Layer') + (count > 1 ? '-' + idx : '');
}
// tên cuối: gộp '--', bỏ '-' đầu / cuối; bắt đầu bằng số → 'N-' (tên layer phải bắt đầu bằng chữ hoa)
const tidy = (s) => { const t = String(s).replace(/--+/g, '-').replace(/^-+|-+$/g, ''); return /^[0-9]/.test(t) ? 'N-' + t : t; };
const res = { frames: [], comps: [] };
async function nameKids(parent, rec) {
  if (!('children' in parent) || parent.type === 'INSTANCE' && rec.depth > 0) return;
  const kids = parent.children;
  const cnt = {}, seen = {}, names = [];
  for (const c of kids) { const s = uName(c); cnt[s] = (cnt[s] || 0) + 1; }
  for (const c of kids) {
    const s = uName(c); seen[s] = (seen[s] || 0) + 1;
    let nm = tidy(await render(c, seen[s], cnt[s]));
    if (!LAYER_RE.test(nm)) { const alt = tidy(P(nm)); if (rec.bad.length < MAXEX) rec.bad.push(s + ' → ' + nm + (alt ? ' (dùng ' + alt + ')' : '')); nm = alt || 'Layer'; }
    names.push(nm);
  }
  // anh em khác tên nguồn mà ra cùng tên → đánh số cả nhóm -1..k theo thứ tự (tên nguồn trùng đã có {-n})
  const tot = {}, run = {};
  names.forEach(nm => { tot[nm] = (tot[nm] || 0) + 1; });
  for (let i = 0; i < kids.length; i++) {
    const c = kids[i]; let nm = names[i];
    if (tot[nm] > 1) { run[nm] = (run[nm] || 0) + 1; nm = nm + '-' + run[nm]; }
    rec.total++;
    if (nm !== c.name) {
      rec.renamed++;
      if (rec.ex.length < MAXEX) rec.ex.push(c.name + ' → ' + nm);
      if (!args.dry) { if (!c.getPluginData('u')) c.setPluginData('u', c.name); c.name = nm; }
    }
    if (c.type !== 'INSTANCE') { rec.depth++; await nameKids(c, rec); rec.depth--; }
  }
}
for (const id of args.frameIds || []) {
  const f = await figma.getNodeByIdAsync(id);
  if (!f || f.removed) { res.frames.push({ id, error: 'không thấy' }); continue; }
  const rec = { id, name: f.name, total: 0, renamed: 0, ex: [], bad: [], depth: 0 };
  await nameKids(f, rec);
  delete rec.depth; res.frames.push(rec);
}
// cả page (component + icon): mọi set / component đứng riêng
const compIds = [...(args.compIds || [])];
for (const pid of args.pageIds || []) {
  const pg = await figma.getNodeByIdAsync(pid); if (!pg) continue;
  await pg.loadAsync();
  for (const m of pg.findAll(n => n.type === 'COMPONENT_SET' || (n.type === 'COMPONENT' && n.parent.type !== 'COMPONENT_SET'))) compIds.push(m.id);
}
for (const id of compIds) {
  const s = await figma.getNodeByIdAsync(id);
  if (!s || s.removed) { res.comps.push({ id, error: 'không thấy' }); continue; }
  const rec = { id, name: s.name, total: 0, renamed: 0, ex: [], bad: [], depth: 0 };
  for (const v of s.type === 'COMPONENT_SET' ? s.children : [s]) await nameKids(v, rec);
  delete rec.depth; res.comps.push(rec);
}
return res;
