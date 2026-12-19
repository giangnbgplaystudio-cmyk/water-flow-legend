# Builds the regen_pores.py config for a fruit preset: one zone per preset zone, target = the zone's median painted
# colour (gain 1: the gradient stays), match = the zone's 1-99 percentile colour range +- 12, tiers from presets/pores_fruit.json by zone "pores" kind.
#   python pores_cfg.py <pores_fruit.json> <preset.json> <out>/<name>_zone_colors.json <out>/pores.json
import sys, json
tpl, spec, med = (json.load(open(a)) for a in sys.argv[1:4])
cfg = {k: tpl[k] for k in ("slope", "slope_max", "height_blur", "lum_recolor")}
cfg["zones"] = []
for z in spec["zones"]:
    c = med[z["name"]]
    # match = the zone's real colour range (gradient + AO): an island whose median falls outside gets no pores
    lo, hi = med.get(z["name"] + "@lo", c), med.get(z["name"] + "@hi", c)
    zc = {"name": z["name"], "target": c, "match_lo": [max(0, v - 12) for v in lo], "match_hi": [min(255, v + 12) for v in hi]}
    kind = z.get("pores", "body" if not cfg["zones"] else "part")
    if kind != "none":
        zc.update(tpl[kind])
    cfg["zones"].append(zc)
json.dump(cfg, open(sys.argv[4], "w"), indent=1)
