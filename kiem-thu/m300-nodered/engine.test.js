// Kiểm thử lõi Node-RED USR-M300 (src/Edge/M300NodeRed/aito-m300-engine.js) – chạy: node --test kiem-thu/m300-nodered
// Thiết bị và máy chủ GIẢ, đồng hồ giả. Dữ liệu HƯ CẤU.
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { createEngine } = require('../../src/Edge/M300NodeRed/aito-m300-engine.js');

const T0 = Date.UTC(2026, 10, 26, 2, 58, 0); // 09:58 giờ VN
const SERVER = 'https://monitoring.aitogy.vn';

function config(over) {
  return Object.assign({
    gatewayId: 'M300A', gatewayModel: 'USR-M300', projectId: 'DA-01', stationId: 'ST05', configVersion: 1, pollSeconds: 300, heartbeatSeconds: 300,
    configCheckSeconds: 60, queueMax: 5000, modbusTimeoutMs: 1000, modbusRetry: 2, aceMeasureTimeoutMs: 120000, aceGapMs: 3000,
    serverEpoch: Math.floor(T0 / 1000), tzOffsetSeconds: 7 * 3600,
    https: { telemetryUrl: SERVER + '/api/v1/gateway-ingestion/telemetry', heartbeatUrl: SERVER + '/api/v1/gateway-ingestion/heartbeat' },
    mqtt: { password: 'khong-duoc-giu' },
    devices: [
      { deviceId: 'ADL-1', deviceType: 'ACE_ADL200A', port: 'COM1', slaveId: 1, controllerId: 1, command: 'MEA' },
      { deviceId: 'ADL-2', deviceType: 'ACE_ADL200A', port: 'COM1', slaveId: 2, controllerId: 1, command: 'MEA' },
      { deviceId: 'Z8-1', deviceType: 'SENECA_Z8AI', port: 'COM2', slaveId: 1, blocks: [
        { name: 'status', offset: 1, count: 1 }, { name: 'channels', offset: 2, count: 8 }, { name: 'scale', offset: 13, count: 48, chunk: 6 }, { name: 'errors', offset: 62, count: 1 }] },
    ],
  }, over || {});
}

