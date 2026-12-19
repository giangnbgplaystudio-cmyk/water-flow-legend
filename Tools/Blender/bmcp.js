// Gửi 1 lệnh tới addon "MCP for Blender" (localhost:9876).
// node bmcp.js <type> [params.json | -] ; với execute_code: node bmcp.js code <file.py>
const net = require('net'), fs = require('fs');
const [, , type, arg] = process.argv;
let cmd;
if (type === 'code') cmd = { type: 'execute_code', params: { code: fs.readFileSync(arg, 'utf8') } };
else cmd = { type, params: arg ? JSON.parse(arg === '-' ? fs.readFileSync(0, 'utf8') : fs.readFileSync(arg, 'utf8')) : {} };
const sock = net.createConnection({ host: '127.0.0.1', port: 9876 }, () => sock.write(JSON.stringify(cmd)));
let buf = '';
sock.setTimeout(600000, () => { console.error('timeout'); sock.destroy(); process.exit(2); });
sock.on('data', d => {
  buf += d.toString('utf8');
  try { const r = JSON.parse(buf); console.log(JSON.stringify(r, null, 1)); sock.end(); process.exit(r.status === 'error' ? 1 : 0); } catch (_) { /* chưa đủ */ }
});
sock.on('error', e => { console.error('socket error:', e.message); process.exit(3); });
