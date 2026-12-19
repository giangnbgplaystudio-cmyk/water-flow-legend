"""Pack exported/ui/<prefab>.json (tools/ui_dump.py output) into JsonUtility-friendly files for the Unity UI builder.

Usage: python pack_ui_for_unity.py [prefab ...]   (default: in-game HUD + segment/level result screens)
Output: exported/unity/ui/<prefab>.json  {name, nodes:[...], sprites:[{png,name,border,ppu,pivot}]}
Only the components the builder reproduces are kept (RectTransform, Image, TextMeshProUGUI, layout groups,
ContentSizeFitter, LayoutElement, CanvasGroup, Button, Canvas, DynamicElement); everything else is listed by type name.
"""
import json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
EXP = os.path.join(HERE, '..', 'exported')
UI = os.path.join(EXP, 'ui')
OUT = os.path.join(EXP, 'unity', 'ui')
DEFAULT = ['gui_screens_ingame', 'gui_screens_levelresult', 'tutorannouncer', 'tutorfinger']
ALIGN_H = {'Left': 0, 'Center': 1, 'Right': 2, 'Justified': 3, 'Flush': 4, 'Geometry': 5}
ALIGN_V = {'Top': 0, 'Middle': 1, 'Bottom': 2, 'Baseline': 3, 'Geometry': 4, 'Capline': 5}
CHILD_ALIGN = ['UpperLeft', 'UpperCenter', 'UpperRight', 'MiddleLeft', 'MiddleCenter', 'MiddleRight', 'LowerLeft', 'LowerCenter', 'LowerRight']
IMG_TYPE = {'Simple': 0, 'Sliced': 1, 'Tiled': 2, 'Filled': 3}
FILL = {'Horizontal': 0, 'Vertical': 1, 'Radial90': 2, 'Radial180': 3, 'Radial360': 4}
FIT = {'Unconstrained': 0, 'MinSize': 1, 'PreferredSize': 2}
STYLE = {'Normal': 0, 'Bold': 1, 'Italic': 2, 'Underline': 4, 'LowerCase': 8, 'UpperCase': 16, 'SmallCaps': 32}


def sprite_meta(png_rel, cache):
    if not png_rel or png_rel in cache:
        return
    base = os.path.splitext(os.path.basename(png_rel))[0]
    meta = {'png': os.path.basename(png_rel), 'name': base, 'border': [0, 0, 0, 0], 'ppu': 100.0, 'pivot': [0.5, 0.5]}
    j = os.path.join(EXP, 'sprite', base + '.json')
    if os.path.exists(j):
        rf = json.load(open(j, encoding='utf-8')).get('raw_fields', {})
        b = rf.get('m_Border', {})
        meta['border'] = [b.get('x', 0), b.get('y', 0), b.get('z', 0), b.get('w', 0)]  # L,B,R,T
        meta['ppu'] = rf.get('m_PixelsToUnits', 100.0)
        p = rf.get('m_Pivot', {})
        meta['pivot'] = [p.get('x', 0.5), p.get('y', 0.5)]
    cache[png_rel] = meta


def style_flags(s):
    if isinstance(s, int):
        return s
    v = 0
    for part in str(s).replace(' ', '').split(','):
        v |= STYLE.get(part, 0)
    return v


