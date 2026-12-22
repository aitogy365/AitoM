// Dựng tệp chương trình Node-RED cho USR-M300 từ lõi aito-m300-engine.js.
// Chạy: node src/Edge/M300NodeRed/build-flow.js  → ghi aito-m300-flow.json (mẫu, giữ chỗ __AITO_GATEWAY_ID__ / __AITO_SERVER__ / __AITO_GATEWAY_TOKEN__).
// Website (Cài đặt › Dự án › Truyền tin › "Tải chương trình Node-RED") thay giữ chỗ bằng mã gateway + địa chỉ máy chủ của dự án.
'use strict';
const fs = require('fs');
const path = require('path');

const engine = fs.readFileSync(path.join(__dirname, 'aito-m300-engine.js'), 'utf8');
const TAB = 'aito_m300_tab';
let n = 0;
const id = name => 'aito_' + name + '_' + (++n);
const at = (x, y) => ({ x, y, z: TAB });

const ids = {
  tick: id('tick'), boot: id('boot'), read: id('readq'), restore: id('restore'), eng: id('engine'),
  tx1: id('tx1'), tx2: id('tx2'), http: id('http'), httpBack: id('httpback'), catchHttp: id('catch'), httpErr: id('httperr'),
  write: id('writeq'), dbg: id('debug'), rx1: id('rx1'), rx2: id('rx2'), startRx: id('startrx'), cfgPorts: id('cfgports'),
  note1: id('note'), note2: id('note'), note3: id('note'),
};

