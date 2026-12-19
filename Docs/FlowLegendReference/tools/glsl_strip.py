import sys, glob, os, re, json
root = r"d:/UnityProject/water-flow-legend/Docs/FlowLegendReference/exported/shader_glsl/glsl"
for pat in sys.argv[1:]:
    for d in glob.glob(os.path.join(root, pat)):
        v = json.load(open(os.path.join(d, "variants.json")))
        print("#####", os.path.basename(d))
        seen = {}
        for var in v["variants"]:
            seen.setdefault(var["blob"], []).append((var["pass"], tuple(var["keywords"])))
        for b, lst in seen.items():
            kws = sorted(set(k for _, k in lst))
            print("--- blob", b, "pass", sorted(set(p for p, _ in lst)), "kw", kws[:6], "...(%d)" % len(kws))
        # print only the blobs given via env FILTER or the first two
        for f in sorted(glob.glob(os.path.join(d, "b*.glsl")), key=lambda x: int(re.findall(r"b(\d+)", os.path.basename(x))[0])):
            s = open(f, encoding="utf-8", errors="replace").read()
            s = re.sub(r"#define HLSLCC.*?#endif\n#endif\n", "", s, flags=re.S)
            s = re.sub(r"#if HLSLCC_ENABLE_UNIFORM_BUFFERS.*?#endif\n", "", s, flags=re.S)
            s = re.sub(r"#define UNITY_SUPPORTS_UNIFORM_LOCATION 1\n#if UNITY_SUPPORTS_UNIFORM_LOCATION.*?#endif\n", "", s, flags=re.S)
            s = re.sub(r"\n\s*\n", "\n", s)
            print(">>>>", os.path.basename(f))
            print(s)
