/*
 * AitoGSM – lõi chương trình Node-RED cho gateway USR-M300 (QĐ chủ dự án 26/11/2026, "cách 1": M300 tự đo, tự gửi).
 * Chuyển từ script Lua WECON đã thử trên thiết bị thật (src/Edge/WeconLua) – cùng bản tin gateway schema 1.0, cùng cấu hình từ website.
 *
 * Chạy TRONG một khối "function" của Node-RED (không require được tệp ngoài): tệp này được nhúng nguyên văn bởi build-flow.js.
 * Kiểm thử tự động trên máy tính: node --test kiem-thu/m300-nodered (thiết bị ADL-200A, Z-8AI giả; đồng hồ giả).
 *
 * Vào (msg.topic):  tick (mỗi 250 ms) · rx (msg.port = COM1|COM2, msg.payload = byte từ cổng) · http (phản hồi của khối http request)
 *                   · httperr (lỗi mạng của http request) · restore (nội dung tệp hàng đợi lúc khởi động) · boot (gatewayId, server)
 * Ra (mảng 5 cổng): [0] gửi COM1 · [1] gửi COM2 · [2] http request · [3] ghi tệp hàng đợi · [4] nhật ký
 *
 * Đường gửi: HTTPS POST (máy chủ trả 200/202 = đã nhận, chống trùng theo messageId) – CHƯA có xác nhận thì bản tin còn trong hàng đợi (tệp),
 * mất mạng bao lâu cũng gửi bù đúng thứ tự. M300 tự chuyển Ethernet ↔ 4G. Cấu hình kiểm lại mỗi configCheckSeconds (website đổi → áp ngay).
 * Đo đúng mốc tròn theo giờ dự án (giờ máy chủ gửi kèm cấu hình). Mỗi cổng một đường RS-485: hỏi tuần tự; hai cổng song song.
 * ACE ADL-200A: ">>?1,ID,MEA;" – gom nguyên văn dòng MES; mỗi ngày đọc giờ (GDD/GTT), lệch > 2 s chỉnh SDD/STT + SVE (QĐ 25/11 – lệnh chỉnh giờ có kiểm soát).
 * Seneca Z-8AI: Modbus RTU FC03 (chỉ đọc) – status, 8 kênh, thang đo theo từng 6 thanh ghi, errors; lỗi → raw null + quality (không thay bằng 0).
 */
'use strict';

