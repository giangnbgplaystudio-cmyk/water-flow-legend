# Artist model -> ref colour + ref pores, whole chain:
#   bash run.sh <preset.json> <out dir> <tag> [Res/Models dir]      (no models dir = Blender preview only, ~2 min)
# art_prep -> import_art -> bake_shadow -> art_texture -> uvmap -> tile_pores -> project_ref -> 6 views + score
# [-> fruit_export to <models>/<Name>/]. Scripts of fruit-models and sponge-pores are reused as they are.
set -e
D=$(cd "$(dirname "$0")" && pwd)
FM=$D/../../fruit-models/scripts
B=${BLENDER:-"C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe"}
OUT=$2; TAG=$3; MOD=$4
mkdir -p $OUT
P=$OUT/preset.json
# preset paths are relative to this skill: write a copy with absolute paths, every script reads that one
python - "$1" "$P" "$D/.." <<'EOF'
import json, os, sys
s = json.load(open(sys.argv[1])); root = os.path.abspath(sys.argv[3])
ab = lambda p: p if os.path.isabs(p) else os.path.normpath(os.path.join(root, p)).replace("\\", "/")
s["ref"] = ab(s["ref"])
for k in ("fbx", "texture"):
    if s["art"].get(k):
        s["art"][k] = ab(s["art"][k])
s.setdefault("project", {})["ref"] = ab(s["project"].get("ref", s["ref"]))
fr = s.get("tile_pores", {}).get("from_ref")
if fr:
    fr["ref"] = ab(fr.get("ref", s["ref"]))
s["texel_zones"] = True
json.dump(s, open(sys.argv[2], "w"), indent=1)
EOF
python $D/auto_boxes.py $P
N=$(python -c "import json;print(json.load(open('$P'))['name'])")
REF=$(python -c "import json;print(json.load(open('$P'))['ref'])")
python $D/art_prep.py $P $OUT
"$B" --background --factory-startup --python $D/import_art.py -- $P $OUT 2>&1 | grep "\[art\]\|Error\|failed" || true
"$B" --background --factory-startup --python $FM/bake_shadow.py -- $P $OUT 2>&1 | grep "Error" || true
python $D/art_texture.py $P $OUT
python $FM/../../sponge-pores/scripts/uvmap.py $OUT/${N}_mesh.txt $OUT/sponge_${N}_BaseColor.png $OUT/${N}_uv.npz > /dev/null
python $FM/tile_pores.py $P $OUT - $OUT/tex_tile
python $FM/project_ref.py $P $OUT "$REF" $OUT/tex_tile
"$B" --background --factory-startup --python $FM/fruit_preview.py -- $P $OUT $OUT/tex_tile > /dev/null 2>&1
python $FM/compose.py $P $OUT "$REF" $TAG
python $FM/compare_ref.py "$REF" $OUT/${N}_view_0.png $OUT/${N}_cmp_$TAG.png
if [ -n "$MOD" ]; then
  "$B" --background --factory-startup --python $FM/fruit_export.py -- $P $OUT $OUT/tex_tile $MOD 2>&1 | grep "\[export\]"
fi
