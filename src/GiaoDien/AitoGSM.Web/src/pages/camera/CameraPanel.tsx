import { useCallback, useEffect, useMemo, useState } from 'react'
import { askConfirm } from '../../actions'
import { ApiError, http } from '../../api'
import { TRANSPORTS, brandName, camApi, camError, camStatus, CAM_STATUS, type Cam } from '../../camera'
import { tx } from '../../lang/tx'
import { Modal } from '../../ui'
import { CamTile } from './CamPlayer'
import { CamWizard, type CamPoint } from './CamWizard'

const LAYOUTS = [1, 4, 9, 16] as const

/** Bảng "Camera" trên thanh ngang Bản đồ (chỉ thị chủ dự án 30/11/2026): Xem (1/4/9/16 ô) · Danh sách · Thêm Camera (AITOGY). */
export function CameraPanel({ projectId, admin, focus, onClose, onChanged }: { projectId: string; admin: boolean; focus?: string | null; onClose: () => void; onChanged?: (cams: Cam[]) => void }) {
  const [tab, setTab] = useState<'xem' | 'ds' | 'them'>('xem')
  const [cams, setCams] = useState<Cam[] | null>(null)
  const [points, setPoints] = useState<CamPoint[]>([])
  const [layout, setLayout] = useState<number>(() => { try { return Number(localStorage.getItem('aito.cam.layout')) || 4 } catch { return 4 } })
  const [page, setPage] = useState(0)
  const [full, setFull] = useState<Cam | null>(null)
  const [edit, setEdit] = useState<Cam | null>(null)
  const [reconnect, setReconnect] = useState<Cam | null>(null)
  const [err, setErr] = useState<string | null>(null)

  const load = useCallback(async () => {
    try { const c = await camApi.list(projectId); setCams(c); onChanged?.(c) } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') }
  }, [projectId]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); http.get<CamPoint[]>(`/api/v1/projects/${projectId}/points`).then(setPoints, () => setPoints([])) }, [projectId, load])
  useEffect(() => { if (focus && cams) { const c = cams.find(x => x.cameraId === focus); if (c) setFull(c) } }, [focus, cams])
  useEffect(() => { try { localStorage.setItem('aito.cam.layout', String(layout)) } catch { /* không lưu được – bỏ qua */ } }, [layout])

  const viewable = useMemo(() => (cams ?? []).filter(c => c.status === 'VERIFIED' || c.status === 'OFFLINE'), [cams])
  const pages = Math.max(1, Math.ceil(viewable.length / layout))
  const tiles = viewable.slice(page * layout, page * layout + layout)

  return <aside className="map-panel wide cam-panel" aria-label={tx('Camera')}>
    <header className="panel-head"><h3>{tx('Camera')}</h3><button type="button" className="icon" aria-label={tx('Đóng')} onClick={onClose}>×</button></header>
    <div className="tabs">
      <button type="button" className={tab === 'xem' ? 'on' : ''} onClick={() => setTab('xem')}>{tx('Xem')}</button>
      <button type="button" className={tab === 'ds' ? 'on' : ''} onClick={() => setTab('ds')}>{tx('Danh sách')}{cams ? ` (${cams.length})` : ''}</button>
      {admin && <button type="button" className={tab === 'them' ? 'on' : ''} onClick={() => setTab('them')}>{tx('Thêm Camera')}</button>}
    </div>
    {err && <div className="alert err">{camError(err)}</div>}
    <p className="small muted">{tx('Hình ảnh Camera chỉ để tham khảo – không dùng một hình ảnh đơn lẻ để kết luận an toàn công trình. Camera mất kết nối không ảnh hưởng số liệu cảm biến và cảnh báo.')}</p>

    {tab === 'xem' && <>
      <div className="cam-bar">
        <span className="small muted">{tx('Số ô')}</span>
        {LAYOUTS.map(n => <button key={n} type="button" className={'small' + (layout === n ? ' on' : '')} onClick={() => { setLayout(n); setPage(0) }}>{n}</button>)}
        {pages > 1 && <><span className="grow" /><button type="button" className="small" disabled={page === 0} onClick={() => setPage(p => p - 1)}>‹</button>
          <span className="small">{page + 1}/{pages}</span><button type="button" className="small" disabled={page >= pages - 1} onClick={() => setPage(p => p + 1)}>›</button></>}
      </div>
      {!cams ? <p className="muted">…</p> : viewable.length === 0
        ? <p className="muted">{cams.length === 0 ? tx('Dự án chưa có Camera.') : tx('Chưa có Camera nào đã kết nối và kiểm chứng hình ảnh.')}</p>
        : <div className={`cam-grid g${layout}`}>{tiles.map(c => <CamTile key={c.cameraId} projectId={projectId} cam={c} onOpen={() => setFull(c)} />)}</div>}
    </>}

    {tab === 'ds' && (!cams ? <p className="muted">…</p> : cams.length === 0 ? <p className="muted">{tx('Dự án chưa có Camera.')}</p> :
      <table className="grid small"><thead><tr><th>{tx('Tên Camera')}</th><th>{tx('Trạng thái')}</th><th>{tx('Cảm biến')}</th>{admin && <th />}</tr></thead>
        <tbody>{cams.map(c => <tr key={c.cameraId}>
          <td><b>{c.displayName}</b><div className="muted">{brandName(c.brand)}{c.model ? ` · ${c.model}` : ''}{c.channel && c.sourceKind === 'NVR' ? ` · ${tx('kênh {a}', { a: c.channel })}` : ''}
            {c.transportKind && TRANSPORTS.find(t => t.code === c.transportKind) && ` · ${tx(TRANSPORTS.find(t => t.code === c.transportKind)!.label)}`}</div></td>
          <td><span className={'tag ' + (CAM_STATUS[c.status]?.cls ?? 'none')}>{camStatus(c.status)}</span>
            {c.lastError && c.status !== 'VERIFIED' && <div className="muted">{camError(c.lastError)}</div>}</td>
          <td>{c.links.length === 0 ? <span className="muted">—</span> : c.links.map(l => <div key={l.pointId}><span className="mono">{l.code}</span> {l.name}</div>)}</td>
          {admin && <td className="nowrap">
            <button type="button" className="small" onClick={() => setEdit(c)}>{tx('Sửa')}</button>
            <button type="button" className="small" onClick={() => setReconnect(c)}>{c.status === 'UNVERIFIED' ? tx('Kết nối') : tx('Kiểm tra lại')}</button>
            <button type="button" className="small danger" onClick={async () => {
              if (!await askConfirm(tx('Xóa Camera "{a}"? Liên kết với cảm biến sẽ bị bỏ; số liệu cảm biến không bị ảnh hưởng.', { a: c.displayName }), { okLabel: tx('Xóa'), danger: true })) return
              try { await camApi.remove(projectId, c.cameraId); await load() } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') }
            }}>{tx('Xóa')}</button></td>}
        </tr>)}</tbody></table>)}

    {tab === 'them' && admin && <CamWizard projectId={projectId} points={points} onCancel={() => setTab('ds')} onDone={async () => { await load(); setTab('ds') }} />}

    {full && <CamFull projectId={projectId} cam={full} admin={admin} onClose={() => setFull(null)} />}
    {edit && <CamEdit projectId={projectId} cam={edit} points={points} onClose={() => setEdit(null)} onSaved={async () => { setEdit(null); await load() }} />}
    {reconnect && <Modal title={tx('Kết nối lại – {a}', { a: reconnect.displayName })} onClose={() => setReconnect(null)} wide>
      <CamWizard projectId={projectId} points={points} reconnectId={reconnect.cameraId} onCancel={() => setReconnect(null)} onDone={async () => { setReconnect(null); await load() }} />
    </Modal>}
  </aside>
}

