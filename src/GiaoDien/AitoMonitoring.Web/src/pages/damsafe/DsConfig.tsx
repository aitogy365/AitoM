import { useEffect, useState } from 'react'
import type { Project } from '../../api'
import { ds, MECHANISMS, ROLES, type ArchConfig, type ConfigView, type DamConfig, type DamSection, type DamSummary, type InstrumentBinding, type LoadCase, type MeasurementRow } from '../../damsafe'
import { tx } from '../../lang/tx'
import { ErrorBox, Ico } from '../../ui'
import { lbl, MECH_LABEL, ROLE_LABEL } from './DamSafe'

/**
 * Cấu hình an toàn của MỘT đập (QĐ Q9: nhập theo từng dự án, từng đập – Claude KHÔNG tự điền thông số an toàn). Mỗi lần lưu = một phiên bản mới (truy nguyên).
 * Các ô sức kháng (c, φ), hiệu quả thoát nước, hệ số yêu cầu: kỹ sư nhập theo hồ sơ thiết kế của đập, ghi nguồn.
 */
const toNum = (s: string): number | null => { const t = s.trim().replace(',', '.'); if (!t) return null; const v = Number(t); return Number.isFinite(v) ? v : null }
function N({ label, value, onChange, unit, w }: { label: string; value: number | null | undefined; onChange: (v: number | null) => void; unit?: string; w?: number }) {
  const [s, setS] = useState(value == null ? '' : String(value))
  useEffect(() => { setS(value == null ? '' : String(value)) }, [value])
  return <label style={w ? { maxWidth: w } : undefined}><span className="field-label">{label}{unit && <span className="unit"> ({unit})</span>}</span>
    <input className="num" inputMode="decimal" value={s} onChange={e => { setS(e.target.value); onChange(toNum(e.target.value)) }} /></label>
}
const emptySection = (): DamSection => ({ code: 'MC1', name: tx('Mặt cắt {a}', { a: 1 }), polygon: [[0, 0], [40, 0], [8, 50], [0, 50]], baseElevation: 0, concreteUnitWeight: 24, cohesionKpa: null, frictionDeg: null,
  strengthSource: null, drainX: null, drainEfficiency: null, siltEquivalentFluid: 0, loadCases: [], conductivity: null, heatCapacity: null, eGpa: null, poisson: null, alphaPerC: null,
  waterHtc: null, airHtc: null, foundationTemp: null, meshSize: 2 })
const emptyCase = (): LoadCase => ({ code: 'HT', name: tx('Mực nước hiện tại'), kind: 'USUAL', headUp: null, headDown: null, useCurrentLevels: true, drainEfficiencyOverride: null, kh: 0, siltHeight: 0,
  requiredSlidingFs: null, source: null })
const emptyArch = (): ArchConfig => ({ extradosRadius: 0, halfAngleDeg: 0, height: 0, thicknessBase: 0, thicknessCrest: 0, eGpa: 0, poisson: 0.2, unitWeight: 24, alphaPerC: 1e-5, baseElevation: 0, wedges: [] })

