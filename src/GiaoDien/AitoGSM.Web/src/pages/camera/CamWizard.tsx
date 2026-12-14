import { useEffect, useMemo, useRef, useState } from 'react'
import { ApiError } from '../../api'
import { useAssist } from '../../assist'
import { BRANDS, TRANSPORTS, brandName, camApi, camError, type CamCandidate, type CamConnector, type CamTest } from '../../camera'
import { tx } from '../../lang/tx'
import type { Tip } from '../../ui'
import { CamPlayer } from './CamPlayer'

export interface CamPoint { pointId: string; code: string; name: string }
type Way = 'auto' | 'manual' | 'nvr' | 'cloud'
type Step = 'find' | 'auth' | 'channel' | 'preview' | 'save'

const openAssistant = () => document.querySelector<HTMLButtonElement>('.assist-fab2:not(.on)')?.click()

/**
 * Thêm Camera cho công nhân (SRS-UX-02): Tự tìm → Chọn → Xem thử → Lưu. Mặc định "Tôi không biết – Tự tìm Camera"; không hiện IP / RTSP / ONVIF / cổng
 * trong luồng cơ bản; chỉ hỏi tài khoản khi Camera yêu cầu; chỉ lưu khi đã THẤY HÌNH và xác nhận đúng Camera (hoặc lưu nháp "Chưa kiểm chứng").
 */