/** Toàn màn hình: luồng chính (tự lùi luồng phụ khi đường truyền không đủ); PTZ / chụp ảnh CHỈ khi thiết bị hỗ trợ (SRS-VID-03). */
export function CamFull({ projectId, cam, admin, onClose }: { projectId: string; cam: Cam; admin: boolean; onClose: () => void }) {
  const [snap, setSnap] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  useEffect(() => () => { if (snap) URL.revokeObjectURL(snap) }, [snap])
  const move = async (pan: number, tilt: number, zoom: number) => {
    setErr(null)
    try { await camApi.ptz(projectId, cam.cameraId, pan, tilt, zoom) } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') }
  }
  const shot = async () => {
    setErr(null)
    try {
      const r = await fetch(camApi.snapshotUrl(projectId, cam.cameraId), { credentials: 'same-origin' })
      if (!r.ok) { const d = await r.json().catch(() => ({})); setErr(d?.code ?? 'VIDEO_UNAVAILABLE'); return }
      setSnap(URL.createObjectURL(await r.blob()))
    } catch { setErr('NETWORK_UNREACHABLE') }
  }
  return <Modal title={cam.displayName} onClose={onClose} wide>
    <CamTile projectId={projectId} cam={cam} main />
    {err && <div className="alert err">{camError(err)}</div>}
    <div className="cam-bar">
      <span className={'tag ' + (CAM_STATUS[cam.status]?.cls ?? 'none')}>{camStatus(cam.status)}</span>
      {cam.links.length > 0 && <span className="small muted">{tx('Cảm biến')}: {cam.links.map(l => l.code).join(', ')}</span>}
      <span className="grow" />
      {cam.capabilities?.snapshot && <button type="button" className="small" onClick={() => void shot()}>{tx('Chụp ảnh')}</button>}
    </div>
    {admin && cam.capabilities?.ptz && <div className="cam-ptz" aria-label={tx('Điều khiển xoay / thu phóng')}>
      <button type="button" onClick={() => void move(0, 0.5, 0)} aria-label={tx('Lên')}>▲</button>
      <button type="button" onClick={() => void move(-0.5, 0, 0)} aria-label={tx('Trái')}>◀</button>
      <button type="button" onClick={() => void move(0.5, 0, 0)} aria-label={tx('Phải')}>▶</button>
      <button type="button" onClick={() => void move(0, -0.5, 0)} aria-label={tx('Xuống')}>▼</button>
      <button type="button" onClick={() => void move(0, 0, 0.5)} aria-label={tx('Phóng to')}>＋</button>
      <button type="button" onClick={() => void move(0, 0, -0.5)} aria-label={tx('Thu nhỏ')}>－</button>
    </div>}
    {snap && <figure className="cam-snap"><img src={snap} alt={tx('Ảnh chụp từ Camera')} /><figcaption className="small muted">{tx('Ảnh chụp lúc {a}', { a: new Date().toLocaleString() })}</figcaption></figure>}
  </Modal>
}

