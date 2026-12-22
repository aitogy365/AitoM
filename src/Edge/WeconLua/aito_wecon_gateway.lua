--[[
AitoGSM – WECON V-BOX H-AG gateway script (R03, 24/11/2026)
Đọc SENECA Z-8AI qua RS485/Modbus RTU → gửi bản tin chung (schema 1.0) lên AitoGSM bằng 4 đường:
  P1 Ethernet+MQTT/TLS · P2 4G+MQTT/TLS · P3 Ethernet+HTTPS · P4 4G+HTTPS   (thứ tự/bật-tắt do WEBSITE điều khiển)

Chỉ dùng hàm có trong tài liệu WECON Lua Functions (cập nhật 18/08/2026): serial, mqtt, https, json, os.date/os.time.
KHÔNG dùng io/file (firmware không hỗ trợ) → hàng đợi CHỈ trong RAM: mất mạng còn điện thì gửi bù theo thứ tự; mất điện thì mất phần chưa gửi (đã chấp nhận).
Công thức cảm biến KHÔNG ở đây (FR-012): gateway gửi số chuẩn hóa N + thang đo từng kênh; website đổi ra mA/V và tính kỹ thuật.

CÀI ĐẶT (V-NET):
  1. Tạo "Timing script" chu kỳ 1 giây, dán toàn bộ file này. Hàm được gọi mỗi lượt: aito.main()
  2. KHÔNG khai COM2 trong cửa sổ "Communication configuration" (tài liệu: cổng đã khai ở đó thì script không mở được).
  3. Điền mã gateway vào BOOT bên dưới (mã đặt khi Thêm gateway ở website: Cài đặt › Thiết lập › Gateway WECON).
     QĐ 25/11: KHÔNG còn mã kết nối – gateway nhận diện bằng mã gateway; mật khẩu MQTT website tự sinh, gửi kèm cấu hình HTTPS (chỉ giữ trong RAM).
  Mọi thông số còn lại (thiết bị, slave, baud, chu kỳ đo/gửi, đường truyền, MQTT/HTTPS) TẢI TỪ WEBSITE.

CẦN XÁC NHẬN TRÊN THIẾT BỊ THẬT (CAN_XAC_NHAN – tài liệu chưa nêu rõ):
  C1 ĐÃ XÁC NHẬN 26/11: serial.open mode là số 485 (232/485/422), không phải chuỗi.
  C2 serial:read trả về chuỗi byte (tài liệu ghi "true").
  C3 MQTT ssl:// có tin cậy chứng chỉ Let's Encrypt mặc định không (bảng cart chưa có mô tả).
  C4 https.request không chọn được giao diện → P3/P4 đi theo tuyến mặc định của thiết bị; kiểm bằng bật/tắt Ethernet/4G (T07/T08).
  C5 os.date("!…") trả giờ UTC đúng (V-BOX đồng bộ giờ qua V-NET).

ACE ADL-200A (25/11 – phương án B, chủ dự án duyệt mở rộng bản tin):
  Mỗi mốc chu kỳ gửi ">>?1,{ID},MEA;" + CR; gom NGUYÊN VĂN các dòng "<<!01,ID,MES:…;" gửi lên máy chủ (máy chủ phân tích, quy đổi).
  Không chặn: mỗi lượt 1 giây chỉ đọc phần đã về; trên MỘT cổng hỏi lần lượt từng logger, các cổng chạy song song.
  Xong một logger khi im lặng aceGapMs sau dữ liệu cuối, hoặc hết aceMeasureTimeoutMs (cả hai chỉnh trên website – chủ dự án tự thử).
  Chỉ lệnh đo MEA – KHÔNG gửi lệnh ghi (RST/FMT/STT/SAT/SCC/SVE…). Đồng hồ Lua chỉ có giây (os.time) → measureMs sai số ±1 s.
  C7 cần xác nhận trên thiết bị thật: serial:read khi chưa có dữ liệu trả về rỗng/nil (không chặn lâu hơn tham số timeout).
]]

aito = aito or {}
local json = require("json")
local https = require("https")
local hasLtn12, ltn12 = pcall(require, "ltn12")

-- ===================================================================== BOOT (điền tại hiện trường)
local BOOT = {
  gatewayId = "VBOX001",                                                        -- mã gateway trên website (duy nhất)
  gatewayToken = "",                                                            -- RS-04: token gateway (website › Kết nối › gateway › Cấu hình: ingestToken)
  configUrl = "https://monitoring.aitogy.vn/api/v1/gateway-ingestion/config",
}

