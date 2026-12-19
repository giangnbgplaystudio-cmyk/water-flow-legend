# Re-texture only (after fruit_model.py + bake_shadow.py): gradient + AO + shadow -> tiled pores -> export to Unity.
#   bash retex.sh <preset> <out> <models dir>
set -e
N=$(python -c "import json;print(json.load(open('$1'))['name'])")
D=$(cd "$(dirname "$0")" && pwd); SPEC=$1; OUT=$2; MOD=$3
B=${BLENDER:-"C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe"}
rel() { python -c "import json,os,sys;v=json.load(open('$SPEC'));[v:=v.get(k,{}) for k in sys.argv[1:]];print(v if not v or os.path.isabs(v) else os.path.join('$D/..',v)) if v else print('-')" "$@"; }
SHEET=$(rel tile_pores sheet)
python $D/make_texture.py $SPEC $OUT > /dev/null
python $D/../../sponge-pores/scripts/uvmap.py $OUT/${N}_mesh.txt $OUT/sponge_${N}_BaseColor.png $OUT/${N}_uv.npz > /dev/null
python $D/tile_pores.py $SPEC $OUT $SHEET $OUT/tex_tile
PREF=$(rel project ref)
if [ "$PREF" != "-" ]; then python $D/project_ref.py $SPEC $OUT "$PREF" $OUT/tex_tile; fi
"$B" --background --factory-startup --python $D/fruit_export.py -- $SPEC $OUT $OUT/tex_tile $MOD 2>&1 | grep "\[export\]"
