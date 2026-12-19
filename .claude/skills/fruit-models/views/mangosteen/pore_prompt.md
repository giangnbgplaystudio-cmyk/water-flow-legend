# Pore analysis of mang_cut.png (ChatGPT, 2026-12-08) — https://chatgpt.com/c/6b181677-d954-83ec-8554-e4e5a23f614a

## Prompt (AI 3D texture generator)
Texture the existing mangosteen model without changing its geometry, proportions or silhouette. Match the reference's matte open-cell sponge foam. Purple body #B42FC0, lime-green sepals and stalk #AADE0F. Add approximately 550 visible body pores per hemisphere and 45 per sepal. Use randomly distributed irregular rounded cavities, 0.5–5.5% of fruit diameter, mixing 65% small, 27% medium and 8% large pores. Add dense 0.15–0.5% micro-porosity between cavities. Use rounded soft rims, recessed hue-matched dark interiors, finer pores on green parts, natural cellular grain and subtle ambient occlusion. Generate seamless 4K PBR albedo, normal, height, roughness and AO maps. Roughness 0.9, metallic 0. No gloss, black dots, regular patterns or baked directional lighting. Preserve all original geometry.

## Numbers
- pore size (% of body diameter): small 0.5–1.3 (65%), medium 1.3–2.5 (27%), large 2.5–5.5 (8%), micro 0.15–0.5; sepal 0.3–2.8, stalk 0.2–1.8
- count: body front half 550 (450–650), per sepal 45 (35–60); coverage 20–30%; edge gap 0.3–1.5%; random, mild clustering
- colours: body base #B42FC0, light #CB43D9, shadow #7F0F8C, pore interior #52005C, pore rim #DE5BED;
  sepal base #AADE0F, light #D3F734, shadow #89C304, pore interior #569400
- light: upper-left-front, soft diffuse, dir (-0.45, 0.72, 0.53) (x right, y up, z to viewer), matte, strong AO in pores

## Tried (2026-12-08)
- Tripo Texture, text prompt: the prompt above (with #hex and en dashes) -> "Texture Generation failed"; an ASCII rewrite
  generated but swapped the colours (green body, purple sepals), big blobs, no pores. Text-to-texture is not usable for pores.
- The numbers -> presets/pores_fruit_ref.json (regen_pores): body 1052 pores, sepals 366, grain 0.05 -> sheet
  tripo_mang3/mangosteen_sheet_ref1.png (test, not in Unity).
