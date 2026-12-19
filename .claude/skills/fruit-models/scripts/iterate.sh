# Shape + look iteration against the ref without Unity: model -> shadow -> gradient/AO -> tiled pores -> 6 views ->
# sheet + score of the front view (compare_ref.py).   bash iterate.sh <preset> <out> <ref.png> <tag>
set -e
D=$(cd "$(dirname "$0")" && pwd); SPEC=$1; OUT=$2; REF=$3; TAG=$4
B=${BLENDER:-"C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe"}
N=$(python -c "import json;print(json.load(open('$SPEC'))['name'])")
rel() { python -c "import json,os,sys;v=json.load(open('$SPEC'));[v:=v.get(k,{}) for k in sys.argv[1:]];print(v if not v or os.path.isabs(v) else os.path.join('$D/..',v)) if v else print('-')" "$@"; }
SHEET=$(rel tile_pores sheet)
"$B" --background --factory-startup --python $D/fruit_model.py -- $SPEC $OUT 2>&1 | grep "\[fruit\]\|Error" || true
"$B" --background --factory-startup --python $D/bake_shadow.py -- $SPEC $OUT 2>&1 | grep "Error" || true
python $D/make_texture.py $SPEC $OUT > /dev/null
python $D/../../sponge-pores/scripts/uvmap.py $OUT/${N}_mesh.txt $OUT/sponge_${N}_BaseColor.png $OUT/${N}_uv.npz > /dev/null
python $D/tile_pores.py $SPEC $OUT $SHEET $OUT/tex_tile > /dev/null
PREF=$(rel project ref)
if [ "$PREF" != "-" ]; then python $D/project_ref.py $SPEC $OUT "$PREF" $OUT/tex_tile; fi
"$B" --background --factory-startup --python $D/fruit_preview.py -- $SPEC $OUT $OUT/tex_tile > /dev/null 2>&1
python $D/compose.py $SPEC $OUT $REF $TAG
python $D/compare_ref.py $REF $OUT/${N}_view_0.png $OUT/${N}_cmp_$TAG.png