function CamEdit({ projectId, cam, points, onClose, onSaved }: { projectId: string; cam: Cam; points: CamPoint[]; onClose: () => void; onSaved: () => Promise<void> }) {
  const [name, setName] = useState(cam.displayName)
  const [transport, setTransport] = useState(cam.transportKind ?? 'FIXED_INTERNET')
  const [links, setLinks] = useState(cam.links.map(l => l.pointId))
  const [q, setQ] = useState('')
  const [busy, setBusy] = useState(false); const [err, setErr] = useState<string | null>(null)
  const save = async () => {
    setBusy(true); setErr(null)
    try {
      await camApi.update(projectId, cam.cameraId, { displayName: name.trim(), transportKind: cam.transportKind === 'CLOUD' ? null : transport, locationPointId: links[0] ?? null })
      const old = cam.links.map(l => l.pointId)
      for (const p of links.filter(x => !old.includes(x))) await camApi.link(projectId, cam.cameraId, p)
      for (const p of old.filter(x => !links.includes(x))) await camApi.unlink(projectId, cam.cameraId, p) // bỏ liên kết – không xóa Camera
      await onSaved()
    } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } finally { setBusy(false) }
  }
  const k = q.trim().toLowerCase()
  return <Modal title={tx('Sửa Camera')} onClose={onClose} wide footer={<><button type="button" onClick={onClose}>{tx('Hủy')}</button>
    <button type="button" className="primary" disabled={busy || !name.trim()} onClick={() => void save()}>{busy ? tx('Đang lưu…') : tx('Lưu')}</button></>}>
    {err && <div className="alert err">{camError(err)}</div>}
    <div className="form-grid">
      <label className="span2">{tx('Tên Camera')}<input value={name} onChange={e => setName(e.target.value)} maxLength={120} /></label>
      {cam.transportKind !== 'CLOUD' && <label>{tx('Đường truyền')}<select value={transport} onChange={e => setTransport(e.target.value)}>{TRANSPORTS.map(t => <option key={t.code} value={t.code}>{tx(t.label)}</option>)}</select></label>}
    </div>
    <h4>{tx('Cảm biến quan sát bởi Camera này')}</h4>
    <input type="search" placeholder={tx('Tìm cảm biến…')} value={q} onChange={e => setQ(e.target.value)} />
    <div className="cam-points">{points.filter(p => !k || p.code.toLowerCase().includes(k) || p.name.toLowerCase().includes(k)).slice(0, 200).map(p =>
      <label key={p.pointId} className="check"><input type="checkbox" checked={links.includes(p.pointId)} onChange={e => setLinks(l => e.target.checked ? [...l, p.pointId] : l.filter(x => x !== p.pointId))} />
        <span className="mono">{p.code}</span> {p.name}</label>)}</div>
  </Modal>
}