/** Môi trường giả: đồng hồ, ADL-200A trên COM1, Z-8AI trên COM2, máy chủ HTTPS. */
function harness(opts) {
  opts = opts || {};
  let t = opts.t0 || T0;
  const e = createEngine({ now: () => t, gatewayId: 'M300A', server: SERVER, token: 'tok-M300A' });
  const sent = { COM1: [], COM2: [] }, posts = [], files = [], logs = [], requests = [];
  const pendingRx = []; // [{at, port, payload}]
  const pendingHttp = [];
  let online = opts.online !== false;
  let deviceSkewS = opts.deviceSkewS || 0;
  const regs = new Array(64).fill(0);
  regs[1] = 0; regs[62] = 0; // status, errors
  for (let c = 0; c < 8; c++) { regs[2 + c] = 5000 + c; const b = 13 + 6 * c; regs[b] = 4000; regs[b + 1] = 20000; regs[b + 2] = 0; regs[b + 3] = 10000; regs[b + 5] = 0x81; }
  let corruptOnce = opts.corruptOnce || 0;
  const asString = !!opts.asString;
  const aceAnswers = opts.aceAnswers || {};
  const silentZ8 = !!opts.silentZ8;

  function crc(buf) { return e.crc16(buf); }
  function z8(req) {
    const slave = req[0], off = req[2] * 256 + req[3], n = req[4] * 256 + req[5];
    if (n > 12) return Buffer.from([slave, 0x83, 2, 0, 0]); // Z-8AI thật từ chối đọc nhiều thanh ghi một lần
    const body = [slave, 3, 2 * n];
    for (let i = 0; i < n; i++) { const v = regs[off + i] & 0xFFFF; body.push(v >> 8, v & 0xFF); }
    const c = crc(Buffer.from(body)); body.push(c & 0xFF, (c >> 8) & 0xFF);
    const b = Buffer.from(body);
    if (corruptOnce > 0) { corruptOnce--; b[b.length - 1] ^= 0xFF; }
    return b;
  }
  function ace(text) {
    const m = /^>>\?1,(\d+),([A-Z]+)(:[^;]*)?;/.exec(text);
    const id = +m[1], cmd = m[2];
    if (aceAnswers[id] === 'silent') return null;
    const pad = n => String(n).padStart(2, '0');
    const dev = new Date(t + 7 * 3600e3 + deviceSkewS * 1000);
    if (cmd === 'GDD') return `<<!01,${pad(id)},GDD:${pad(dev.getUTCFullYear() % 100)}/${pad(dev.getUTCMonth() + 1)}/${pad(dev.getUTCDate())};\r\n`;
    if (cmd === 'GTT') return `<<!01,${pad(id)},GTT:${pad(dev.getUTCHours())}:${pad(dev.getUTCMinutes())}:${pad(dev.getUTCSeconds())};\r\n`;
    if (cmd === 'SDD' || cmd === 'STT' || cmd === 'SVE') { if (cmd === 'STT') deviceSkewS = 0; return `<<!01,${pad(id)},ACK;\r\n`; }
    return `<<!01,${pad(id)},MES:1,1,26/11/26,10:00:01,0000240000;\r\n<<!01,${pad(id)},MES:1,5,26/11/26,10:00:01,0000003000;\r\n`;
  }
  function route(o) {
    for (const [i, port] of [[0, 'COM1'], [1, 'COM2']])
      for (const m of o[i]) {
        sent[port].push(m.payload);
        if (port === 'COM2') { const r = silentZ8 ? null : z8(m.payload); if (r) pendingRx.push({ at: t + 50, port, payload: asString ? r.toString('latin1') : r }); }
        else { const r = ace(m.payload.toString('latin1')); const dl = opts.aceDelayMs || 900; if (r) { const half = Math.floor(r.length / 2); pendingRx.push({ at: t + dl - 100, port, payload: r.slice(0, half) }, { at: t + dl, port, payload: r.slice(half) }); } }
      }
    for (const m of o[2]) {
      requests.push(m);
      if (m.method === 'POST' && /telemetry/.test(m.url)) posts.push(JSON.parse(m.payload));
      pendingHttp.push({ at: t + 100, msg: m });
    }
    for (const m of o[3]) files.push(m.payload);
    for (const m of o[4]) logs.push(m.payload);
  }
  function deliver() {
    for (let i = 0; i < pendingRx.length;) {
      if (pendingRx[i].at <= t) { const r = pendingRx.splice(i, 1)[0]; route(e.handle({ topic: 'rx', port: r.port, payload: r.payload })); } else i++;
    }
    for (let i = 0; i < pendingHttp.length;) {
      if (pendingHttp[i].at > t) { i++; continue; }
      const { msg } = pendingHttp.splice(i, 1)[0];
      if (!online) { route(e.handle(Object.assign({}, msg, { topic: 'httperr' }))); continue; }
      if (msg.aito.kind === 'config') route(e.handle(Object.assign({}, msg, { topic: 'http', statusCode: 200, payload: JSON.stringify(Object.assign(config(opts.cfg), { serverEpoch: Math.floor(t / 1000) })) })));
      else route(e.handle(Object.assign({}, msg, { topic: 'http', statusCode: 202, payload: '{"status":"ACCEPTED"}' })));
    }
  }
  function run(ms) { const end = t + ms; while (t < end) { t += 250; deliver(); route(e.handle({ topic: 'tick' })); } }
  return { e, run, inject: m => route(e.handle(m)), sent, posts, requests, files, logs, now: () => t, setOnline: v => { online = v; }, setSkew: s => { deviceSkewS = s; }, regs };
}

test('đo đúng mốc tròn (giờ dự án), ADL COM1 tuần tự + Z-8AI COM2 song song, một bản tin đúng schema, gửi HTTPS được xác nhận thì xóa khỏi hàng đợi', () => {
  const h = harness({ deviceSkewS: 0 });
  h.run(60 * 1000);                                       // 09:59 – chưa tới mốc 10:00
  assert.equal(h.posts.length, 0);
  h.run(90 * 1000);
  assert.equal(h.posts.length, 1);
  const m = h.posts[0];
  assert.equal(m.timestamp, '2026-11-26T03:00:00.000Z');  // mốc 10:00 giờ VN
  assert.equal(m.gatewayModel, 'USR-M300');
  assert.equal(m.messageId, `M300A-${m.bootId}-1`);
  assert.deepEqual(m.devices.map(d => d.deviceId), ['ADL-1', 'ADL-2', 'Z8-1']);
  const a1 = m.devices[0];
  assert.equal(a1.communication.status, 'GOOD');
  assert.equal(a1.lines.length, 2);
  assert.match(a1.lines[0], /^<<!01,01,MES:1,1,/);
  const z = m.devices[2];
  assert.equal(z.communication.status, 'GOOD');
  assert.equal(z.channels.length, 8);
  assert.deepEqual(z.channels[0], { channel: 1, register: 40003, raw: 5000, quality: 'GOOD', scale: { ess: 4000, ees: 20000, nss: 0, nes: 10000, flags: 0x81 } });
  // thang đo đọc theo 6 thanh ghi (Z-8AI từ chối 48)
  const scaleReads = h.sent.COM2.filter(b => b[2] * 256 + b[3] >= 13 && b[2] * 256 + b[3] < 61);
  assert.equal(scaleReads.length, 8);
  assert.ok(scaleReads.every(b => b[5] === 6));
  // COM1: logger 1 trước logger 2; lệnh đúng cú pháp ACE
  assert.ok(h.sent.COM1.map(b => b.toString('latin1')).filter(s => /MEA/.test(s)).join('|') === '>>?1,1,MEA;\r|>>?1,2,MEA;\r');
  assert.equal(h.e.state.queue.length, 0);
  assert.equal(h.e.state.counters.sent, 1);
  assert.equal(h.e.state.cfg.mqtt.password, undefined);   // không giữ mật khẩu MQTT
});