--- RS-04: máy chủ chỉ nhận yêu cầu kèm token riêng của gateway – header Authorization; dạng đơn giản không đặt được header → tham số ?token=
local function withToken(url)
  return url .. (string.find(url, "?", 1, true) and "&" or "?") .. "token=" .. BOOT.gatewayToken
end
--- POST JSON qua HTTPS. Thử trên H-AG thật 26/11: https.request(url, body) gửi GET KHÔNG kèm thân (nhật ký máy chủ: "GET … LuaSocket 3.0-rc1")
--- → dùng dạng bảng LuaSocket (method/source/sink + Content-Type) khi có ltn12; trả (thân phản hồi, mã HTTP).
local function httpsPost(url, body)
  if hasLtn12 and ltn12 then
    local out = {}
    local _, code = https.request({ url = url, method = "POST", source = ltn12.source.string(body), sink = ltn12.sink.table(out),
      headers = { ["Content-Type"] = "application/json", ["Content-Length"] = tostring(#body), ["Authorization"] = "Bearer " .. BOOT.gatewayToken } })
    return table.concat(out), code
  end
  return https.request(withToken(url), body)
end

-- ===================================================================== trạng thái (giữ qua các lượt gọi)
local S = aito.state or {
  cfg = nil, cfgVersion = 0, bootId = os.date("!%Y%m%dT%H%M%SZ"), seq = 0,
  clockOff = 0, tzOff = 0, lastSlot = -1,                                                  -- QĐ 25/11: hiệu chỉnh giờ theo máy chủ, đo đúng mốc
  queue = {}, lastPoll = 0, lastPublish = 0, lastHeartbeat = 0, lastCfg = 0, snapshot = nil,
  mqtt = {}, profileFail = {}, activeProfile = nil, preferredSince = nil, counters = { sent = 0, failed = 0, modbusErr = 0 },
  ports = {},
}
aito.state = S

local function now() return os.time() end
local function utc() return os.date("!%Y-%m-%dT%H:%M:%SZ", os.time() + S.clockOff) end   -- giờ đã hiệu chỉnh theo máy chủ (NTP)
local function log(...) print("[AITO] " .. table.concat({ ... }, " ")) end

-- ===================================================================== Modbus RTU (tự dựng khung: không có API Modbus master)
local function crc16(s)
  local crc = 0xFFFF
  for i = 1, #s do
    crc = crc ~ s:byte(i)
    for _ = 1, 8 do
      if (crc & 1) ~= 0 then crc = (crc >> 1) ~ 0xA001 else crc = crc >> 1 end
    end
  end
  return string.char(crc & 0xFF, (crc >> 8) & 0xFF)   -- byte thấp trước
end

local function openPort(d)
  local key = d.port .. "|" .. d.baudRate .. "|" .. d.parity .. "|" .. d.stopBits
  if S.ports[key] then return S.ports[key] end
  -- C1 (xác nhận trên H-AG thật 26/11): mode là SỐ 232/485/422 (tài liệu WECON: ví dụ mode = 422); "RS485" (chuỗi) → lỗi "number expected".
  -- pcall: lỗi mở cổng chỉ ghi log, không làm dừng cả script.
  local ok, p, err = pcall(serial.open, { name = d.port, mode = 485, baud_rate = d.baudRate, stop_bit = d.stopBits, data_len = 8,
                               check_bit = d.parity, wait_timeout = S.cfg.modbusTimeoutMs or 500, recv_timeout = 50 })
  if not ok then log("serial.open lỗi", d.port, tostring(p)); return nil end
  if not p then log("serial.open", d.port, tostring(err)); return nil end
  S.ports[key] = p
  return p
end

local function closePort(d)
  local key = d.port .. "|" .. d.baudRate .. "|" .. d.parity .. "|" .. d.stopBits
  local p = S.ports[key]
  if p then pcall(function() p:close() end); S.ports[key] = nil end
end

--- Đọc khối Holding Register (FC03). Trả bảng giá trị 16-bit (0..65535) hoặc nil, mã lỗi.
local function readHolding(port, slave, offset, count)
  local req = string.char(slave, 0x03, (offset >> 8) & 0xFF, offset & 0xFF, (count >> 8) & 0xFF, count & 0xFF)
  req = req .. crc16(req)
  port:flush(2)
  local wok, werr = port:write(req)
  local want = 5 + 2 * count
  local resp, tries, lastType = "", 0, "nil"
  while #resp < want and tries < 10 do
    local chunk, rerr = port:read(want - #resp, S.cfg.modbusTimeoutMs or 500)    -- C2
    lastType = type(chunk) .. (rerr and ("/" .. tostring(rerr)) or "")
    if type(chunk) == "string" and #chunk > 0 then resp = resp .. chunk else tries = tries + 1 end
  end
  if #resp >= 5 and resp:byte(2) == 0x83 then return nil, "MODBUS_EXCEPTION_" .. resp:byte(3) end
  if #resp < want then
    -- chẩn đoán C2 (thử H-AG thật 26/11): kết quả ghi, kiểu trả về của read, số byte đã nhận
    log("modbus hết giờ: slave", slave, "offset", offset, "write=" .. tostring(wok) .. (werr and ("/" .. tostring(werr)) or ""), "read=" .. lastType, "bytes=" .. #resp)
    return nil, "MODBUS_TIMEOUT"
  end
  if resp:byte(1) ~= slave or resp:byte(2) ~= 0x03 or resp:byte(3) ~= 2 * count then return nil, "MODBUS_FRAME" end
  if crc16(resp:sub(1, want - 2)) ~= resp:sub(want - 1, want) then return nil, "MODBUS_CRC" end
  local out = {}
  for i = 0, count - 1 do out[#out + 1] = resp:byte(4 + 2 * i) * 256 + resp:byte(5 + 2 * i) end
  return out
end

local function signed(v) if v >= 0x8000 then return v - 0x10000 end return v end

--- Một lượt đọc mọi thiết bị: status + 8 kênh + thang đo + errors (block read). Lỗi → raw=nil + quality, KHÔNG thay bằng 0.
local ACE = "ACE_ADL200A"

local function poll()
  local devices, ts = {}, utc()
  for _, d in ipairs(S.cfg.devices or {}) do
    if d.deviceType == ACE then goto continue end          -- ACE đọc theo kiểu không chặn (aceStart/aceStep)
    local port = openPort(d)
    local blocks, errCode = {}, nil
    if not port then errCode = "PORT_OPEN_FAILED" else
      for _, b in ipairs(d.blocks) do
        -- Thử Z-8AI thật 26/11: đọc 48 thanh ghi thang đo (40014–40061) trong MỘT lệnh → Z-8AI trả lỗi 02 (địa chỉ không hợp lệ).
        -- Máy thu thập đọc theo từng kênh 6 thanh ghi và chạy ổn → đọc khối theo từng phần (b.chunk; mặc định "scale" = 6), ghép lại.
        local chunk = b.chunk or (b.name == "scale" and 6) or b.count
        local vals, err = {}, nil
        local done = 0
        while done < b.count do
          local n = math.min(chunk, b.count - done)
          local part
          for _ = 0, (S.cfg.modbusRetry or 2) do
            part, err = readHolding(port, d.slaveId, b.offset + done, n)
            if part then break end
          end
          if not part then vals = nil; break end
          for _, v in ipairs(part) do vals[#vals + 1] = v end
          done = done + n
        end
        if not vals then errCode = err; break end
        blocks[b.name] = vals
      end
    end
    -- Thử H-AG thật 26/11: đối tượng cổng chỉ dùng được ở lượt mở đầu tiên (các lượt sau write=true nhưng không ra tín hiệu)
    -- → đóng cổng sau mỗi lần đọc, lần sau mở lại.
    closePort(d)
    local dev = { deviceId = d.deviceId, deviceType = d.deviceType, slaveId = d.slaveId, channels = {} }
    if errCode then
      S.counters.modbusErr = S.counters.modbusErr + 1
      dev.communication = { status = "ERROR", errorCode = errCode }
      local q = (errCode == "MODBUS_TIMEOUT") and "TIMEOUT" or "COMM_ERROR"
      for ch = 1, 8 do dev.channels[ch] = { channel = ch, register = 40002 + ch, raw = json.null, quality = q } end
    else
      dev.communication = { status = "GOOD", errorCode = json.null }
      dev.status = blocks.status[1]; dev.errors = blocks.errors[1]
      local devErr = (dev.status & 0xE000) ~= 0 or dev.errors ~= 0
      for ch = 1, 8 do
        local base = 6 * (ch - 1)
        local sc = blocks.scale
        local n = signed(blocks.channels[ch])
        local q = "GOOD"
        if devErr then q = "DEVICE_ERROR" elseif math.abs(n) > 32000 then q = "OUT_OF_RANGE" end
        dev.channels[ch] = { channel = ch, register = 40002 + ch, raw = n, quality = q,
          scale = { ess = signed(sc[base + 1]), ees = signed(sc[base + 2]), nss = signed(sc[base + 3]), nes = signed(sc[base + 4]), flags = sc[base + 6] } }
      end
    end
    devices[#devices + 1] = dev
    ::continue::
  end
  -- chỉ có ACE (không có Z-8AI) → không tạo bản tin rỗng theo chu kỳ gửi
  if #devices == 0 then S.snapshot = nil else S.snapshot = { timestamp = ts, devices = devices } end
end

-- ===================================================================== bản tin & hàng đợi
local function envelope(profile, snap)
  snap = snap or S.snapshot
  S.seq = S.seq + 1
  return {
    schemaVersion = "1.0", messageType = "telemetry", projectId = S.cfg.projectId, stationId = S.cfg.stationId, gatewayId = S.cfg.gatewayId,
    gatewayModel = "WECON-H-AG", bootId = S.bootId, sequence = S.seq, messageId = S.cfg.gatewayId .. "-" .. S.bootId .. "-" .. S.seq,
    timestamp = snap.timestamp, networkType = profile.network, transportProtocol = profile.protocol, devices = snap.devices,
  }
end

local function push(m)
  table.insert(S.queue, m)
  local max = S.cfg.queueMax or 500
  while #S.queue > max do table.remove(S.queue, 1); S.counters.failed = S.counters.failed + 1 end
end

local function enqueue()
  if not S.snapshot then return end
  local m = envelope({ network = "ETHERNET", protocol = "MQTT" })   -- network/protocol ghi lại theo đường thực gửi
  table.insert(S.queue, m)
  local max = S.cfg.queueMax or 500
  while #S.queue > max do table.remove(S.queue, 1); S.counters.failed = S.counters.failed + 1 end  -- tràn RAM: bỏ cũ nhất (server ghi MISSING_SEQUENCE)
end

-- ===================================================================== ACE ADL-200A (lệnh ASCII MEA, không chặn)
--- Bắt đầu một chu kỳ đo ACE tại mốc: nhóm logger theo cổng (một cổng hỏi lần lượt, các cổng song song).
local function aceStart(ts)
  if S.ace then S.counters.aceOverrun = (S.counters.aceOverrun or 0) + 1; log("ACE: chu kỳ trước chưa xong – bỏ mốc", ts); return end
  local ports, n = {}, 0
  for _, d in ipairs(S.cfg.devices or {}) do
    if d.deviceType == ACE then
      ports[d.port] = ports[d.port] or { list = {}, i = 1 }
      table.insert(ports[d.port].list, d); n = n + 1
    end
  end
  if n > 0 then S.ace = { ts = ts, ports = ports, results = {} } end
end

local function aceLines(buf)
  local lines = {}
  for raw in buf:gmatch("[^\r\n]+") do
    local l = raw:match("^%s*(.-)%s*$")
    if #l > 0 and #lines < 200 then lines[#lines + 1] = l:sub(1, 200) end
  end
  return lines
end

--- Mỗi lượt 1 s: đọc phần đã về của logger đang hỏi trên từng cổng; xong logger thì hỏi logger kế tiếp; xong mọi cổng → một bản tin.
local function aceStep()
  local A = S.ace
  if not A then return end
  local tmo = (S.cfg.aceMeasureTimeoutMs or 120000) / 1000
  local gap = (S.cfg.aceGapMs or 3000) / 1000
  local busy = false
  for _, job in pairs(A.ports) do
    while job.i <= #job.list do
      local d, c = job.list[job.i], job.cur
      if not c then
        c = { started = now(), buf = "" }
        local port = openPort(d)
        if not port then c.err = "PORT_OPEN_FAILED" else
          port:flush(2)
          if not port:write(">>?" .. (d.controllerId or 1) .. "," .. d.slaveId .. "," .. (d.command or "MEA") .. ";\r") then c.err = "WRITE_FAILED" end
          c.port = port
        end
        job.cur = c
      end
      if not c.err then
        for _ = 1, 20 do                                                          -- C7
          local chunk = c.port:read(256, 20)
          if type(chunk) ~= "string" or #chunk == 0 then break end
          c.buf = c.buf .. chunk; c.last = now()
          if #c.buf > 16000 then break end
        end
      end
      local t = now()
      if not (c.err or (c.last and t - c.last >= gap) or t - c.started >= tmo or #c.buf > 16000) then busy = true; break end
      local lines = aceLines(c.buf)
      local code = c.err or (#lines == 0 and "TIMEOUT" or nil)
      if code then S.counters.aceErr = (S.counters.aceErr or 0) + 1 end
      A.results[d.deviceId] = { deviceId = d.deviceId, deviceType = ACE, port = d.port, slaveId = d.slaveId,
        communication = { status = code and "ERROR" or "GOOD", errorCode = code or json.null },
        measureMs = (t - c.started) * 1000, lines = lines, channels = {} }
      job.cur = nil; job.i = job.i + 1
    end
  end
  if busy then return end
  local devices = {}
  for _, d in ipairs(S.cfg.devices or {}) do if A.results[d.deviceId] then devices[#devices + 1] = A.results[d.deviceId] end end
  S.ace = nil
  push(envelope({ network = "ETHERNET", protocol = "MQTT" }, { timestamp = A.ts, devices = devices }))
end

-- ===================================================================== đường truyền
local NETWAY = { ETHERNET = 0, ["4G"] = 2 }

local function mqttClient(profile)
  local c = S.mqtt[profile.id]
  if c and c:isconnected() then return c end
  if c then pcall(function() c:close() end) end
  local m = S.cfg.mqtt
  c = mqtt.create(m.serverUrl, m.clientId .. "-" .. profile.id, 1)                         -- C3: ssl://
  if not c then return nil end
  c:on("message", function(topic, msg)
    if topic == m.configTopic then
      local ok, cfg = pcall(json.decode, msg)
      if ok and type(cfg) == "table" and (cfg.configVersion or 0) ~= S.cfgVersion then S.cfg = cfg; S.cfgVersion = cfg.configVersion; S.ports = {}; log("cấu hình mới", S.cfgVersion) end
    end
  end)
  c:on("offline", function(cause) log("MQTT", profile.id, "mất kết nối", tostring(cause)) end)
  if not S.mqttPass then return nil end                                                   -- chưa tải cấu hình HTTPS lần nào → chưa có mật khẩu
  local ok, err = c:connect({ username = m.username, password = S.mqttPass, netway = NETWAY[profile.network] or 0, keepalive = 60, cleansession = 1 })
  if not ok then log("MQTT connect", profile.id, tostring(err)); return nil end
  c:subscribe(m.configTopic, 1)
  S.mqtt[profile.id] = c
  return c
end

local function sendVia(profile, msg)
  msg.networkType = profile.network; msg.transportProtocol = profile.protocol
  if profile.protocol == "MQTT" then
    local c = mqttClient(profile)
    if not c then return false, "UNAVAILABLE" end
    local ok = c:publish(S.cfg.mqtt.telemetryTopic, json.encode(msg), 1, 0, 5000)
    return ok == true, ok and nil or "PUBLISH_FAILED"
  else
    -- C4: không chọn được giao diện; máy chủ nhận diện theo msg.gatewayId (không còn mã kết nối)
    local _, code = httpsPost(S.cfg.https.telemetryUrl, json.encode(msg))
    if code == 200 or code == 202 then return true end
    if code == 400 or code == 401 or code == 403 then return false, "NON_RETRYABLE_" .. tostring(code) end
    return false, "HTTP_" .. tostring(code)
  end
end

local function profilesByPriority()
  local list = {}
  for _, p in ipairs(S.cfg.profiles or {}) do if p.enabled then list[#list + 1] = p end end
  table.sort(list, function(a, b) return a.priority < b.priority end)
  return list
end

--- Gửi đầu hàng đợi theo ưu tiên; quay về đường ưu tiên cao hơn chỉ sau khi ổn định ≥ recoveryHoldSeconds (chống dao động).
local function flush()
  local profiles = profilesByPriority()
  local budget = 20
  while #S.queue > 0 and budget > 0 do
    budget = budget - 1
    local msg, sent = S.queue[1], false
    for i, p in ipairs(profiles) do
      local fail = S.profileFail[p.id]
      local preferred = S.activeProfile == nil or i <= S.activeProfile
      local cooling = fail and fail.until_ and now() < fail.until_
      if not cooling and (preferred or (S.preferredSince and now() - S.preferredSince >= (S.cfg.recoveryHoldSeconds or 300))) then
        for attempt = 1, (S.cfg.retryCount or 3) do
          local ok, err = sendVia(p, msg)
          if ok then sent = true; break end
          if err and err:find("NON_RETRYABLE") then break end
        end
        if sent then
          if S.activeProfile ~= i then log("đường truyền", p.id); S.activeProfile = i; S.preferredSince = now() end
          S.profileFail[p.id] = nil
          break
        else
          local f = S.profileFail[p.id] or { n = 0 }
          f.n = f.n + 1
          local back = S.cfg.backoffSeconds or { 2, 5, 10 }
          f.until_ = now() + back[math.min(f.n, #back)]
          S.profileFail[p.id] = f
        end
      end
    end
    if not sent then S.counters.failed = S.counters.failed + 1; return end   -- giữ nguyên messageId/timestamp, thử lại lượt sau
    table.remove(S.queue, 1); S.counters.sent = S.counters.sent + 1
  end
end

local function heartbeat()
  local hb = { messageType = "heartbeat", gatewayId = S.cfg.gatewayId, bootId = S.bootId, sequence = S.seq, timestamp = utc(), configVersion = S.cfgVersion, clockOffsetSeconds = S.clockOff,
               queueLength = #S.queue, activeProfile = S.activeProfile, counters = S.counters, networkType = "UNKNOWN" }
  for _, p in ipairs(profilesByPriority()) do
    if p.protocol == "MQTT" then
      local c = mqttClient(p)
      if c and c:publish(S.cfg.mqtt.heartbeatTopic, json.encode(hb), 1, 0, 5000) then return end
    else
      local _, code = httpsPost(S.cfg.https.heartbeatUrl, json.encode(hb))
      if code == 200 then return end
    end
  end
end

local function loadConfig()
  -- GET ?gatewayId= (máy chủ hỗ trợ sẵn) – https.request(url) dạng đơn giản trả (thân, mã HTTP); không phụ thuộc cách gửi thân POST (C6)
  local body, code = https.request(withToken(BOOT.configUrl .. "?gatewayId=" .. BOOT.gatewayId))
  if code == 200 and type(body) == "string" then
    local ok, cfg = pcall(json.decode, body)
    if ok and type(cfg) == "table" and cfg.gatewayId == BOOT.gatewayId then
      -- mật khẩu MQTT chỉ có trong bản HTTPS (bản qua MQTT không kèm) → giữ riêng trong RAM
      if type(cfg.mqtt) == "table" and cfg.mqtt.password then S.mqttPass = cfg.mqtt.password; cfg.mqtt.password = nil end
      -- đồng bộ thời gian: giờ máy chủ trong phản hồi; lệch ≥ 2 s thì cộng bù vào giờ số liệu (V-BOX vẫn đồng bộ qua V-NET)
      if type(cfg.serverEpoch) == "number" then
        local off = cfg.serverEpoch - os.time()
        if math.abs(off) >= 2 then S.clockOff = off else S.clockOff = 0 end
      end
      if type(cfg.tzOffsetSeconds) == "number" then S.tzOff = cfg.tzOffsetSeconds end
      if cfg.configVersion ~= S.cfgVersion then S.cfg = cfg; S.cfgVersion = cfg.configVersion; S.ports = {}; log("tải cấu hình", S.cfgVersion) end
      return true
    end
  end
  log("chưa tải được cấu hình, mã", tostring(code))
  return false
end

-- ===================================================================== vòng chính (V-NET gọi mỗi 1 giây)
function aito.main()
  local t = now()
  -- chưa có cấu hình: thử lại mỗi 10 s (không dồn yêu cầu mỗi giây); có rồi: theo configCheckSeconds
  if t - S.lastCfg >= ((S.cfg and S.cfg.configCheckSeconds) or 10) then S.lastCfg = t; loadConfig() end
  if not S.cfg then return end
  -- đo đúng mốc tròn theo giờ dự án (chu kỳ 60 s → hh:mm:00); lần đầu chờ tới mốc kế tiếp
  local per = S.cfg.pollSeconds or 60
  local slot = math.floor((t + S.clockOff + S.tzOff) / per)
  if slot ~= S.lastSlot then
    if S.lastSlot >= 0 then S.lastPoll = t; poll(); aceStart(utc()) end
    S.lastSlot = slot
  end
  aceStep()
  if t - S.lastPublish >= (S.cfg.publishSeconds or 60) then S.lastPublish = t; enqueue() end
  flush()
  if t - S.lastHeartbeat >= (S.cfg.heartbeatSeconds or 300) then S.lastHeartbeat = t; heartbeat() end
end
-- V-NET (mẫu "function aito.main()") tự gọi aito.main() mỗi lượt – không cần "return" ở cuối.
