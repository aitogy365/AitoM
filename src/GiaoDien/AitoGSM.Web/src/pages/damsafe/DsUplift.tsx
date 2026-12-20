import { useState } from 'react'
import type { Project } from '../../api'
import type { DamSummary, SafetyEvent, SensorState } from '../../damsafe'
import { apLuc, duongThietKe, duongThucDo, HIEU_QUA_THIET_KE, hieuQuaThoatNuoc, noiSuyAp, veKPa } from '../../daynoi'
import { tx } from '../../lang/tx'
import { openDataPage } from '../../nav'
import { soDo } from '../../so'

const isGauge = (q: SensorState) => (q.role === 'PIEZOMETER' || q.role === 'DRAIN_PIEZOMETER') && !!q.section && q.x != null
const pct = (v: number) => `${Math.round(v * 100)} %`

/**
 * Dam Safe – Tổng quan (hồ sơ giao diện v3 – 4.3): «Mặt cắt … – áp lực đẩy nổi». Đường thực đo nối gót (theo MNTL) – các đầu đo – chân (theo MNHL),
 * đoạn giữa các đầu đo là NỘI SUY (có nhãn); đường thiết kế nét đứt: hạ lưu + 1/3 chênh tại hàng thoát nước. Bấm đầu đo → chuỗi số liệu (trang Dữ liệu).
 * Dùng cấu hình đập sẵn có: hình học mặt cắt, cao độ đáy, vị trí hàng thoát nước, vị trí x của đầu đo, cảm biến mực nước thượng / hạ lưu.
 */