def pack(name):
    d = json.load(open(os.path.join(UI, name + '.json'), encoding='utf-8'))
    sprites = {}
    nodes = []
    # DynamicElementsSequence: show delay per referenced DynamicElement (by pid) -> startDelay of the owning node
    de_node = {c.get('pid'): i for i, n in enumerate(d['nodes']) for c in n['comps'] if c['type'] == 'DynamicElement'}
    start_delay = {}
    for n in d['nodes']:
        for c in n['comps']:
            if c['type'] == 'DynamicElementsSequence':
                f = c.get('fields') or {}
                for e in f.get('showDynamicElementDelays', []):
                    pid = (e.get('animationTween') or {}).get('pid')
                    if pid in de_node:
                        start_delay[de_node[pid]] = f.get('showDelay', 0.0) + e.get('delay', 0.0)
    for idx, n in enumerate(d['nodes']):
        r = n.get('rect') or {}
        o = {'name': n['name'], 'parent': n['parent'], 'active': bool(n['active']), 'layer': n.get('layer', 5),
             'anchorMin': r.get('anchorMin', [0.5, 0.5]), 'anchorMax': r.get('anchorMax', [0.5, 0.5]),
             'anchoredPosition': r.get('anchoredPosition', [0, 0]), 'sizeDelta': r.get('sizeDelta', [100, 100]),
             'pivot': r.get('pivot', [0.5, 0.5]), 'posZ': r.get('localPositionZ', 0.0),
             'rot': r.get('localRotation', [0, 0, 0, 1]), 'scale': r.get('localScale', [1, 1, 1]),
             'hasImage': False, 'hasText': False, 'hasHLG': False, 'hasVLG': False, 'hasCSF': False, 'hasLE': False,
             'hasCG': False, 'hasButton': False, 'hasCanvas': False, 'others': [], 'anims': [],
             'animStartDelay': start_delay.get(idx, 0.0)}
        for c in n['comps']:
            t = c['type']
            f = c.get('fields', c)
            if t == 'Image':
                sp = f.get('m_Sprite')
                png = sp.get('png') if isinstance(sp, dict) else None
                sprite_meta(png, sprites)
                o.update(hasImage=True, imgSprite=os.path.basename(png) if png else '', imgColor=f['m_Color'],
                         imgType=IMG_TYPE.get(f['m_Type'], 0), imgPreserve=f['m_PreserveAspect'], imgFillCenter=f['m_FillCenter'],
                         imgFillMethod=FILL.get(f['m_FillMethod'], 4), imgFillAmount=f['m_FillAmount'],
                         imgFillClockwise=f['m_FillClockwise'], imgFillOrigin=f['m_FillOrigin'],
                         imgPPUM=f.get('m_PixelsPerUnitMultiplier', 1.0), imgRaycast=f['m_RaycastTarget'],
                         imgEnabled=c.get('enabled', True))
            elif t == 'TextMeshProUGUI':
                o.update(hasText=True, txt=f.get('m_text', ''), txtColor=f.get('m_fontColor', [1, 1, 1, 1]),
                         txtSize=f.get('m_fontSize', 36), txtSizeBase=f.get('m_fontSizeBase', 36),
                         txtAuto=f.get('m_enableAutoSizing', False), txtMin=f.get('m_fontSizeMin', 18), txtMax=f.get('m_fontSizeMax', 72),
                         txtStyle=style_flags(f.get('m_fontStyle', 'Normal')),
                         txtAlignH=ALIGN_H.get(f.get('m_HorizontalAlignment', 'Center'), 1), txtAlignV=ALIGN_V.get(f.get('m_VerticalAlignment', 'Middle'), 1),
                         txtCharSpacing=f.get('m_characterSpacing', 0), txtLineSpacing=f.get('m_lineSpacing', 0),
                         txtWrap=f.get('m_TextWrappingMode', 'Normal') != 'NoWrap', txtMargin=f.get('m_margin', [0, 0, 0, 0]),
                         txtRaycast=f.get('m_RaycastTarget', False), txtEnabled=c.get('enabled', True),
                         txtVertexGradient=f.get('m_enableVertexGradient', False),
                         txtGradient=[f.get('m_fontColorGradient', {}).get(k, [1, 1, 1, 1]) for k in ('topLeft', 'topRight', 'bottomLeft', 'bottomRight')])
            elif t in ('HorizontalLayoutGroup', 'VerticalLayoutGroup'):
                key = 'H' if t[0] == 'H' else 'V'
                o['has' + key + 'LG'] = True
                o['lg' + key] = {'padding': f['m_Padding'], 'align': CHILD_ALIGN.index(f['m_ChildAlignment']), 'spacing': f['m_Spacing'],
                                 'expandW': f['m_ChildForceExpandWidth'], 'expandH': f['m_ChildForceExpandHeight'],
                                 'ctrlW': f['m_ChildControlWidth'], 'ctrlH': f['m_ChildControlHeight'],
                                 'scaleW': f['m_ChildScaleWidth'], 'scaleH': f['m_ChildScaleHeight'], 'reverse': f.get('m_ReverseArrangement', False)}
            elif t == 'ContentSizeFitter':
                o.update(hasCSF=True, csfH=FIT[f['m_HorizontalFit']], csfV=FIT[f['m_VerticalFit']])
            elif t == 'LayoutElement':
                o.update(hasLE=True, le=[f['m_MinWidth'], f['m_MinHeight'], f['m_PreferredWidth'], f['m_PreferredHeight'],
                                         f['m_FlexibleWidth'], f['m_FlexibleHeight']], leIgnore=f['m_IgnoreLayout'], lePriority=f['m_LayoutPriority'])
            elif t == 'CanvasGroup':
                o.update(hasCG=True, cgAlpha=f['alpha'], cgInteractable=f['interactable'], cgBlocks=f['blocksRaycasts'], cgIgnoreParent=f['ignoreParentGroups'])
            elif t == 'Button':
                col = f['m_Colors']
                o.update(hasButton=True, btnTransition=f['m_Transition'], btnColors=[x for k in ('m_NormalColor', 'm_HighlightedColor', 'm_PressedColor', 'm_SelectedColor', 'm_DisabledColor') for x in col[k]],
                         btnFade=col['m_FadeDuration'], btnInteractable=f['m_Interactable'])
            elif t == 'Canvas':
                o.update(hasCanvas=True, cvOverride=f['overrideSorting'], cvOrder=f['sortingOrder'], cvRenderMode=f['renderMode'], cvPlane=f['planeDistance'])
            elif t == 'DynamicElement':
                for a in f.get('animationsSettings', []):
                    keys = a.get('curve', {}).get('keys(t,v,in,out)', [])
                    o['anims'].append({'type': a['type'], 'join': a['joinType'], 'delay': a['delay'], 'duration': a['duration'], 'ease': a['ease'],
                                       'inverted': a['inverted'], 'f': a['floatValue'], 'v': a['vectorValue'], 'c': a['colorValue'],
                                       'curve': [x for k in keys for x in k], 'target': (a.get('target') or {}).get('name', '')})
            else:
                if t != 'CanvasRenderer':
                    o['others'].append(t)
        nodes.append(o)
    os.makedirs(OUT, exist_ok=True)
    out = {'name': d['name'], 'nodes': nodes, 'sprites': list(sprites.values())}
    with open(os.path.join(OUT, name + '.json'), 'w', encoding='utf-8') as fh:
        json.dump(out, fh, ensure_ascii=False)
    print(name, 'nodes', len(nodes), 'sprites', len(sprites))


if __name__ == '__main__':
    for p in (sys.argv[1:] or DEFAULT):
        pack(p)
