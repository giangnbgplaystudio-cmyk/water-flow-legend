# POST ảnh (thứ tự need_sz.json) lên token của Figma MCP upload_assets: py -3 post_live.py <offset> <tok1> <tok2> ...
# cwd = <live> (có need_sz.json + img2/). Trang đích: env U2F_PAGE (mặc định 0:1). Ảnh rơi lên page đó -> chuyển vào frame giữ ảnh
# (Tmp-ScreenImages), tên node = tên ảnh, rồi thêm tên vào uploaded.json. Xem references/live_batch.md.
import json, os, sys, urllib.parse, urllib.request, concurrent.futures as cf
L = json.load(open('need_sz.json'))
off = int(sys.argv[1]); toks = sys.argv[2:]
PAGE = urllib.parse.quote(os.environ.get('U2F_PAGE', '0:1'), safe='')
jobs = list(zip(toks, L[off:off + len(toks)]))


def post(j):
    tok, e = j
    url = f"https://mcp.figma.com/mcp/upload/{tok}/submit?scaleMode=FILL&currentPageId={PAGE}"
    req = urllib.request.Request(url, data=open(f'img2/{e[0]}.png', 'rb').read(), method='POST', headers={'Content-Type': 'image/png'})
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            return e[0], r.status
    except Exception as ex:
        return e[0], str(ex)[:150]


with cf.ThreadPoolExecutor(6) as ex:
    res = list(ex.map(post, jobs))
bad = [r for r in res if r[1] != 200]
print(len(res), 'posted,', len(bad), 'failed', bad)