function createEngine(opts) {
  opts = opts || {};
  const nowMs = opts.now || (() => Date.now());
  const S = {
    gatewayId: opts.gatewayId || '', server: (opts.server || '').replace(/\/+$/, ''), token: opts.token || '',
    cfg: null, cfgVersion: -1, clockOff: 0, tzOff: 0, lastSlot: null, seq: 0, bootId: 'N' + stamp(nowMs()),
    queue: [], dirty: false, lastSave: 0, inflight: null, nextSend: 0, backoff: 0, lastCfgAt: -1e15, cfgPending: false, lastHb: -1e15,
    ports: {}, cycle: null, clockOk: {}, clockTried: {},
    counters: { sent: 0, dropped: 0, httpErr: 0, overrun: 0, aceErr: 0, modbusErr: 0, clockSet: 0 },
  };

  function out() { return [[], [], [], [], []]; }
  // RS-04: máy chủ chỉ nhận yêu cầu kèm token riêng của gateway (website › Kết nối – có sẵn trong chương trình tải về)
  function hdr(extra) { return Object.assign({ Authorization: 'Bearer ' + S.token }, extra || {}); }
  function log(o, text) { o[4].push({ payload: '[AITO] ' + text }); }
  function utcIso(ms) { return new Date(ms).toISOString().replace(/\.\d{3}Z$/, '.000Z'); }
  function serverNow() { return nowMs() + S.clockOff; }

  // ------------------------------------------------------------------ Modbus RTU
  function crc16(buf) {
    let crc = 0xFFFF;
    for (const b of buf) { crc ^= b; for (let i = 0; i < 8; i++) crc = (crc & 1) ? (crc >>> 1) ^ 0xA001 : crc >>> 1; }
    return crc;
  }
  function fc03(slave, offset, count) {
    const b = Buffer.from([slave, 0x03, (offset >> 8) & 0xFF, offset & 0xFF, (count >> 8) & 0xFF, count & 0xFF]);
    const c = crc16(b);
    return Buffer.concat([b, Buffer.from([c & 0xFF, (c >> 8) & 0xFF])]);
  }
  function parseFc03(resp, slave, count) {
    if (resp.length >= 5 && resp[0] === slave && resp[1] === 0x83) return { err: 'MODBUS_EXCEPTION_' + resp[2] };
    const want = 5 + 2 * count;
    if (resp.length < want) return { err: 'MODBUS_TIMEOUT' };
    if (resp[0] !== slave || resp[1] !== 0x03 || resp[2] !== 2 * count) return { err: 'MODBUS_FRAME' };
    const c = crc16(resp.subarray(0, want - 2));
    if (resp[want - 2] !== (c & 0xFF) || resp[want - 1] !== ((c >> 8) & 0xFF)) return { err: 'MODBUS_CRC' };
    const v = [];
    for (let i = 0; i < count; i++) v.push(resp[3 + 2 * i] * 256 + resp[4 + 2 * i]);
    return { values: v };
  }
  const signed = v => (v >= 0x8000 ? v - 0x10000 : v);

  // ------------------------------------------------------------------ ACE ADL-200A
  const aceCmd = (d, cmd) => '>>?' + (d.controllerId || 1) + ',' + d.slaveId + ',' + cmd + ';\r';
  function aceLines(text) {
    return text.replace(/;<<!/g, ';\n<<!').split(/[\r\n]+/).map(l => l.trim()).filter(l => l.length > 0).slice(0, 200).map(l => l.slice(0, 200));
  }
  function aceAck(lines, id) { return lines.some(l => l.startsWith('<<!') && (l.includes(',' + String(id).padStart(2, '0') + ',ACK') || l.includes(',' + id + ',ACK'))); }
  function aceClock(lines) {
    const t = lines.join('\n');
    const d = /GDD:(\d\d)[/,](\d\d)[/,](\d\d)/.exec(t), h = /GTT:(\d\d)[:,](\d\d)[:,](\d\d)/.exec(t);
    if (!d || !h) return null;
    return Date.UTC(2000 + +d[1], +d[2] - 1, +d[3], +h[1], +h[2], +h[3]); // giờ địa phương thiết bị biểu diễn như UTC
  }
  const two = n => String(n).padStart(2, '0');
  function localParts(ms) { const t = new Date(ms + S.tzOff * 1000); return { y: t.getUTCFullYear() % 100, M: t.getUTCMonth() + 1, d: t.getUTCDate(), h: t.getUTCHours(), m: t.getUTCMinutes(), s: t.getUTCSeconds() }; }

  // ------------------------------------------------------------------ một chu kỳ đo (mốc)
  /** Lập danh sách giao dịch theo cổng tại mốc. Giao dịch: { kind, dev, send(Buffer|string), done(rx, ms) → kết quả }. */
  function startCycle(o, markMs) {
    if (S.cycle) { S.counters.overrun++; log(o, 'chu kỳ trước chưa xong – bỏ mốc ' + utcIso(markMs)); return; }
    const devs = (S.cfg && S.cfg.devices) || [];
    if (devs.length === 0) return;
    const byPort = {};
    for (const d of devs) (byPort[d.port] = byPort[d.port] || []).push(d);
    S.cycle = { mark: markMs, results: {}, order: devs.map(d => d.deviceId), ports: {} };
    for (const port of Object.keys(byPort)) {
      const list = byPort[port].slice().sort((a, b) => a.slaveId - b.slaveId);
      S.cycle.ports[port] = { list, i: 0, tx: null, pending: [] };
    }
  }

  function txFor(port, d, markMs) {
    // ACE: đồng bộ giờ mỗi ngày (khi đã biết múi giờ dự án) rồi MEA; Z-8AI: các khối FC03 theo cấu hình
    const steps = [];
    if (d.deviceType === 'ACE_ADL200A') {
      const key = d.deviceId, t = nowMs();
      const needClock = S.cfg.tzOffsetSeconds !== undefined && !(S.clockOk[key] > t - 86400e3) && !(S.clockTried[key] > t - 3600e3);
      const st = { dev: d, lines: [], clock: null, measureMs: 0, err: null, attempts: 0 };
      if (needClock) {
        S.clockTried[key] = t;
        steps.push({ kind: 'ace', text: aceCmd(d, 'GDD'), tmo: 10000, gap: 1000, on: r => { st.gdd = r.lines; } });
        steps.push({ kind: 'ace', text: aceCmd(d, 'GTT'), tmo: 10000, gap: 1000, on: (r, q) => {
          const dev = aceClock([...(st.gdd || []), ...r.lines]);
          if (dev === null) { st.clock = { state: 'READ_FAILED' }; return; }
          // giờ dự án lúc GỬI lệnh GTT (logger trả giờ lúc nhận lệnh) – không tính thời gian chờ im lặng (≈ ngưỡng 2 s)
          const local = serverNow() - r.ms + S.tzOff * 1000;
          const skew = Math.round((dev - local) / 100) / 10;
          st.clock = { state: 'OK', deviceTime: new Date(dev).toISOString().slice(0, 19), skewSeconds: skew };
          if (Math.abs(skew) <= 2) { S.clockOk[key] = nowMs(); return; }
          // lệch > 2 s: SDD, STT (giờ lúc gửi), SVE – thêm vào ĐẦU hàng các bước còn lại
          // RS-23: SDD và STT gửi riêng (mỗi lệnh chờ tới 10 s + 1 s im lặng) → SDD trước 0 h, STT sau 0 h thì logger thành «ngày cũ 00:00» (lùi 24 h)
          // → sau STT, ngày đã sang thì gửi lại SDD với ngày mới trước SVE.
          const sdd = { kind: 'ace', text: () => { const p = localParts(serverNow()); st.sddDay = p.y + '-' + p.M + '-' + p.d; return aceCmd(d, 'SDD:' + two(p.y) + ',' + two(p.M) + ',' + two(p.d)); },
            tmo: 10000, gap: 1000, on: r2 => { st.ackDate = aceAck(r2.lines, d.slaveId); } };
          q.unshift(
            sdd,
            { kind: 'ace', text: () => { const p = localParts(serverNow()); st.sttDay = p.y + '-' + p.M + '-' + p.d; st.newTime = two(p.h) + ':' + two(p.m) + ':' + two(p.s); return aceCmd(d, 'STT:' + two(p.h) + ',' + two(p.m) + ',' + two(p.s)); },
              tmo: 10000, gap: 1000, on: (r2, q2) => { st.ackTime = aceAck(r2.lines, d.slaveId); if (st.sttDay !== st.sddDay) q2.unshift(sdd); } },
            { kind: 'ace', text: aceCmd(d, 'SVE'), tmo: 10000, gap: 1000, on: r2 => {
              const save = aceAck(r2.lines, d.slaveId);
              st.clock = Object.assign(st.clock, { state: st.ackDate && st.ackTime ? 'SET' : 'SET_NO_ACK', newTime: st.newTime, ackDate: !!st.ackDate, ackTime: !!st.ackTime, ackSave: save });
              S.counters.clockSet++;
              if (st.ackDate && st.ackTime) S.clockOk[key] = nowMs();
            } });
        } });
      }
      const mea = {
        kind: 'ace', text: aceCmd(d, d.command || 'MEA'), tmo: S.cfg.aceMeasureTimeoutMs || 120000, gap: S.cfg.aceGapMs || 3000,
        on: (r, q) => {
          st.attempts++; st.lines = r.lines; st.measureMs = r.ms;
          const ok = r.lines.some(l => /,MES:/.test(l)) && !r.lines.some(l => /,NAK:/.test(l));
          // hỏi lại 1 lần nếu chưa có số và còn thời gian trong chu kỳ
          if (!ok && st.attempts === 1 && nowMs() + (S.cfg.aceMeasureTimeoutMs || 120000) < markMs + (S.cfg.pollSeconds || 300) * 1000 - 10000) { q.unshift(mea); return; }
          st.err = r.lines.length === 0 ? 'TIMEOUT' : (r.lines.some(l => /,NAK:/.test(l)) ? 'NAK' : (ok ? null : 'NO_MES_LINE'));
          if (st.err) S.counters.aceErr++;
          const res = { deviceId: d.deviceId, deviceType: 'ACE_ADL200A', port: d.port, slaveId: d.slaveId,
            communication: { status: st.err ? 'ERROR' : 'GOOD', errorCode: st.err }, measureMs: st.measureMs, lines: st.lines, channels: [] };
          if (st.clock) res.clock = st.clock;
          S.cycle.results[d.deviceId] = res;
        },
      };
      steps.push(mea);
      return steps;
    }
    // Seneca Z-8AI
    const z = { dev: d, blocks: {}, err: null };
    const retries = S.cfg.modbusRetry === undefined ? 2 : S.cfg.modbusRetry;
    for (const b of (d.blocks || [])) {
      const chunk = b.chunk || b.count;
      for (let done = 0; done < b.count; done += chunk) {
        const n = Math.min(chunk, b.count - done), off = b.offset + done;
        let tries = 0;
        const step = {
          kind: 'modbus', bytes: fc03(d.slaveId, off, n), want: 5 + 2 * n, tmo: S.cfg.modbusTimeoutMs || 1000,
          on: (r, q) => {
            if (z.err) return;
            const p = parseFc03(r.buf, d.slaveId, n);
            if (p.err) { if (tries++ < retries && !p.err.startsWith('MODBUS_EXCEPTION')) { q.unshift(step); return; } z.err = p.err; while (q.length && q[0].kind !== 'end') q.shift(); return; }
            (z.blocks[b.name] = z.blocks[b.name] || []).push(...p.values);
          },
        };
        steps.push(step);
      }
    }
    steps.push({ kind: 'end', on: () => {
      const dev = { deviceId: d.deviceId, deviceType: 'SENECA_Z8AI', slaveId: d.slaveId, channels: [] };
      const ch = z.blocks.channels, sc = z.blocks.scale;
      if (z.err || !ch || !sc || ch.length < 8 || sc.length < 48) {
        S.counters.modbusErr++;
        const code = z.err || 'MODBUS_INCOMPLETE';
        dev.communication = { status: 'ERROR', errorCode: code };
        const q = code === 'MODBUS_TIMEOUT' ? 'TIMEOUT' : 'COMM_ERROR';
        for (let c = 1; c <= 8; c++) dev.channels.push({ channel: c, register: 40002 + c, raw: null, quality: q });
      } else {
        dev.communication = { status: 'GOOD', errorCode: null };
        dev.status = (z.blocks.status || [0])[0]; dev.errors = (z.blocks.errors || [0])[0];
        const devErr = (dev.status & 0xE000) !== 0 || dev.errors !== 0;
        for (let c = 1; c <= 8; c++) {
          const n = signed(ch[c - 1]), base = 6 * (c - 1);
          dev.channels.push({ channel: c, register: 40002 + c, raw: n, quality: devErr ? 'DEVICE_ERROR' : (Math.abs(n) > 32000 ? 'OUT_OF_RANGE' : 'GOOD'),
            scale: { ess: signed(sc[base]), ees: signed(sc[base + 1]), nss: signed(sc[base + 2]), nes: signed(sc[base + 3]), flags: sc[base + 5] } });
        }
      }
      S.cycle.results[d.deviceId] = dev;
    } });
    return steps;
  }

  /** Tiến hành giao dịch trên mỗi cổng (gọi ở mỗi tick và mỗi lần có byte về). */
  function stepCycle(o) {
    const C = S.cycle; if (!C) return;
    let busy = false;
    for (const port of Object.keys(C.ports)) {
      const P = C.ports[port];
      for (let guard = 0; guard < 50; guard++) {
        if (P.tx) {
          const t = nowMs(), tx = P.tx;
          let complete;
          if (tx.kind === 'modbus') complete = tx.buf.length >= tx.want || (tx.buf.length >= 5 && tx.buf[1] === 0x83) || t - tx.start >= tx.tmo;
          else complete = (tx.last && t - tx.last >= tx.gap) || tx.text.indexOf(',NAK:') >= 0 || t - tx.start >= tx.tmo || tx.text.length > 16000;
          if (!complete) { busy = true; break; }
          P.tx = null;
          tx.on({ buf: tx.buf, lines: aceLines(tx.text), ms: t - tx.start }, P.pending);
          continue;
        }
        if (P.pending.length === 0) {
          if (P.i >= P.list.length) break;
          P.pending = txFor(port, P.list[P.i++], C.mark);
          continue;
        }
        const s = P.pending.shift();
        if (s.kind === 'end') { s.on({}, P.pending); continue; }
        const tx = { kind: s.kind, on: s.on, tmo: s.tmo, gap: s.gap, want: s.want, start: nowMs(), last: 0, buf: Buffer.alloc(0), text: '' };
        P.tx = tx;
        const payload = s.kind === 'modbus' ? s.bytes : Buffer.from(typeof s.text === 'function' ? s.text() : s.text, 'latin1');
        o[port === 'COM2' ? 1 : 0].push({ payload, port });
        busy = true; break;
      }
    }
    if (busy) return;
    const devices = C.order.map(id => C.results[id]).filter(Boolean);
    S.cycle = null;
    if (devices.length > 0) enqueue(o, C.mark, devices);
  }

  function rx(o, port, payload) {
    const C = S.cycle; if (!C || !C.ports[port] || !C.ports[port].tx) return; // byte không theo lệnh → bỏ (không đưa vào số liệu)
    const tx = C.ports[port].tx;
    // C2 (cần xác nhận trên M300 thật): "serial receive" ghi đầu ra là string → giữ nguyên byte bằng latin1 khi không phải Buffer
    const b = Buffer.isBuffer(payload) ? payload : payload instanceof Uint8Array ? Buffer.from(payload) : Buffer.from(String(payload), 'latin1');
    tx.buf = Buffer.concat([tx.buf, b]); tx.text += b.toString('latin1'); tx.last = nowMs();
    stepCycle(o);
  }

  // ------------------------------------------------------------------ hàng đợi & gửi
  function enqueue(o, markMs, devices) {
    S.seq++;
    S.queue.push({
      schemaVersion: '1.0', messageType: 'telemetry', projectId: S.cfg.projectId, stationId: S.cfg.stationId, gatewayId: S.cfg.gatewayId,
      gatewayModel: 'USR-M300', bootId: S.bootId, sequence: S.seq, messageId: S.cfg.gatewayId + '-' + S.bootId + '-' + S.seq,
      timestamp: utcIso(markMs), transportProtocol: 'HTTPS', devices,
    });
    const max = S.cfg.queueMax || 5000;
    while (S.queue.length > max) { S.queue.shift(); S.counters.dropped++; }
    S.dirty = true;
  }

  function send(o) {
    if (S.inflight || S.queue.length === 0 || !S.cfg || nowMs() < S.nextSend) return;
    const m = S.queue[0];
    S.inflight = { kind: 'telemetry', id: m.messageId, at: nowMs() };
    o[2].push({ topic: 'http', method: 'POST', url: S.cfg.https.telemetryUrl, headers: hdr({ 'Content-Type': 'application/json' }), payload: JSON.stringify(m), aito: S.inflight });
  }

  function onHttp(o, msg) {
    const a = msg.aito || {}, code = msg.statusCode || 0;
    if (a.kind === 'config') {
      S.cfgPending = false;
      let body = msg.payload;
      if (typeof body === 'string') { try { body = JSON.parse(body); } catch (e) { body = null; } }
      if (code === 200 && body && body.gatewayId === S.gatewayId) applyConfig(o, body);
      else log(o, 'chưa tải được cấu hình (HTTP ' + code + ')');
      return;
    }
    if (a.kind === 'heartbeat') return;
    if (a.kind !== 'telemetry' || !S.inflight || S.inflight.id !== a.id) return;
    S.inflight = null;
    if (code === 200 || code === 202) { S.queue.shift(); S.counters.sent++; S.backoff = 0; S.dirty = true; send(o); return; }
    if (code === 400 || code === 413 || code === 422) { S.queue.shift(); S.counters.dropped++; S.dirty = true; log(o, 'máy chủ từ chối bản tin ' + a.id + ' (HTTP ' + code + ') – bỏ'); return; }
    S.counters.httpErr++; // 0 (mất mạng), 401, 403, 5xx → giữ, thử lại sau
    S.backoff = Math.min(S.backoff ? S.backoff * 2 : 5000, 60000);
    S.nextSend = nowMs() + S.backoff;
  }

  function applyConfig(o, cfg) {
    if (typeof cfg.serverEpoch === 'number') { const off = cfg.serverEpoch * 1000 - nowMs(); S.clockOff = Math.abs(off) >= 2000 ? off : 0; }
    if (typeof cfg.tzOffsetSeconds === 'number') S.tzOff = cfg.tzOffsetSeconds;
    if (cfg.mqtt) delete cfg.mqtt.password; // gateway dùng HTTPS – không giữ mật khẩu MQTT
    const changed = cfg.configVersion !== S.cfgVersion;
    S.cfg = cfg; S.cfgVersion = cfg.configVersion;
    if (changed) log(o, 'cấu hình v' + cfg.configVersion + ': ' + (cfg.devices || []).length + ' thiết bị, chu kỳ ' + cfg.pollSeconds + ' s');
  }

  function heartbeat(o) {
    if (!S.cfg) return;
    o[2].push({ topic: 'http', method: 'POST', url: S.cfg.https.heartbeatUrl, headers: hdr({ 'Content-Type': 'application/json' }), aito: { kind: 'heartbeat' },
      payload: JSON.stringify({ messageType: 'heartbeat', gatewayId: S.gatewayId, gatewayModel: 'USR-M300', bootId: S.bootId, sequence: S.seq, timestamp: utcIso(serverNow()),
        configVersion: S.cfgVersion, clockOffsetSeconds: Math.round(S.clockOff / 1000), queueLength: S.queue.length, counters: S.counters }) });
  }

  // ------------------------------------------------------------------ vào
  function handle(msg) {
    const o = out();
    const t = nowMs();
    switch (msg.topic) {
      case 'boot':
        if (msg.gatewayId) S.gatewayId = String(msg.gatewayId).trim();
        if (msg.server) S.server = String(msg.server).trim().replace(/\/+$/, '');
        if (msg.token) S.token = String(msg.token).trim();
        break;
      case 'restore':
        try {
          const q = JSON.parse(typeof msg.payload === 'string' ? msg.payload : Buffer.from(msg.payload).toString('utf8'));
          if (Array.isArray(q.queue)) { S.queue = q.queue.concat(S.queue); log(o, 'khôi phục ' + q.queue.length + ' bản tin chưa gửi'); }
        } catch (e) { /* chưa có tệp / tệp hỏng → bắt đầu hàng đợi rỗng */ }
        break;
      case 'rx': rx(o, msg.port || 'COM1', msg.payload); return o;
      case 'http': onHttp(o, msg); return o;
      case 'httperr': onHttp(o, Object.assign({}, msg, { statusCode: 0 })); return o;
      default: break; // tick
    }
    // cấu hình: chưa có → thử mỗi 10 s; có rồi → theo configCheckSeconds
    const every = S.cfg ? (S.cfg.configCheckSeconds || 60) * 1000 : 10000;
    if (S.gatewayId && S.server && !S.cfgPending && t - S.lastCfgAt >= every) {
      S.lastCfgAt = t; S.cfgPending = true;
      o[2].push({ topic: 'http', method: 'GET', url: S.server + '/api/v1/gateway-ingestion/config?gatewayId=' + encodeURIComponent(S.gatewayId), headers: hdr(), aito: { kind: 'config' } });
    }
    if (S.cfgPending && t - S.lastCfgAt > 60000) S.cfgPending = false; // không có phản hồi → cho thử lại
    if (S.inflight && t - S.inflight.at > 60000) { S.inflight = null; S.nextSend = t + 5000; }
    if (!S.cfg) return o;
    // đo đúng mốc tròn theo giờ dự án; lần đầu chờ tới mốc kế tiếp
    const per = (S.cfg.pollSeconds || 300) * 1000;
    const local = serverNow() + S.tzOff * 1000;
    const slot = Math.floor(local / per);
    if (S.lastSlot !== slot) {
      if (S.lastSlot !== null) startCycle(o, slot * per - S.tzOff * 1000);
      S.lastSlot = slot;
    }
    stepCycle(o);
    send(o);
    if (t - S.lastHb >= (S.cfg.heartbeatSeconds || 300) * 1000) { S.lastHb = t; heartbeat(o); }
    if (S.dirty && t - S.lastSave >= 5000) { S.dirty = false; S.lastSave = t; o[3].push({ payload: JSON.stringify({ savedAt: utcIso(serverNow()), queue: S.queue }) }); }
    return o;
  }

  return { handle, state: S, crc16, fc03, parseFc03 };
}

function stamp(ms) { return new Date(ms).toISOString().replace(/[-:]/g, '').slice(0, 15); }

if (typeof module !== 'undefined') module.exports = { createEngine };