test('mất mạng: bản tin nằm trong hàng đợi + ghi tệp; có mạng lại thì gửi bù đúng thứ tự, không mất mốc nào', () => {
  const h = harness();
  h.run(150 * 1000);                                      // mốc 10:00 gửi được
  h.setOnline(false);
  h.run(15 * 60 * 1000);                                  // 10:05, 10:10 mất mạng
  assert.ok(h.e.state.queue.length >= 2);
  const saved = JSON.parse(h.files[h.files.length - 1]);
  assert.equal(saved.queue.length, h.e.state.queue.length);
  const pending = h.e.state.queue.map(m => m.timestamp);
  h.setOnline(true);
  h.run(3 * 60 * 1000);
  assert.equal(h.e.state.queue.length, 0);
  const accepted = [...new Set(h.posts.map(p => p.timestamp))];
  for (const ts of pending) assert.ok(accepted.includes(ts), ts);
  assert.deepEqual(accepted, [...accepted].sort());       // đúng thứ tự thời gian
});

test('khởi động lại: khôi phục hàng đợi từ tệp rồi gửi', () => {
  const h = harness();
  h.run(30 * 1000);                                       // tải được cấu hình rồi mất mạng
  h.setOnline(false);
  h.run(16 * 60 * 1000);
  const file = h.files[h.files.length - 1];
  const n = JSON.parse(file).queue.length;
  assert.ok(n >= 3);
  const h2 = harness();
  h2.inject({ topic: 'restore', payload: file });
  assert.equal(h2.e.state.queue.length, n);
  h2.run(60 * 1000);
  assert.equal(h2.e.state.queue.length, 0);
  assert.equal(h2.posts.length, n);
});

test('ADL-200A lệch giờ 10 s: GDD, GTT → SDD, STT, SVE (ACK) rồi MEA; trong ngày không đọc giờ lại', () => {
  const h = harness({ deviceSkewS: 10 });
  h.run(150 * 1000);
  const cmds = h.sent.COM1.map(b => b.toString('latin1').replace('\r', ''));
  assert.deepEqual(cmds.slice(0, 6).map(c => c.replace(/:.*;/, ';')), ['>>?1,1,GDD;', '>>?1,1,GTT;', '>>?1,1,SDD;', '>>?1,1,STT;', '>>?1,1,SVE;', '>>?1,1,MEA;']);
  assert.match(cmds[2], /^>>\?1,1,SDD:26,11,26;$/);
  const a1 = h.posts[0].devices[0];
  assert.equal(a1.clock.state, 'SET');
  assert.equal(a1.clock.skewSeconds, 10);
  assert.equal(h.e.state.counters.clockSet, 1);           // thiết bị giả dùng chung đồng hồ: logger 2 đã đúng giờ sau khi chỉnh logger 1
  assert.equal(h.posts[0].devices[1].clock.state, 'OK');
  h.sent.COM1.length = 0;
  h.run(5 * 60 * 1000);
  assert.deepEqual(h.sent.COM1.map(b => b.toString('latin1').replace('\r', '')), ['>>?1,1,MEA;', '>>?1,2,MEA;']);
});

test('ADL-200A không trả lời: hỏi lại 1 lần, báo TIMEOUT; logger còn lại vẫn đo', () => {
  const h = harness({ aceAnswers: { 2: 'silent' } });
  h.run(150 * 1000 + 2 * 120 * 1000 + 30 * 1000);
  const m = h.posts[0];
  const a2 = m.devices.find(d => d.deviceId === 'ADL-2');
  assert.equal(a2.communication.errorCode, 'TIMEOUT');
  assert.equal(h.sent.COM1.filter(b => b.toString('latin1').startsWith('>>?1,2,MEA')).length, 2);
  assert.equal(m.devices.find(d => d.deviceId === 'ADL-1').communication.status, 'GOOD');
});

