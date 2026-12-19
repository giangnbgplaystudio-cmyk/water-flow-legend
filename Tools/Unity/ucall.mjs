// Gọi thẳng cầu nối HTTP của plugin AnkleBreaker Unity MCP (localhost:7890) — dùng lại transport của server.
// node Tools/Unity/ucall.mjs <command> [jsonParams]
//   vd: node Tools/Unity/ucall.mjs editor/state
//       node Tools/Unity/ucall.mjs editor/execute-menu-item '{"menuPath":"Tools/Fish Eat All/Build Test Scene"}'
//       node Tools/Unity/ucall.mjs console/log '{"type":"error","limit":50}'
import { pathToFileURL } from "node:url";
const SERVER = process.env.UNITY_MCP_SERVER || "C:/Users/quan3/Tools/unity-mcp-server";
const { sendCommand } = await import(pathToFileURL(`${SERVER}/src/unity-editor-bridge.js`).href);
const [, , command, json] = process.argv;
if (!command) { console.error("usage: ucall.mjs <command> [jsonParams]"); process.exit(2); }
const params = json ? JSON.parse(json) : {};
try {
  const res = await sendCommand(command, params);
  console.log(typeof res === "string" ? res : JSON.stringify(res, null, 1));
  process.exit(0);
} catch (e) {
  console.error("ERROR:", e?.message || e);
  process.exit(1);
}