export function DsConfigPanel({ p, d, onSaved }: { p: Project; d: DamSummary; onSaved: () => void }) {
  const [v, setV] = useState<ConfigView | null>(null); const [c, setC] = useState<DamConfig | null>(null); const [meas, setMeas] = useState<MeasurementRow[]>([])
  const [err, setErr] = useState<unknown>(null); const [reason, setReason] = useState(''); const [ok, setOk] = useState<string | null>(null); const [part, setPart] = useState('cam-bien')
  useEffect(() => { ds.config(p.projectId, d.damId).then(x => { setV(x); setC(x.config) }, setErr); ds.measurements(p.projectId).then(setMeas, setErr) }, [p.projectId, d.damId])
  if (!c || !v) return <section className="card"><ErrorBox error={err} /><p className="muted">…</p></section>
  const set = (x: Partial<DamConfig>) => setC({ ...c, ...x })
  const setInst = (i: number, x: Partial<InstrumentBinding>) => set({ instruments: c.instruments.map((b, j) => j === i ? { ...b, ...x } : b) })
  const setSec = (i: number, x: Partial<DamSection>) => set({ sections: c.sections.map((s, j) => j === i ? { ...s, ...x } : s) })
  const mName = (id: string) => { const m = meas.find(x => x.measurementId === id); return m ? `${m.point ?? m.code} (${m.unit})` : id }
  const PARTS: [string, string][] = [['cam-bien', tx('Cảm biến')], ['mat-cat', tx('Mặt cắt & ổn định')], ['vat-lieu', tx('Vật liệu')], ['vom', tx('Đập vòm 3D')], ['ung-pho', tx('Ứng phó')], ['chung', tx('Chung')]]
  return <section className="card ds-config">
    <h3><Ico name="formula" /> {tx('Cấu hình đập {a} – phiên bản {b}', { a: v.dam.name, b: v.revision })}</h3>
    <p className="muted small">{tx('Thông số an toàn (sức kháng, hiệu quả thoát nước, hệ số yêu cầu, hướng dẫn ứng phó) nhập theo hồ sơ thiết kế đã duyệt của chính đập và ghi nguồn. Hệ thống không tự điền.')}</p>
    <div className="seg">{PARTS.map(([k, l]) => <button key={k} className={part === k ? 'on' : ''} onClick={() => setPart(k)}>{l}</button>)}</div>

    {part === 'cam-bien' && <>
      <div className="table-wrap"><table className="grid small ds-cfg"><thead><tr><th>{tx('Phép đo')}</th><th>{tx('Vai trò')}</th><th>{tx('Mặt cắt')}</th><th>{tx('Vùng')}</th><th>{tx('Cao độ đầu đo (m)')}</th>
        <th>x (m)</th><th>y (m)</th><th>{tx('Ghép với')}</th><th>{tx('Tuyệt đối')}</th><th /></tr></thead>
        <tbody>{c.instruments.map((b, i) => <tr key={i}>
          <td><select value={b.measurementId} onChange={e => setInst(i, { measurementId: e.target.value })}>{meas.map(m => <option key={m.measurementId} value={m.measurementId}>{m.point ?? m.code} · {m.code} ({m.unit})</option>)}</select></td>
          <td><select value={b.role} onChange={e => setInst(i, { role: e.target.value })}>{ROLES.map(r => <option key={r} value={r}>{lbl(ROLE_LABEL, r)}</option>)}</select></td>
          <td><select value={b.section ?? ''} onChange={e => setInst(i, { section: e.target.value || null })}><option value="">—</option>{c.sections.map(s => <option key={s.code}>{s.code}</option>)}</select></td>
          <td><input value={b.zone ?? ''} onChange={e => setInst(i, { zone: e.target.value || null })} style={{ width: 80 }} /></td>
          <td><input className="num" value={b.tipElevation ?? ''} onChange={e => setInst(i, { tipElevation: toNum(e.target.value) })} style={{ width: 80 }} /></td>
          <td><input className="num" value={b.x ?? ''} onChange={e => setInst(i, { x: toNum(e.target.value) })} style={{ width: 60 }} /></td>
          <td><input className="num" value={b.y ?? ''} onChange={e => setInst(i, { y: toNum(e.target.value) })} style={{ width: 60 }} /></td>
          <td>{['STRAIN', 'JOINT', 'REBAR'].includes(b.role) ? <select value={b.pairedMeasurementId ?? ''} onChange={e => setInst(i, { pairedMeasurementId: e.target.value || null })}><option value="">—</option>
            {meas.map(m => <option key={m.measurementId} value={m.measurementId}>{mName(m.measurementId)}</option>)}</select> : null}</td>
          <td>{['PIEZOMETER', 'DRAIN_PIEZOMETER'].includes(b.role) ? <input type="checkbox" checked={!!b.absolutePressure} onChange={e => setInst(i, { absolutePressure: e.target.checked })} /> : null}</td>
          <td><button className="small danger" onClick={() => set({ instruments: c.instruments.filter((_, j) => j !== i) })}>✕</button></td></tr>)}</tbody></table></div>
      <button className="small" disabled={meas.length === 0} onClick={() => set({ instruments: [...c.instruments, { measurementId: meas[0].measurementId, role: 'DISPLACEMENT' }] })}>{tx('+ Gán cảm biến')}</button>
      <p className="muted small">{tx('x tính từ gót thượng lưu, y từ đáy mặt cắt (m). Đầu đo áp lực đáy (y ≈ 0) có x sẽ dùng để tính đẩy nổi thực đo. Vùng: gradient chỉ tính giữa hai đầu đo cùng vùng thủy lực. Ghép với: nhiệt kế của khe / đầu đo không ứng suất của strain.')}</p>
    </>}

    {part === 'mat-cat' && <>
      {c.sections.map((s, i) => <fieldset key={i} className="ds-sec"><legend>{s.code} – {s.name} <button className="small danger" onClick={() => set({ sections: c.sections.filter((_, j) => j !== i) })}>✕</button></legend>
        <div className="form-grid">
          <label><span className="field-label">{tx('Mã')}</span><input value={s.code} onChange={e => setSec(i, { code: e.target.value })} /></label>
          <label><span className="field-label">{tx('Tên')}</span><input value={s.name} onChange={e => setSec(i, { name: e.target.value })} /></label>
          <N label={tx('Cao độ đáy')} unit="m" value={s.baseElevation} onChange={x => setSec(i, { baseElevation: x ?? 0 })} />
          <N label={tx('Trọng lượng riêng bê tông')} unit="kN/m³" value={s.concreteUnitWeight} onChange={x => setSec(i, { concreteUnitWeight: x ?? 0 })} />
        </div>
        <PolygonEditor value={s.polygon} onChange={pl => setSec(i, { polygon: pl })} />
        <h4>{tx('Sức kháng mặt trượt đáy và thoát nước (theo hồ sơ thiết kế)')}</h4>
        <div className="form-grid">
          <N label={tx('Lực dính c')} unit="kPa" value={s.cohesionKpa} onChange={x => setSec(i, { cohesionKpa: x })} />
          <N label={tx('Góc ma sát φ')} unit="°" value={s.frictionDeg} onChange={x => setSec(i, { frictionDeg: x })} />
          <label className="span2"><span className="field-label">{tx('Nguồn thông số sức kháng')}</span><input value={s.strengthSource ?? ''} onChange={e => setSec(i, { strengthSource: e.target.value || null })} placeholder={tx('vd. Hồ sơ TKKT, bảng 5.3')} /></label>
          <N label={tx('Vị trí hàng thoát nước x')} unit="m" value={s.drainX} onChange={x => setSec(i, { drainX: x })} />
          <N label={tx('Hiệu quả thoát nước E (0–1)')} value={s.drainEfficiency} onChange={x => setSec(i, { drainEfficiency: x })} />
          <N label={tx('Áp lực bùn cát tương đương')} unit="kN/m³" value={s.siltEquivalentFluid} onChange={x => setSec(i, { siltEquivalentFluid: x ?? 0 })} />
        </div>
        <h4>{tx('Tổ hợp tải')}</h4>
        <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Mã')}</th><th>{tx('Tên')}</th><th>{tx('Loại')}</th><th>{tx('Mực nước hiện tại')}</th><th>{tx('Nước TL trên đáy (m)')}</th><th>{tx('Nước HL (m)')}</th>
          <th>E</th><th>kh</th><th>{tx('Bùn cát (m)')}</th><th>{tx('FS trượt yêu cầu')}</th><th>{tx('Nguồn')}</th><th /></tr></thead>
          <tbody>{s.loadCases.map((lc, k) => { const sl = (x: Partial<LoadCase>) => setSec(i, { loadCases: s.loadCases.map((q, j) => j === k ? { ...q, ...x } : q) }); return <tr key={k}>
            <td><input value={lc.code} onChange={e => sl({ code: e.target.value })} style={{ width: 60 }} /></td><td><input value={lc.name} onChange={e => sl({ name: e.target.value })} /></td>
            <td><select value={lc.kind} onChange={e => sl({ kind: e.target.value })}>{['USUAL', 'UNUSUAL', 'EXTREME', 'SCENARIO'].map(k2 => <option key={k2}>{k2}</option>)}</select></td>
            <td><input type="checkbox" checked={lc.useCurrentLevels} onChange={e => sl({ useCurrentLevels: e.target.checked })} /></td>
            <td><input className="num" value={lc.headUp ?? ''} disabled={lc.useCurrentLevels} onChange={e => sl({ headUp: toNum(e.target.value) })} style={{ width: 60 }} /></td>
            <td><input className="num" value={lc.headDown ?? ''} disabled={lc.useCurrentLevels} onChange={e => sl({ headDown: toNum(e.target.value) })} style={{ width: 60 }} /></td>
            <td><input className="num" value={lc.drainEfficiencyOverride ?? ''} onChange={e => sl({ drainEfficiencyOverride: toNum(e.target.value) })} style={{ width: 50 }} /></td>
            <td><input className="num" value={lc.kh} onChange={e => sl({ kh: toNum(e.target.value) ?? 0 })} style={{ width: 50 }} /></td>
            <td><input className="num" value={lc.siltHeight} onChange={e => sl({ siltHeight: toNum(e.target.value) ?? 0 })} style={{ width: 50 }} /></td>
            <td><input className="num" value={lc.requiredSlidingFs ?? ''} onChange={e => sl({ requiredSlidingFs: toNum(e.target.value) })} style={{ width: 60 }} /></td>
            <td><input value={lc.source ?? ''} onChange={e => sl({ source: e.target.value || null })} /></td>
            <td><button className="small danger" onClick={() => setSec(i, { loadCases: s.loadCases.filter((_, j) => j !== k) })}>✕</button></td></tr> })}</tbody></table></div>
        <button className="small" onClick={() => setSec(i, { loadCases: [...s.loadCases, emptyCase()] })}>{tx('+ Thêm tổ hợp tải')}</button>
        <p className="muted small">{tx('E: hiệu quả thoát nước riêng cho tổ hợp (vd. 0 = mất thoát nước). kh: hệ số động đất giả tĩnh theo hồ sơ động đất. FS yêu cầu: theo tiêu chuẩn dự án áp dụng (TCVN 9137:2012 / QCVN 04-05:2022 / USACE / FERC…).')}</p>
        <h4>{tx('FEM mặt cắt (nhiệt – đàn hồi)')}</h4>
        <div className="form-grid">
          <N label={tx('Mô đun E')} unit="GPa" value={s.eGpa} onChange={x => setSec(i, { eGpa: x })} /><N label={tx('Hệ số Poisson')} value={s.poisson} onChange={x => setSec(i, { poisson: x })} />
          <N label={tx('Hệ số giãn nở α')} unit="1/°C" value={s.alphaPerC} onChange={x => setSec(i, { alphaPerC: x })} />
          <N label={tx('Nhiệt độ tham chiếu (không ứng suất)')} unit="°C" value={s.foundationTemp} onChange={x => setSec(i, { foundationTemp: x })} />
          <N label={tx('Kích thước lưới')} unit="m" value={s.meshSize} onChange={x => setSec(i, { meshSize: x ?? 2 })} />
        </div>
      </fieldset>)}
      <button className="small" onClick={() => set({ sections: [...c.sections, { ...emptySection(), code: `MC${c.sections.length + 1}` }] })}>{tx('+ Thêm mặt cắt')}</button>
    </>}

    {part === 'vat-lieu' && <>
      <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Vùng')}</th><th>E (GPa)</th><th>ν</th><th>α (1/°C)</th><th>{tx('Hệ số từ biến φ')}</th><th>{tx('Es thép (GPa)')}</th><th>{tx('Giới hạn chảy (MPa)')}</th><th>{tx('Nguồn')}</th><th /></tr></thead>
        <tbody>{c.materials.map((m, i) => { const sm = (x: Partial<typeof m>) => set({ materials: c.materials.map((q, j) => j === i ? { ...q, ...x } : q) }); return <tr key={i}>
          <td><input value={m.zone} onChange={e => sm({ zone: e.target.value })} style={{ width: 80 }} /></td>
          <td><input className="num" value={m.eGpa} onChange={e => sm({ eGpa: toNum(e.target.value) ?? 0 })} style={{ width: 60 }} /></td>
          <td><input className="num" value={m.poisson} onChange={e => sm({ poisson: toNum(e.target.value) ?? 0 })} style={{ width: 50 }} /></td>
          <td><input className="num" value={m.alphaPerC} onChange={e => sm({ alphaPerC: toNum(e.target.value) ?? 0 })} style={{ width: 80 }} /></td>
          <td><input className="num" value={m.creepCoefficient ?? ''} onChange={e => sm({ creepCoefficient: toNum(e.target.value) })} style={{ width: 60 }} /></td>
          <td><input className="num" value={m.steelEGpa ?? ''} onChange={e => sm({ steelEGpa: toNum(e.target.value) })} style={{ width: 60 }} /></td>
          <td><input className="num" value={m.yieldMpa ?? ''} onChange={e => sm({ yieldMpa: toNum(e.target.value) })} style={{ width: 60 }} /></td>
          <td><input value={m.source ?? ''} onChange={e => sm({ source: e.target.value || null })} /></td>
          <td><button className="small danger" onClick={() => set({ materials: c.materials.filter((_, j) => j !== i) })}>✕</button></td></tr> })}</tbody></table></div>
      <button className="small" onClick={() => set({ materials: [...c.materials, { zone: 'BT1', eGpa: 0, poisson: 0.2, alphaPerC: 1e-5, creepCoefficient: null, yieldMpa: null, steelEGpa: null, source: null }] })}>{tx('+ Thêm vùng vật liệu')}</button>
      <p className="muted small">{tx('Không có mô hình vật liệu → chỉ hiển thị biến dạng đo, không suy ra ứng suất (R07.3 TC-03). Vùng vật liệu khớp với cột Vùng của cảm biến strain / cốt thép.')}</p>
    </>}

    {part === 'vom' && <>
      {c.damType !== 'DAM_ARCH' && <p className="muted small">{tx('Mô hình vòm 3D dành cho đập vòm. Đập trọng lực / RCC dùng mặt cắt 2D.')}</p>}
      {c.arch ? <>
        <div className="form-grid">
          <N label={tx('Bán kính mặt thượng lưu')} unit="m" value={c.arch.extradosRadius} onChange={x => set({ arch: { ...c.arch!, extradosRadius: x ?? 0 } })} />
          <N label={tx('Nửa góc tâm')} unit="°" value={c.arch.halfAngleDeg} onChange={x => set({ arch: { ...c.arch!, halfAngleDeg: x ?? 0 } })} />
          <N label={tx('Chiều cao')} unit="m" value={c.arch.height} onChange={x => set({ arch: { ...c.arch!, height: x ?? 0 } })} />
          <N label={tx('Chiều dày đáy')} unit="m" value={c.arch.thicknessBase} onChange={x => set({ arch: { ...c.arch!, thicknessBase: x ?? 0 } })} />
          <N label={tx('Chiều dày đỉnh')} unit="m" value={c.arch.thicknessCrest} onChange={x => set({ arch: { ...c.arch!, thicknessCrest: x ?? 0 } })} />
          <N label={tx('Cao độ đáy')} unit="m" value={c.arch.baseElevation} onChange={x => set({ arch: { ...c.arch!, baseElevation: x ?? 0 } })} />
          <N label={tx('Mô đun E')} unit="GPa" value={c.arch.eGpa} onChange={x => set({ arch: { ...c.arch!, eGpa: x ?? 0 } })} />
          <N label={tx('Hệ số Poisson')} value={c.arch.poisson} onChange={x => set({ arch: { ...c.arch!, poisson: x ?? 0.2 } })} />
          <N label={tx('Trọng lượng riêng')} unit="kN/m³" value={c.arch.unitWeight} onChange={x => set({ arch: { ...c.arch!, unitWeight: x ?? 24 } })} />
        </div>
        <h4>{tx('Khối nêm vai đập')}</h4>
        <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Tên')}</th><th>{tx('Vai')}</th><th>n1 (x,y,z)</th><th>n2 (x,y,z)</th><th>A1, A2 (m²)</th><th>c1, φ1</th><th>c2, φ2</th><th>{tx('Trọng lượng (kN)')}</th><th>{tx('FS yêu cầu')}</th><th /></tr></thead>
          <tbody>{c.arch.wedges.map((w, i) => { const sw = (x: Partial<typeof w>) => set({ arch: { ...c.arch!, wedges: c.arch!.wedges.map((q, j) => j === i ? { ...q, ...x } : q) } })
            const vec = (s: string) => s.split(/[;,\s]+/).map(Number).filter(Number.isFinite)
            return <tr key={i}><td><input value={w.name} onChange={e => sw({ name: e.target.value })} style={{ width: 70 }} /></td>
              <td><select value={w.side} onChange={e => sw({ side: e.target.value as 'LEFT' | 'RIGHT' })}><option value="LEFT">{tx('Trái')}</option><option value="RIGHT">{tx('Phải')}</option></select></td>
              <td><input defaultValue={w.n1.join(', ')} onBlur={e => sw({ n1: vec(e.target.value) })} style={{ width: 100 }} /></td>
              <td><input defaultValue={w.n2.join(', ')} onBlur={e => sw({ n2: vec(e.target.value) })} style={{ width: 100 }} /></td>
              <td><input defaultValue={`${w.a1}, ${w.a2}`} onBlur={e => { const q = vec(e.target.value); sw({ a1: q[0] ?? 0, a2: q[1] ?? 0 }) }} style={{ width: 80 }} /></td>
              <td><input defaultValue={`${w.c1}, ${w.phi1}`} onBlur={e => { const q = vec(e.target.value); sw({ c1: q[0] ?? 0, phi1: q[1] ?? 0 }) }} style={{ width: 70 }} /></td>
              <td><input defaultValue={`${w.c2}, ${w.phi2}`} onBlur={e => { const q = vec(e.target.value); sw({ c2: q[0] ?? 0, phi2: q[1] ?? 0 }) }} style={{ width: 70 }} /></td>
              <td><input className="num" value={w.weightKn} onChange={e => sw({ weightKn: toNum(e.target.value) ?? 0 })} style={{ width: 80 }} /></td>
              <td><input className="num" value={w.requiredFs ?? ''} onChange={e => sw({ requiredFs: toNum(e.target.value) })} style={{ width: 60 }} /></td>
              <td><button className="small danger" onClick={() => set({ arch: { ...c.arch!, wedges: c.arch!.wedges.filter((_, j) => j !== i) } })}>✕</button></td></tr> })}</tbody></table></div>
        <button className="small" onClick={() => set({ arch: { ...c.arch!, wedges: [...c.arch!.wedges, { name: 'NEM-T1', n1: [0.5, 0, 0.866], n2: [-0.5, 0, 0.866], a1: 100, a2: 100, c1: 0, phi1: 35, c2: 0, phi2: 35, weightKn: 0, side: 'LEFT', requiredFs: null, source: null }] } })}>{tx('+ Thêm khối nêm')}</button>
        <p className="muted small">{tx('Pháp tuyến n1, n2: véc tơ đơn vị hướng từ khối đá nền vào khối nêm (x ngang thung lũng, y về thượng lưu, z lên). Lực đẩy vai lấy từ mô hình vòm 3D.')}</p>
        <button className="small danger" onClick={() => set({ arch: null })}>{tx('Bỏ mô hình vòm')}</button>
      </> : <button className="small" onClick={() => set({ arch: emptyArch() })}>{tx('+ Khai báo mô hình vòm 3D')}</button>}
    </>}

    {part === 'ung-pho' && <>
      <p className="muted small">{tx('Câu chữ "việc cần làm" gửi cho công nhân theo cơ chế – lấy từ kế hoạch ứng phó ĐÃ DUYỆT của đập (không do AI sinh). Không ghi lệnh vận hành tự động (hạ hồ, đóng mở cửa van).')}</p>
      <div className="table-wrap"><table className="grid small"><thead><tr><th>{tx('Cơ chế')}</th><th>{tx('Việc cần làm')}</th><th>{tx('Người phụ trách')}</th><th>{tx('Hạn tiếp nhận (phút)')}</th><th /></tr></thead>
        <tbody>{c.responses.map((r, i) => { const sr = (x: Partial<typeof r>) => set({ responses: c.responses.map((q, j) => j === i ? { ...q, ...x } : q) }); return <tr key={i}>
          <td><select value={r.mechanism} onChange={e => sr({ mechanism: e.target.value })}><option value="*">{tx('Mọi cơ chế')}</option>{MECHANISMS.map(m => <option key={m} value={m}>{lbl(MECH_LABEL, m)}</option>)}</select></td>
          <td><textarea value={r.actionVi} onChange={e => sr({ actionVi: e.target.value })} rows={2} /></td>
          <td><input value={r.responsible} onChange={e => sr({ responsible: e.target.value })} /></td>
          <td><input className="num" value={r.dueMinutes} onChange={e => sr({ dueMinutes: toNum(e.target.value) ?? 60 })} style={{ width: 60 }} /></td>
          <td><button className="small danger" onClick={() => set({ responses: c.responses.filter((_, j) => j !== i) })}>✕</button></td></tr> })}</tbody></table></div>
      <button className="small" onClick={() => set({ responses: [...c.responses, { mechanism: '*', actionVi: '', responsible: '', dueMinutes: 60 }] })}>{tx('+ Thêm hướng dẫn')}</button>
    </>}

    {part === 'chung' && <div className="form-grid">
      <N label={tx('Cao độ đỉnh đập')} unit="m" value={c.crestElevation} onChange={x => set({ crestElevation: x })} />
      <N label={tx('Mực nước dâng bình thường')} unit="m" value={c.normalWaterLevel} onChange={x => set({ normalWaterLevel: x })} />
      <N label={tx('Coi là mất dữ liệu sau')} unit={tx('giờ')} value={c.staleHours} onChange={x => set({ staleHours: x ?? 6 })} />
      <N label={tx('Chu kỳ phân tích')} unit={tx('giờ')} value={c.analysisEveryHours} onChange={x => set({ analysisEveryHours: x ?? 6 })} />
      <N label={tx('Hạn tiếp nhận mặc định')} unit={tx('phút')} value={c.defaultDueMinutes} onChange={x => set({ defaultDueMinutes: x ?? 60 })} />
      <label className="span2"><span className="field-label">{tx('Người phụ trách mặc định')}</span><input value={c.defaultResponsible ?? ''} onChange={e => set({ defaultResponsible: e.target.value || null })} /></label>
      <label className="span3"><span className="field-label">{tx('Tiêu chuẩn / tài liệu căn cứ (mỗi dòng một tài liệu)')}</span>
        <textarea rows={4} value={c.standardReferences.join('\n')} onChange={e => set({ standardReferences: e.target.value.split('\n').map(s => s.trim()).filter(Boolean) })} /></label>
    </div>}

    <div className="ds-save">
      <label className="span2"><span className="field-label">{tx('Lý do thay đổi')}</span><input value={reason} onChange={e => setReason(e.target.value)} maxLength={300} /></label>
      <button className="primary" onClick={async () => {
        setErr(null); setOk(null)
        try { const r = await ds.saveConfig(p.projectId, d.damId, c, reason); setOk(tx('Đã lưu phiên bản {a}. Phân tích sẽ chạy lại theo cấu hình mới.', { a: r.revision })); setReason(''); onSaved(); await ds.run(p.projectId, d.damId) }
        catch (e) { setErr(e) }
      }}>{tx('Lưu cấu hình')}</button>
    </div>
    <ErrorBox error={err} />{ok && <div className="alert ok">{ok}</div>}
    {v.history.length > 0 && <details><summary>{tx('Lịch sử phiên bản')}</summary><ul className="small">{v.history.map(h => <li key={h.revision}>r{h.revision} · {new Date(h.recordedAt).toLocaleString()} · {h.createdBy} · {h.changeReason}</li>)}</ul></details>}
  </section>
}