export function CamWizard({ projectId, points, presetLinks = [], reconnectId, onDone, onCancel }: { projectId: string; points: CamPoint[]; presetLinks?: string[]
  reconnectId?: string; onDone: (cameraId: string) => void; onCancel: () => void }) {
  const [step, setStep] = useState<Step>('find')
  const [way, setWay] = useState<Way>('auto')
  const [conns, setConns] = useState<CamConnector[] | null>(null)
  const [session, setSession] = useState<string | null>(null)
  const [finding, setFinding] = useState(false)
  const [cands, setCands] = useState<CamCandidate[] | null>(null)
  const [findErr, setFindErr] = useState<string | null>(null)
  const [pick, setPick] = useState<CamCandidate | null>(null)
  const [host, setHost] = useState(''); const [brand, setBrand] = useState('ONVIF'); const [channel, setChannel] = useState('')
  const [cloudId, setCloudId] = useState(''); const [cloud, setCloud] = useState<{ appId: string; appSecret: string } | null>(null)
  const [user, setUser] = useState(''); const [pass, setPass] = useState('')
  const [test, setTest] = useState<CamTest | null>(null)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState<string | null>(null)
  const [frame, setFrame] = useState<{ w: number; h: number } | null>(null)
  const [name, setName] = useState(''); const [links, setLinks] = useState<string[]>(presetLinks); const [transport, setTransport] = useState('FIXED_INTERNET')
  const [q, setQ] = useState('')
  const poll = useRef(0)

  const connectorOk = conns?.some(c => c.online && c.cameraCapable) ?? false
  useEffect(() => { camApi.connectors(projectId).then(setConns, () => setConns([])) }, [projectId])
  useEffect(() => () => window.clearTimeout(poll.current), [])

  // Trợ lý: ngữ cảnh chỉ đọc – bước, trạng thái, mã lỗi, có/không bộ kết nối (không mật khẩu / địa chỉ) – ICD §6
  const tips: Tip[] = []
  if (conns && !connectorOk) tips.push({ kind: 'err', text: camError('DISCOVERY_CONNECTOR_MISSING') })
  if (err) tips.push({ kind: 'err', text: camError(err) })
  if (findErr) tips.push({ kind: 'err', text: camError(findErr) })
  if (test?.status === 'AUTH_REQUIRED') tips.push({ kind: 'todo', text: tx('Đã tìm thấy Camera nhưng cần tên đăng nhập và mật khẩu để xem hình ảnh.') })
  if (step === 'preview' && !frame) tips.push({ kind: 'info', text: tx('Chưa nhận được khung hình – Camera chưa được coi là đã kết nối.') })
  useAssist(tips, [tx('Camera'), tx('Thêm Camera')])

  const discover = async () => {
    setFinding(true); setFindErr(null); setCands(null)
    try {
      const s = await camApi.discover(projectId)
      setSession(s.sessionId)
      const t0 = Date.now()
      const tick = async () => {
        try {
          const d = await camApi.discovery(projectId, s.sessionId)
          if (d.status === 'DISCOVERING' && Date.now() - t0 < 30000) { poll.current = window.setTimeout(() => void tick(), 1500); return }
          setFinding(false)
          if (d.status === 'DISCOVERING') { setFindErr('TIMEOUT'); return }
          setCands(d.candidates); if (d.candidates.length === 0) setFindErr(d.errorCode ?? 'DEVICE_NOT_FOUND')
        } catch (e) { setFinding(false); setFindErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') }
      }
      void tick()
    } catch (e) { setFinding(false); setFindErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') }
  }

  const runTest = async (opts: { cand?: CamCandidate | null; ch?: number | null; creds?: boolean }) => {
    setBusy(true); setErr(null); setFrame(null)
    const c = opts.cand ?? pick
    const body: Record<string, unknown> = {
      sessionId: session, candidateId: way === 'auto' ? c?.candidateId ?? null : null,
      manualHost: way === 'manual' || (way === 'nvr' && !c) ? host.trim() || null : null,
      brand: way === 'cloud' ? 'IMOU' : (c?.brand && c.brand !== 'ONVIF' ? c.brand : brand), channel: opts.ch ?? (channel ? Number(channel) : null),
      user: opts.creds ? user || null : null, password: opts.creds ? pass : null, cloudDeviceId: way === 'cloud' ? cloudId.trim() || null : null, cameraId: reconnectId ?? null,
    }
    try {
      const t = await camApi.test(projectId, body)
      setTest(t)
      if (t.status === 'AUTH_REQUIRED') setStep('auth')
      else if (t.needChannel) setStep('channel')
      else if (t.status === 'FOUND' && t.preview) setStep('preview')
      else { setErr(t.errorCode ?? 'VIDEO_UNAVAILABLE'); if (t.errorCode === 'AUTH_FAILED') setStep('auth') }
      if (t.status === 'FOUND' && !name) setName(suggestName(t))
    } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }

  const suggestName = (t: CamTest) => {
    const p = points.find(x => x.pointId === links[0])
    return p ? tx('Camera {a}', { a: p.name }) : [t.brand && t.brand !== 'ONVIF' ? brandName(t.brand) : tx('Camera'), t.model, t.channel && (t.channels?.length ?? 0) > 1 ? tx('kênh {a}', { a: t.channel }) : null].filter(Boolean).join(' ')
  }

  const confirm = async () => {
    if (!test || !frame) return
    setBusy(true); setErr(null)
    try {
      await camApi.confirm(projectId, test.testId, frame.w, frame.h)
      if (reconnectId) { await camApi.reconnect(projectId, reconnectId, test.testId); onDone(reconnectId); return }
      setStep('save')
    } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }

  const save = async (draft: boolean) => {
    setBusy(true); setErr(null)
    try {
      const r = await camApi.create(projectId, { testId: draft ? null : test?.testId, displayName: name.trim(), transportKind: transport, linkPointIds: links,
        locationPointId: links[0] ?? null, brand: draft ? brand : test?.brand ?? brand })
      onDone(r.cameraId)
    } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }

  const useExisting = async (cameraId: string) => {
    setBusy(true); setErr(null)
    try { for (const p of links) await camApi.link(projectId, cameraId, p); onDone(cameraId) }
    catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }

  const saveCloud = async () => {
    if (!cloud) return
    setBusy(true); setErr(null)
    try { await camApi.setCloud(projectId, { provider: 'IMOU', appId: cloud.appId, appSecret: cloud.appSecret, endpoint: null }); setCloud(null) }
    catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }

  const shown = useMemo(() => {
    const k = q.trim().toLowerCase()
    return points.filter(p => !k || p.code.toLowerCase().includes(k) || p.name.toLowerCase().includes(k)).slice(0, 200)
  }, [points, q])

  const steps: [Step[], string][] = [[['find'], tx('Tìm')], [['auth', 'channel'], tx('Chọn')], [['preview'], tx('Xem thử')], [['save'], tx('Lưu')]]
  return <div className="cam-wiz">
    <ol className="cam-steps">{steps.map(([k, l], i) => <li key={l} className={k.includes(step) ? 'on' : ''}><span>{i + 1}</span>{l}</li>)}</ol>
    {err && <div className="alert err">{camError(err)}</div>}

    {step === 'find' && <>
      <div className="cam-ways" role="radiogroup" aria-label={tx('Cách kết nối')}>
        {([['auto', tx('Tôi không biết – Tự tìm Camera')], ['manual', tx('Nhập địa chỉ Camera')], ['nvr', tx('Camera qua đầu ghi')], ['cloud', tx('Camera qua ứng dụng của hãng')]] as [Way, string][])
          .map(([k, l]) => <label key={k} className={'check' + (way === k ? ' on' : '')}><input type="radio" name="cam-way" checked={way === k} onChange={() => { setWay(k); setErr(null) }} />{l}</label>)}
        <button type="button" className="link-btn" onClick={openAssistant}>{tx('Nhờ Trợ lý')}</button>
      </div>
      {way !== 'cloud' && conns && !connectorOk && <div className="alert warn">{camError('DISCOVERY_CONNECTOR_MISSING')}</div>}

      {way === 'auto' && <>
        <div className="actions left"><button type="button" className="primary" disabled={finding || !connectorOk} onClick={() => void discover()}>{finding ? tx('Đang tìm…') : tx('Tìm Camera')}</button></div>
        {findErr && <div className="alert warn">{camError(findErr)}<div className="small">{tx('Bạn có thể chọn: Nhập địa chỉ Camera · Camera qua đầu ghi · Camera qua ứng dụng của hãng · Nhờ Trợ lý.')}</div></div>}
        {cands && cands.length > 0 && <ul className="cam-cands">{cands.map(c => <li key={c.candidateId} className={pick?.candidateId === c.candidateId ? 'on' : ''}>
          <div><b>{c.name || brandName(c.brand)}</b><div className="small muted">{brandName(c.brand)}{c.model ? ` · ${c.model}` : ''} · {tx('Địa chỉ')} {c.maskedAddress}</div>
            {c.registeredCameraId && <span className="tag warn">{tx('Đã có trong dự án')}</span>}</div>
          {c.registeredCameraId && !reconnectId
            ? <button type="button" disabled={busy || links.length === 0} title={links.length === 0 ? tx('Chọn cảm biến cần liên kết ở bước Lưu') : undefined}
                onClick={() => void useExisting(c.registeredCameraId!)}>{tx('Dùng Camera hiện có')}</button>
            : <button type="button" className="primary" disabled={busy} onClick={() => { setPick(c); void runTest({ cand: c }) }}>{busy && pick?.candidateId === c.candidateId ? tx('Đang kiểm tra…') : tx('Chọn')}</button>}
        </li>)}</ul>}
      </>}

      {(way === 'manual' || way === 'nvr') && <div className="form-grid">
        <label>{way === 'nvr' ? tx('Địa chỉ đầu ghi') : tx('Địa chỉ Camera')}<input value={host} onChange={e => setHost(e.target.value)} placeholder="192.168.1.64" inputMode="decimal" autoComplete="off" /></label>
        <label>{tx('Hãng')}<select value={brand} onChange={e => setBrand(e.target.value)}>{BRANDS.map(b => <option key={b} value={b}>{brandName(b)}</option>)}</select></label>
        {way === 'nvr' && <label>{tx('Kênh')}<input className="num" value={channel} onChange={e => setChannel(e.target.value.replace(/\D/g, ''))} placeholder="1" /></label>}
        <div className="field-action"><button type="button" className="primary" disabled={busy || !host.trim() || !connectorOk} onClick={() => { setPick(null); void runTest({}) }}>
          {busy ? tx('Đang kiểm tra…') : tx('Kiểm tra')}</button></div>
      </div>}

      {way === 'cloud' && <>
        <p className="small muted">{tx('Chỉ dùng nền tảng mở chính thức của hãng (hiện có: Imou) bằng tài khoản của dự án. Không dùng tài khoản ứng dụng cá nhân.')}</p>
        <div className="form-grid">
          <label>{tx('Mã thiết bị (số serial)')}<input value={cloudId} onChange={e => setCloudId(e.target.value)} autoComplete="off" /></label>
          <label>{tx('Kênh')}<input className="num" value={channel} onChange={e => setChannel(e.target.value.replace(/\D/g, ''))} placeholder="0" /></label>
          <div className="field-action"><button type="button" className="primary" disabled={busy || !cloudId.trim()} onClick={() => void runTest({})}>{busy ? tx('Đang kiểm tra…') : tx('Kiểm tra')}</button></div>
        </div>
        {!cloud ? <button type="button" className="link-btn" onClick={() => setCloud({ appId: '', appSecret: '' })}>{tx('Khai báo tài khoản nền tảng Imou của dự án')}</button>
          : <div className="form-grid">
            <label>appId<input value={cloud.appId} onChange={e => setCloud({ ...cloud, appId: e.target.value })} autoComplete="off" /></label>
            <label>appSecret<input type="password" value={cloud.appSecret} onChange={e => setCloud({ ...cloud, appSecret: e.target.value })} autoComplete="new-password" /></label>
            <div className="field-action"><button type="button" disabled={busy || !cloud.appId || !cloud.appSecret} onClick={() => void saveCloud()}>{tx('Lưu tài khoản')}</button></div>
          </div>}
      </>}
      {!reconnectId && <p className="small muted">{tx('Chưa kết nối được ngay? Có thể khai báo trước rồi kết nối sau:')} <button type="button" className="link-btn" onClick={() => { setTest(null); setStep('save') }}>{tx('Khai báo Camera chưa kết nối')}</button></p>}
    </>}

    {step === 'auth' && <form className="form-grid" onSubmit={e => { e.preventDefault(); void runTest({ creds: true }) }}>
      <p className="span2">{tx('Đã tìm thấy Camera nhưng cần tên đăng nhập và mật khẩu để xem hình ảnh.')}{test?.brand && <> <b>{brandName(test.brand)}</b>{test.model && ` ${test.model}`}</>}</p>
      <label>{tx('Tên đăng nhập')}<input value={user} onChange={e => setUser(e.target.value)} autoComplete="off" required /></label>
      <label>{tx('Mật khẩu')}<input type="password" value={pass} onChange={e => setPass(e.target.value)} autoComplete="new-password" /></label>
      <div className="actions left span2"><button type="button" onClick={() => { setStep('find'); setErr(null) }}>{tx('Quay lại')}</button>
        <button type="submit" className="primary" disabled={busy || !user}>{busy ? tx('Đang kiểm tra…') : tx('Kết nối')}</button></div>
    </form>}

    {step === 'channel' && test?.channels && <>
      <p>{tx('Đầu ghi có {a} kênh – chọn kênh của Camera cần xem:', { a: test.channels.length })}</p>
      <ul className="cam-cands">{test.channels.map(c => <li key={c.number}><div><b>{tx('Kênh {a}', { a: c.number })}</b><div className="small muted">{c.width}×{c.height} · {c.codec ?? '—'}</div></div>
        <button type="button" className="primary" disabled={busy} onClick={() => { setChannel(String(c.number)); void runTest({ ch: c.number, creds: !!user }) }}>{tx('Xem thử')}</button></li>)}</ul>
    </>}

    {step === 'preview' && test?.preview && <>
      <p>{tx('Kiểm tra hình ảnh: đây có đúng Camera tại vị trí cần quan sát không?')}</p>
      <div className="cam-preview"><CamPlayer src={test.preview} controls onFrame={(w, h) => setFrame({ w, h })} onFail={c => setErr(c)} /></div>
      <p className="small muted">{frame ? tx('Đã nhận khung hình {a}×{b}.', { a: frame.w, b: frame.h }) : tx('Chưa nhận được khung hình – Camera chưa được coi là đã kết nối.')}</p>
      <div className="actions left"><button type="button" onClick={() => { setStep('find'); setTest(null) }}>{tx('Không phải – chọn Camera khác')}</button>
        <button type="button" className="primary" disabled={busy || !frame} onClick={() => void confirm()}>{tx('Đúng Camera này')}</button></div>
    </>}

    {step === 'save' && <>
      {!test && <div className="alert warn">{tx('Camera sẽ ở trạng thái "Chưa kiểm chứng" cho tới khi kết nối và thấy hình.')}</div>}
      <div className="form-grid">
        <label className="span2">{tx('Tên Camera')}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} required /></label>
        <label>{tx('Đường truyền')}<select value={transport} onChange={e => setTransport(e.target.value)}>{TRANSPORTS.map(t => <option key={t.code} value={t.code}>{tx(t.label)}</option>)}</select></label>
        {!test && <label>{tx('Hãng')}<select value={brand} onChange={e => setBrand(e.target.value)}>{BRANDS.map(b => <option key={b} value={b}>{brandName(b)}</option>)}</select></label>}
      </div>
      <h4>{tx('Cảm biến quan sát bởi Camera này')} <span className="small muted">({tx('tùy chọn – vị trí lấy theo cảm biến đầu tiên')})</span></h4>
      <input type="search" placeholder={tx('Tìm cảm biến…')} value={q} onChange={e => setQ(e.target.value)} />
      <div className="cam-points">{shown.map(p => <label key={p.pointId} className="check"><input type="checkbox" checked={links.includes(p.pointId)}
        onChange={e => setLinks(l => e.target.checked ? [...l, p.pointId] : l.filter(x => x !== p.pointId))} /><span className="mono">{p.code}</span> {p.name}</label>)}</div>
      <div className="actions left"><button type="button" onClick={onCancel}>{tx('Hủy')}</button>
        <button type="button" className="primary" disabled={busy || !name.trim()} onClick={() => void save(!test)}>{busy ? tx('Đang lưu…') : tx('Lưu')}</button></div>
    </>}
    {step !== 'save' && <div className="actions left"><button type="button" onClick={onCancel}>{tx('Đóng')}</button></div>}
  </div>
}