/** Camera của một điểm đo / cảm biến (chi tiết điểm trên Bản đồ, biểu mẫu cảm biến, cảnh báo) – thu gọn mặc định. */
export function PointCameras({ projectId, pointId, admin, episodeId }: { projectId: string; pointId: string; admin: boolean; episodeId?: string | null }) {
  const [cams, setCams] = useState<Cam[] | null>(null)
  const [full, setFull] = useState<Cam | null>(null)
  const [imgs, setImgs] = useState<{ linkId: string; displayName: string; eventTime: string; hasImage: boolean; errorCode: string | null }[]>([])
  const [add, setAdd] = useState(false)
  const [points, setPoints] = useState<CamPoint[]>([])
  const load = useCallback(() => { camApi.forPoint(projectId, pointId).then(setCams, () => setCams([])) }, [projectId, pointId])
  useEffect(() => { load() }, [load])
  useEffect(() => { if (episodeId) camApi.episode(projectId, episodeId).then(setImgs, () => setImgs([])) }, [projectId, episodeId])
  useEffect(() => { if (add && points.length === 0) http.get<CamPoint[]>(`/api/v1/projects/${projectId}/points`).then(setPoints, () => setPoints([])) }, [add, projectId, points.length])
  if (!cams || (cams.length === 0 && !admin && imgs.length === 0)) return null
  return <details className="cam-point">
    <summary>{tx('Camera giám sát')}{cams.length > 0 ? ` (${cams.length})` : ` – ${tx('tùy chọn')}`}</summary>
    {cams.length === 0 && <p className="small muted">{tx('Chưa có Camera liên kết với cảm biến này.')}</p>}
    <ul className="plain">{cams.map(c => <li key={c.cameraId}><span className={'tag ' + (CAM_STATUS[c.status]?.cls ?? 'none')}>{camStatus(c.status)}</span> <b>{c.displayName}</b>
      {(c.status === 'VERIFIED' || c.status === 'OFFLINE') && <button type="button" className="small" onClick={() => setFull(c)}>{tx('Xem Camera')}</button>}
      {admin && <button type="button" className="small" onClick={async () => { await camApi.unlink(projectId, c.cameraId, pointId); load() }}>{tx('Bỏ liên kết')}</button>}</li>)}</ul>
    {imgs.length > 0 && <div className="cam-shots">{imgs.map(i => <figure key={i.linkId}>
      {i.hasImage ? <img src={camApi.eventImageUrl(projectId, i.linkId)} alt={i.displayName} loading="lazy" /> : <div className="muted small">{camError(i.errorCode)}</div>}
      <figcaption className="small muted">{i.displayName} · {new Date(i.eventTime).toLocaleString()}</figcaption></figure>)}
      <p className="small muted">{tx('Ảnh chụp tự động khi cảnh báo mở – chỉ để tham khảo.')}</p></div>}
    {admin && !add && <button type="button" className="small" onClick={() => setAdd(true)}>{tx('Gắn Camera')}</button>}
    {add && <Modal title={tx('Gắn Camera cho cảm biến')} onClose={() => setAdd(false)} wide>
      <LinkExisting projectId={projectId} pointId={pointId} onDone={() => { setAdd(false); load() }} />
      <h4>{tx('Hoặc thêm Camera mới')}</h4>
      <CamWizard projectId={projectId} points={points} presetLinks={[pointId]} onCancel={() => setAdd(false)} onDone={() => { setAdd(false); load() }} />
    </Modal>}
    {full && <CamFull projectId={projectId} cam={full} admin={admin} onClose={() => setFull(null)} />}
  </details>
}

function LinkExisting({ projectId, pointId, onDone }: { projectId: string; pointId: string; onDone: () => void }) {
  const [cams, setCams] = useState<Cam[]>([])
  const [err, setErr] = useState<string | null>(null)
  useEffect(() => { camApi.list(projectId).then(c => setCams(c.filter(x => !x.links.some(l => l.pointId === pointId))), () => setCams([])) }, [projectId, pointId])
  if (cams.length === 0) return null
  return <>
    <h4>{tx('Dùng Camera đã có')}</h4>
    {err && <div className="alert err">{camError(err)}</div>}
    <ul className="plain">{cams.map(c => <li key={c.cameraId}><b>{c.displayName}</b> <span className="small muted">{camStatus(c.status)}</span>
      <button type="button" className="small" onClick={async () => { try { await camApi.link(projectId, c.cameraId, pointId); onDone() } catch (e) { setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR') } }}>{tx('Liên kết')}</button></li>)}</ul>
  </>
}
