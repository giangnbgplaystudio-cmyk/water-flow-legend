// eval_file.mjs <code.js> [args.json | '{"k":1}'] [--lib] [--atomic] [--timeout ms] — chạy 1 file code Plugin API qua bridge, in kết quả JSON.
// --lib: nối fig_lib.js phía trước (dùng helper rgb/alp/textFills/richSpans/...).
import { readFileSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { SKILL, openBridge, evalCall } from './bridge_util.mjs'
const argv = process.argv.slice(2)
const file = argv[0]
const a1 = argv[1] && !argv[1].startsWith('--') ? argv[1] : null
const args = a1 ? (existsSync(a1) ? JSON.parse(readFileSync(a1, 'utf8')) : JSON.parse(a1)) : {}
const ti = argv.indexOf('--timeout'); const timeout = ti >= 0 ? +argv[ti + 1] : 120000
let code = readFileSync(file, 'utf8')
if (argv.includes('--lib')) code = readFileSync(join(SKILL, 'fig_lib.js'), 'utf8') + '\n' + code
const client = await openBridge()
try { const r = await evalCall(client, code, args, 'eval ' + file.split(/[\/]/).pop(), timeout, argv.includes('--atomic')); console.log(JSON.stringify(r, null, 1)) }
finally { client.close() }