test('Modbus sai CRC: hỏi lại; byte nhận về dạng chuỗi (latin1) vẫn đúng', () => {
  const h = harness({ corruptOnce: 1, asString: true });
  h.run(150 * 1000);
  const z = h.posts[0].devices.find(d => d.deviceId === 'Z8-1');
  assert.equal(z.communication.status, 'GOOD');
  assert.equal(z.channels[7].raw, 5007);
});

test('Z-8AI không trả lời: raw null + TIMEOUT, không thay bằng 0', () => {
  const h = harness({ silentZ8: true });
  h.run(150 * 1000 + 10 * 1000);
  const z = h.posts[0].devices.find(d => d.deviceId === 'Z8-1');
  assert.equal(h.sent.COM2.length, 3);                    // khối đầu tiên: 1 lần + 2 lần hỏi lại, rồi dừng thiết bị
  assert.equal(z.communication.status, 'ERROR');
  assert.ok(z.channels.every(c => c.raw === null && c.quality === 'TIMEOUT'));
});

test('lệnh MODBUS dựng đúng khung + CRC (khớp máy thu thập)', () => {
  const h = harness();
  assert.equal(h.e.fc03(1, 2, 8).toString('hex').toUpperCase(), '010300020008E5CC');
});

test('tệp chương trình Node-RED (aito-m300-flow.json) khớp lõi hiện tại – chạy lại build-flow.js khi sửa lõi', () => {
  const fs = require('node:fs'), path = require('node:path');
  const flowPath = path.join(__dirname, '../../src/Edge/M300NodeRed/aito-m300-flow.json');
  const committed = fs.readFileSync(flowPath, 'utf8');
  const { nodes } = require('../../src/Edge/M300NodeRed/build-flow.js'); // dựng lại (ghi đè cùng nội dung)
  assert.equal(JSON.stringify(nodes, null, 2) + String.fromCharCode(10), committed);
  const fn = nodes.find(x => x.type === 'function');
  assert.ok(fn.initialize.includes(fs.readFileSync(path.join(__dirname, '../../src/Edge/M300NodeRed/aito-m300-engine.js'), 'utf8')));
  const tab = nodes.find(x => x.type === 'tab');
  assert.deepEqual(tab.env.map(e => e.value), ['__AITO_GATEWAY_ID__', '__AITO_SERVER__', '__AITO_GATEWAY_TOKEN__']);
  assert.ok(fn.initialize.includes("token: env.get('AITO_GATEWAY_TOKEN')"));
});

test('RS-04: mọi yêu cầu HTTPS (cấu hình, số liệu, nhịp sống) kèm token gateway trong header Authorization', () => {
  const h = harness();
  h.run(16 * 60 * 1000);
  const kinds = new Set(h.requests.map(m => m.aito && m.aito.kind));
  assert.ok(kinds.has('config') && kinds.has('telemetry') && kinds.has('heartbeat'));
  for (const m of h.requests) assert.equal((m.headers || {}).Authorization, 'Bearer tok-M300A', m.aito && m.aito.kind);
});

test('RS-23: chỉnh giờ ADL-200A vắt qua nửa đêm (SDD trước 0 h, STT sau 0 h) → gửi lại SDD ngày mới trước SVE', () => {
  // 23:59:05 giờ VN; chu kỳ 30 s → mốc 23:59:30; ADL trả lời chậm 9,5 s → SDD lúc ~23:59:51 (ngày 22), STT lúc ~00:00:02 (ngày 23)
  const h = harness({ t0: Date.UTC(2026, 11, 22, 16, 59, 5), deviceSkewS: 10, aceDelayMs: 9500, cfg: { pollSeconds: 30, serverEpoch: Math.floor(Date.UTC(2026, 11, 22, 16, 59, 5) / 1000) } });
  h.run(90 * 1000);
  const cmds = h.sent.COM1.map(b => b.toString('latin1').trim()).filter(c => /,1,(SDD|STT|SVE)/.test(c));
  assert.match(cmds[0], /SDD:26,12,22;$/);
  assert.match(cmds[1], /STT:00,00,/);
  assert.match(cmds[2], /SDD:26,12,23;$/, cmds.join(' | '));   // ngày mới
  assert.match(cmds[3], /SVE;$/);
});