export function DsUplift({ p, d, evs }: { p: Project; d: DamSummary; evs: readonly SafetyEvent[] }) {
  const withGauges = d.sections.filter(s => d.sensors.some(q => isGauge(q) && q.section === s.code))
  const [code, setCode] = useState(withGauges[0]?.code ?? d.sections[0]?.code ?? '')
  const s = d.sections.find(x => x.code === code)
  if (!s || s.polygon.length < 3) return <>
    <h3>{tx('Mặt cắt – áp lực đẩy nổi')}</h3>
    <p className="muted">{tx('Chưa khai báo mặt cắt – vào Cấu hình đập để thêm hình học mặt cắt.')}</p>
  </>
  const up = d.sensors.find(q => q.role === 'RESERVOIR_UP')?.value ?? null
  const down = d.sensors.find(q => q.role === 'RESERVOIR_DOWN')?.value ?? null
  const xs = s.polygon.map(q => q[0]), ys = s.polygon.map(q => q[1])
  const heel = Math.min(...xs), toe = Math.max(...xs), B = toe - heel
  const pUp = apLuc(up, s.baseElevation), pDown = apLuc(down, s.baseElevation)
  const gauges = d.sensors.filter(q => isGauge(q) && q.section === s.code).map(q => ({ q, p: veKPa(q.value, q.unit), x: q.x! - heel }))
  const measured = duongThucDo(B, pUp, pDown, gauges.filter(g => g.p != null).map(g => ({ x: g.x, p: g.p! })))
  const design = pUp != null && pDown != null ? duongThietKe(B, pUp, pDown, s.drainX != null ? s.drainX - heel : null) : []
  const drainX = s.drainX != null ? s.drainX - heel : null
  const eff = drainX != null ? hieuQuaThoatNuoc(noiSuyAp(measured, drainX), pUp, pDown) : null

  // khung vẽ: phần thân đập phía trên đường đáy, biểu đồ áp lực phía dưới
  const W = 820, H = 430, baseY = 290, depth = 110
  const hUp = up != null ? up - s.baseElevation : 0, hDown = down != null ? down - s.baseElevation : 0
  const maxY = Math.max(...ys, hUp, 1)
  const x0 = heel - B * 0.32, x1 = toe + B * 0.32
  const k = Math.min((W - 24) / (x1 - x0), (baseY - 34) / maxY)
  const px = (x: number) => 12 + (x - x0) * k
  const py = (y: number) => baseY - y * k
  const pmax = Math.max(1, ...measured.map(m => m.p), ...design.map(m => m.p))
  const pp = (v: number) => baseY + v / pmax * depth
  const ux = (x: number) => px(x + heel)
  const sev = (q: SensorState) => {
    const r = Math.max(0, ...evs.filter(e => e.pointId != null && e.pointId === q.pointId).map(e => e.levelRank))
    return r >= 3 ? 'err' : r >= 1 ? 'warn' : q.quality === 'ACCEPTED' ? 'ok' : 'off'
  }
  const line = (pts: { x: number; p: number }[]) => pts.map((m, i) => `${i ? 'L' : 'M'}${ux(m.x).toFixed(1)},${pp(m.p).toFixed(1)}`).join('')
  const inner = measured.filter(m => m.x > 0 && m.x < B)
  const seg = inner.length >= 2 ? [inner[0], inner[1]] : null
  return <>
    <header className="ds-up-head">
      <h3>{tx('Mặt cắt {a} – áp lực đẩy nổi', { a: s.name })}</h3>
      <span className="grow" />
      {withGauges.length > 1 && <span className="seg">{withGauges.map(x => <button key={x.code} type="button" className={x.code === code ? 'on' : ''} onClick={() => setCode(x.code)}>{x.code}</button>)}</span>}
      <span className="ds-up-leg"><i className="solid" />{tx('Thực đo')} <i className="dash" />{tx('Thiết kế')}</span>
    </header>
    <svg className="ds-up" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={tx('Mặt cắt {a} – áp lực đẩy nổi', { a: s.name })}>
      {up != null && <><rect x={px(x0)} y={py(hUp)} width={px(heel) - px(x0)} height={baseY - py(hUp)} className="ds-water" />
        <line x1={px(x0)} x2={px(heel)} y1={py(hUp)} y2={py(hUp)} className="ds-wl" />
        <text x={px(x0) + 4} y={py(hUp) - 6} className="ds-lbl">{tx('MNTL {a} m', { a: soDo(up, 'm') })}</text></>}
      {down != null && <><rect x={px(toe)} y={py(hDown)} width={px(x1) - px(toe)} height={baseY - py(hDown)} className="ds-water" />
        <line x1={px(toe)} x2={px(x1)} y1={py(hDown)} y2={py(hDown)} className="ds-wl" />
        <text x={px(x1) - 4} y={py(hDown) - 6} textAnchor="end" className="ds-lbl">{tx('MNHL {a} m', { a: soDo(down, 'm') })}</text></>}
      <polygon points={s.polygon.map(q => `${px(q[0]).toFixed(1)},${py(q[1]).toFixed(1)}`).join(' ')} className="ds-concrete" />
      <line x1={px(x0)} x2={px(x1)} y1={baseY} y2={baseY} className="ds-axis" />
      {drainX != null && <><line x1={ux(drainX)} x2={ux(drainX)} y1={py(maxY * 0.32)} y2={baseY + depth} className="ds-drain" />
        <text x={ux(drainX) + 4} y={py(maxY * 0.32) + 4} className="ds-lbl">{tx('hàng thoát nước')}</text></>}
      {measured.length >= 2 && <path d={`M${ux(measured[0].x)},${baseY}${line(measured).replace(/^M/, 'L')}L${ux(measured[measured.length - 1].x)},${baseY}Z`} className="ds-up-fill" />}
      {design.length >= 2 && <path d={line(design)} className="ds-up-design" />}
      {design.length === 3 && <text x={ux(design[1].x) + 6} y={pp(design[1].p) - 4} className="ds-lbl">{tx('TK {a}', { a: soDo(design[1].p, 'kPa') })}</text>}
      {measured.length >= 2 && <path d={line(measured)} className="ds-up-meas" />}
      {seg && <text x={(ux(seg[0].x) + ux(seg[1].x)) / 2} y={(pp(seg[0].p) + pp(seg[1].p)) / 2 - 6} textAnchor="middle" className="ds-lbl ds-interp">{tx('nội suy')}</text>}
      {pUp != null && <text x={ux(0) - 6} y={pp(pUp) + 4} textAnchor="end" className="ds-lbl">{tx('{a} kPa', { a: soDo(pUp, 'kPa') })}</text>}
      {pDown != null && <text x={ux(B) + 6} y={pp(pDown) + 12} className="ds-lbl">{tx('{a} kPa', { a: soDo(pDown, 'kPa') })}</text>}
      {gauges.map(g => <g key={g.q.measurementId} className={'ds-pt ' + sev(g.q)} role="button" tabIndex={0} aria-label={tx('Mở chuỗi số liệu {a}', { a: g.q.point })}
        onClick={() => openDataPage(p.projectId, { measurement: g.q.measurementId })}
        onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') openDataPage(p.projectId, { measurement: g.q.measurementId }) }}>
        <circle cx={ux(g.x)} cy={baseY} r={7} />
        <text x={ux(g.x)} y={baseY - 14} textAnchor="middle" className={'ds-lbl ds-pt-name ' + sev(g.q)}>{g.q.point}</text>
        {g.p != null && <text x={ux(g.x)} y={pp(g.p) + 15} textAnchor="middle" className={'ds-lbl ds-pt-val ' + sev(g.q)}>{soDo(g.p, 'kPa')}</text>}
      </g>)}
    </svg>
    {up == null || down == null ? <p className="small warn-text">{tx('Chưa có số đo mực nước thượng / hạ lưu – chưa vẽ được áp lực ở gót, chân và đường thiết kế.')}</p>
      : <p className="small ds-up-eff">{eff != null ? tx('Hiệu quả thoát nước: {a} (thiết kế {b}) – tính từ thực đo so với thiết kế.', { a: pct(eff), b: pct(HIEU_QUA_THIET_KE) })
        : tx('Hiệu quả thoát nước: chưa tính được – cần vị trí hàng thoát nước và đầu đo hai phía hàng thoát nước.')}</p>}
    <p className="muted small">{tx('Bấm đầu đo để xem chuỗi số liệu; đường thực đo nội suy giữa các đầu đo, có nhãn "nội suy".')}</p>
  </>
}