/** Đa giác mặt cắt: mỗi dòng "x, y" (m), ngược chiều kim đồng hồ, gót (0, 0) – có hình xem trước. */
function PolygonEditor({ value, onChange }: { value: number[][]; onChange: (v: number[][]) => void }) {
  const [text, setText] = useState(value.map(q => q.join(', ')).join('\n'))
  const pts = text.split('\n').map(l => l.split(/[,;\s]+/).filter(Boolean).map(s => Number(s.replace(',', '.')))).filter(q => q.length === 2 && q.every(Number.isFinite))
  const xs = pts.map(q => q[0]), ys = pts.map(q => q[1])
  const ok = pts.length >= 3
  const minX = Math.min(...xs, 0), maxX = Math.max(...xs, 1), minY = Math.min(...ys, 0), maxY = Math.max(...ys, 1)
  const W = 260, H = 200, k = Math.min((W - 20) / (maxX - minX || 1), (H - 20) / (maxY - minY || 1))
  return <div className="ds-poly">
    <label><span className="field-label">{tx('Đa giác mặt cắt (mỗi dòng: x, y – mét)')}</span>
      <textarea rows={7} value={text} onChange={e => { setText(e.target.value); const q = e.target.value.split('\n').map(l => l.split(/[,;\s]+/).filter(Boolean).map(Number)).filter(z => z.length === 2 && z.every(Number.isFinite)); if (q.length >= 3) onChange(q) }} /></label>
    {ok && <svg viewBox={`0 0 ${W} ${H}`} className="ds-svg ds-poly-svg" role="img" aria-label={tx('Xem trước mặt cắt')}>
      <polygon points={pts.map(q => `${10 + (q[0] - minX) * k},${H - 10 - (q[1] - minY) * k}`).join(' ')} className="ds-concrete" />
      {pts.map((q, i) => <text key={i} x={12 + (q[0] - minX) * k} y={H - 12 - (q[1] - minY) * k} className="ds-lbl">{i + 1}</text>)}</svg>}
    <p className="muted small">{tx('Đáy nằm trên y = 0 từ gót thượng lưu (0, 0) tới mũi hạ lưu; đi ngược chiều kim đồng hồ: gót → mũi → mái hạ lưu → đỉnh → mặt thượng lưu.')}</p>
  </div>
}