const nodes = [
  { id: TAB, type: 'tab', label: 'AitoGSM – USR-M300', disabled: false,
    info: 'AitoGSM: đo ADL-200A / Z-8AI đúng mốc chu kỳ dự án, gửi HTTPS có xác nhận, đệm tệp khi mất mạng. Mã gateway, máy chủ và token gateway ở biến môi trường của tab.',
    env: [{ name: 'AITO_GATEWAY_ID', value: '__AITO_GATEWAY_ID__', type: 'str' }, { name: 'AITO_SERVER', value: '__AITO_SERVER__', type: 'str' },
      { name: 'AITO_GATEWAY_TOKEN', value: '__AITO_GATEWAY_TOKEN__', type: 'str' }] }, // RS-04: token riêng của gateway

  { id: ids.note1, type: 'comment', name: '① Kéo 2 nút "serial config" của M300: COM1 và COM2 – 8 bit dữ liệu, không parity, 1 stop bit, baud theo website (ADL-200A: 38400). Nối nút "Cấu hình cổng (1 lần)" vào cả hai.',
    info: '', ...at(380, 40), wires: [] },
  { id: ids.note2, type: 'comment', name: '② Kéo "serial send" COM1 và COM2: nối từ "→ gửi COM1" / "→ gửi COM2". Kéo "serial receive" COM1 và COM2: nối "Bật nhận (1 lần)" vào, và nối đầu ra của chúng vào "nhận COM1" / "nhận COM2".',
    info: '', ...at(380, 80), wires: [] },
  { id: ids.note3, type: 'comment', name: '③ Deploy. Xem nhật ký ở tab Debug. Tệp hàng đợi: aito-m300-queue.json (thư mục làm việc của Node-RED).', info: '', ...at(380, 120), wires: [] },

  { id: ids.cfgPorts, type: 'inject', name: 'Cấu hình cổng (1 lần)', props: [{ p: 'payload' }], repeat: '', crontab: '', once: true, onceDelay: '1',
    topic: '', payload: 'config', payloadType: 'str', ...at(160, 180), wires: [[]] },
  { id: ids.startRx, type: 'inject', name: 'Bật nhận (1 lần)', props: [{ p: 'payload' }], repeat: '', crontab: '', once: true, onceDelay: '2',
    topic: '', payload: 'start', payloadType: 'str', ...at(160, 220), wires: [[]] },

  { id: ids.boot, type: 'inject', name: 'Khởi động: đọc hàng đợi', props: [{ p: 'payload' }], repeat: '', crontab: '', once: true, onceDelay: '0.5',
    topic: '', payload: '', payloadType: 'date', ...at(160, 300), wires: [[ids.read]] },
  { id: ids.read, type: 'file in', name: 'đọc aito-m300-queue.json', filename: 'aito-m300-queue.json', filenameType: 'str', format: 'utf8', chunk: false,
    sendError: false, encoding: 'utf8', allProps: false, ...at(400, 300), wires: [[ids.restore]] },
  { id: ids.restore, type: 'change', name: 'restore', rules: [{ t: 'set', p: 'topic', pt: 'msg', to: 'restore', tot: 'str' }], ...at(600, 300), wires: [[ids.eng]] },
  { id: ids.tick, type: 'inject', name: 'nhịp 250 ms', props: [{ p: 'topic', vt: 'str' }], repeat: '0.25', crontab: '', once: true, onceDelay: '3',
    topic: 'tick', ...at(160, 360), wires: [[ids.eng]] },
  { id: ids.rx1, type: 'change', name: 'nhận COM1', rules: [{ t: 'set', p: 'topic', pt: 'msg', to: 'rx', tot: 'str' }, { t: 'set', p: 'port', pt: 'msg', to: 'COM1', tot: 'str' }],
    ...at(600, 420), wires: [[ids.eng]] },
  { id: ids.rx2, type: 'change', name: 'nhận COM2', rules: [{ t: 'set', p: 'topic', pt: 'msg', to: 'rx', tot: 'str' }, { t: 'set', p: 'port', pt: 'msg', to: 'COM2', tot: 'str' }],
    ...at(600, 460), wires: [[ids.eng]] },
  { id: ids.httpBack, type: 'change', name: 'phản hồi HTTPS', rules: [{ t: 'set', p: 'topic', pt: 'msg', to: 'http', tot: 'str' }], ...at(1180, 560), wires: [[ids.eng]] },
  { id: ids.httpErr, type: 'change', name: 'lỗi mạng', rules: [{ t: 'set', p: 'topic', pt: 'msg', to: 'httperr', tot: 'str' }], ...at(1180, 620), wires: [[ids.eng]] },
  { id: ids.catchHttp, type: 'catch', name: 'lỗi HTTPS', scope: [ids.http], uncaught: false, ...at(980, 620), wires: [[ids.httpErr]] },

  { id: ids.eng, type: 'function', name: 'AitoGSM M300', outputs: 5, timeout: 0, noerr: 0, initialize: engine
      + "\ncontext.set('engine', createEngine({ gatewayId: env.get('AITO_GATEWAY_ID'), server: env.get('AITO_SERVER'), token: env.get('AITO_GATEWAY_TOKEN') }));\n",
    finalize: '', libs: [],
    func: "const e = context.get('engine');\nconst o = e.handle(msg);\nconst s = e.state;\n"
      + "node.status({ fill: s.cfg ? (s.queue.length > 0 ? 'yellow' : 'green') : 'red', shape: 'dot', text: (s.cfg ? 'cấu hình v' + s.cfgVersion : 'chưa có cấu hình') + ' · chờ gửi ' + s.queue.length });\n"
      + 'return o;',
    ...at(840, 400), wires: [[ids.tx1], [ids.tx2], [ids.http], [ids.write], [ids.dbg]] },

  { id: ids.tx1, type: 'change', name: '→ gửi COM1', rules: [{ t: 'delete', p: 'topic', pt: 'msg' }], ...at(1120, 340), wires: [[]] },
  { id: ids.tx2, type: 'change', name: '→ gửi COM2', rules: [{ t: 'delete', p: 'topic', pt: 'msg' }], ...at(1120, 380), wires: [[]] },
  { id: ids.http, type: 'http request', name: 'HTTPS AitoGSM', method: 'use', ret: 'txt', paytoqs: 'ignore', url: '', tls: '', persist: false,
    proxy: '', insecureHTTPParser: false, authType: '', senderr: false, headers: [], ...at(1120, 440), wires: [[ids.httpBack]] },
  { id: ids.write, type: 'file', name: 'ghi aito-m300-queue.json', filename: 'aito-m300-queue.json', filenameType: 'str', appendNewline: false,
    createDir: true, overwriteFile: 'true', encoding: 'utf8', ...at(1140, 500), wires: [[]] },
  { id: ids.dbg, type: 'debug', name: 'nhật ký AitoGSM', active: true, tosidebar: true, console: true, tostatus: false, complete: 'payload',
    targetType: 'msg', ...at(1140, 680), wires: [] },
];

const out = path.join(__dirname, 'aito-m300-flow.json');
fs.writeFileSync(out, JSON.stringify(nodes, null, 2) + '\n');
if (require.main === module) console.log('đã ghi ' + out + ' (' + nodes.length + ' nút)');
module.exports = { nodes };
