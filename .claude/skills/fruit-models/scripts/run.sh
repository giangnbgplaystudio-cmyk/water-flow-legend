# Full fruit pipeline: model -> gradient + AO texture -> pores -> preview sheet.  bash run.sh <preset> <out> <ref> <tag> [quick]
# quick = skip pores (shape / colour iteration, ~30 s); without it regen_pores takes ~2-3 min: run in the background.
set -e
SPEC=$1; OUT=$2; REF=$3; TAG=$4; QUICK=$5
D=$(cd "$(dirname "$0")" && pwd); K=$D/../../sponge-pores/scripts; PR=$D/../presets
B=${BLENDER:-"C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe"}
N=$(python -c "import json;print(json.load(open('$SPEC'))['name'])")
"$B" --background --factory-startup --python $D/fruit_model.py -- $SPEC $OUT 2>&1 | grep "\[fruit\]\|Error"
python $D/make_texture.py $SPEC $OUT
mkdir -p $OUT/tex
if [ -z "$QUICK" ]; then
  python $K/uvmap.py $OUT/${N}_mesh.txt $OUT/sponge_${N}_BaseColor.png $OUT/${N}_uv.npz > /dev/null
  python $D/pores_cfg.py $PR/pores_fruit.json $SPEC $OUT/${N}_zone_colors.json $OUT/pores.json
  python $K/regen_pores.py --base $OUT/sponge_${N}_BaseColor.png --normal $OUT/sponge_${N}_Normal.png --uv $OUT/${N}_uv.npz \
    --cfg $OUT/pores.json --out-base $OUT/tex/sponge_${N}_BaseColor.png --out-normal $OUT/tex/sponge_${N}_Normal.png 2>&1 | grep -i "zone\|error"
else
  cp $OUT/sponge_${N}_BaseColor.png $OUT/sponge_${N}_Normal.png $OUT/tex/
fi
"$B" --background --factory-startup --python $D/fruit_preview.py -- $SPEC $OUT $OUT/tex > /dev/null 2>&1
python $D/compose.py $SPEC $OUT $REF $TAG
echo DONE
