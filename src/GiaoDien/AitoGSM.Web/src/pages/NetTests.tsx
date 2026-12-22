import { useState } from 'react'

// Kiểm định thống kê sau bình sai (chủ dự án 15/12/2026 – cập nhật từ AitoMap: "bình sai lưới hiện tại trên AitoGSM thiếu và sai").
// Lõi (PlanNet / LevelNet, chế độ CHUẨN) đã tính χ² toàn cục 95 % và Baarda từng trị đo (r, w = v/(σ√r), |w| > 3,29, MDB = 4,13·σ/√r);
// trước đây giao diện không hiện, còn tô đỏ số hiệu chỉnh theo |v| > 3σ (không dùng số thừa). Giờ tô đỏ đúng theo Baarda.
export type ObsTest = { kind: 'ANGLE' | 'DIST' | 'AZIMUTH' | 'DH' | 'DIR'; label: string; index: number; v: number; sigma: number; r: number; w: number; mdb: number | string; outlier: boolean; spill?: boolean }
export type GlobalTest = { stat: number; lo: number; hi: number; variance: number; ok: boolean }

const TXT = {
  vi: {
    title: 'Kiểm định thống kê (χ² toàn cục, Baarda)', chi: (s: string, lo: string, hi: string, dof: number) => `Σ(v/σ)² = ${s} · khoảng chấp nhận 95 % [${lo}; ${hi}] · ${dof} bậc tự do`,
    vf: 'hệ số phương sai σ̂0²/σ0²', pass: 'Đạt', fail: 'Không đạt', obs: 'Trị đo', eval: 'Đánh giá', blunder: 'Nghi sai số thô', unchecked: 'Không kiểm tra được (r ≈ 0)', spill: 'Có thể do ảnh hưởng lan',
    hint: 'r – số thừa (0…1, trị đo được các trị đo khác kiểm tra bao nhiêu); w – số dư chuẩn hoá, |w| > 3,29 là nghi sai số thô (α0 = 0,1 %, β0 = 80 %) – mỗi lần chỉ kết luận trị đo |w| lớn nhất, các trị đo khác vượt 3,29 có thể do ảnh hưởng lan; MDB – sai số thô nhỏ nhất phát hiện được.',
    sumOut: (n: number) => `${n} trị đo nghi sai số thô`, sumNone: 'Không phát hiện sai số thô', sumUnc: (n: number) => `${n} trị đo không được kiểm tra`,
    showAll: (n: number) => `Hiện cả ${n} trị đo`, top: (n: number) => `${n} trị đo có |w| lớn nhất`,
  },
  en: {
    title: 'Statistical testing (global χ², Baarda)', chi: (s: string, lo: string, hi: string, dof: number) => `Σ(v/σ)² = ${s} · 95 % acceptance [${lo}; ${hi}] · ${dof} degrees of freedom`,
    vf: 'variance factor σ̂0²/σ0²', pass: 'Passed', fail: 'Failed', obs: 'Observation', eval: 'Assessment', blunder: 'Suspected blunder', unchecked: 'Not checkable (r ≈ 0)', spill: 'Possible spill-over',
    hint: 'r – redundancy number (0…1, how well the observation is checked by the others); w – normalised residual, |w| > 3.29 flags a blunder (α0 = 0.1 %, β0 = 80 %) – only the largest |w| is concluded each time, others above 3.29 may be spill-over; MDB – minimal detectable bias.',
    sumOut: (n: number) => `${n} suspected blunders`, sumNone: 'No blunder detected', sumUnc: (n: number) => `${n} observations not checked`,
    showAll: (n: number) => `Show all ${n} observations`, top: (n: number) => `${n} observations with the largest |w|`,
  },
}

const unit = (k: ObsTest['kind']) => k === 'ANGLE' || k === 'AZIMUTH' || k === 'DIR' ? '″' : 'mm'
const unchecked = (t: ObsTest) => t.r <= 1e-6
const fmtMdb = (m: number | string) => typeof m === 'number' && Number.isFinite(m) ? m.toFixed(2) : '∞'

/** Khóa `${kind}:${chỉ số dòng 1-based trong bảng kết quả của loại đó}` → kiểm định; dùng tô đỏ số hiệu chỉnh theo Baarda. */
export function testIndex(tests: ObsTest[] | null | undefined): Map<string, ObsTest> {
  const m = new Map<string, ObsTest>(); const seen: Record<string, number> = {}
  for (const t of tests ?? []) { seen[t.kind] = (seen[t.kind] ?? 0) + 1; m.set(`${t.kind}:${seen[t.kind]}`, t) }
  return m
}

/** Lớp CSS cho ô số hiệu chỉnh: đỏ khi Baarda nghi sai số thô, vàng khi có thể do ảnh hưởng lan (TL-14). */
export const vClass = (t: ObsTest | undefined) => 'num mono' + (t?.outlier ? ' err-text' : t?.spill ? ' warn-text' : '')

/** TL-14: kết luận một trị đo – chỉ trị đo |w| lớn nhất là «nghi sai số thô» (đo tìm từng bước), các trị đo khác vượt 3,29 là «có thể do ảnh hưởng lan». */
export const danhGia = (t: ObsTest): 'blunder' | 'spill' | 'unchecked' | 'pass' => t.outlier ? 'blunder' : t.spill ? 'spill' : unchecked(t) ? 'unchecked' : 'pass'

const TOP = 20

export function NetTests({ lang, global, tests, dof }: { lang: string; global: GlobalTest | null | undefined; tests: ObsTest[] | null | undefined; dof: number }) {
  const L = lang === 'en' ? TXT.en : TXT.vi
  const [all, setAll] = useState(false)
  if (!global && !tests?.length) return null
  const list = [...(tests ?? [])].sort((a, b) => Math.abs(b.w) - Math.abs(a.w))
  const out = list.filter(t => t.outlier).length, unc = list.filter(unchecked).length
  const shown = all ? list : list.slice(0, TOP)
  return <>
    <h4>{L.title}</h4>
    {global && <div className="ln-summary">
      <span className={global.ok ? 'ok' : 'bad'}><b>χ²: {global.ok ? L.pass : L.fail}</b></span>
      <span>{L.chi(global.stat.toFixed(2), global.lo.toFixed(2), global.hi.toFixed(2), dof)}</span>
      <span>{L.vf} = {global.variance.toFixed(2)}</span>
      <span className={out > 0 ? 'bad' : 'ok'}>{out > 0 ? '⚠ ' + L.sumOut(out) : '✓ ' + L.sumNone}</span>
      {unc > 0 && <span className="warn">{L.sumUnc(unc)}</span>}
    </div>}
    {list.length > 0 && <>
      {!all && list.length > TOP && <p className="muted small">{L.top(TOP)}</p>}
      <div className="scroll"><table className="grid small"><thead><tr><th>#</th><th>{L.obs}</th><th className="num">v</th><th className="num">σ</th><th className="num">r</th>
        <th className="num">w</th><th className="num">MDB</th><th>{L.eval}</th></tr></thead>
        <tbody>{shown.map((t, i) => { const dg = danhGia(t); return <tr key={t.kind + t.index} className={t.outlier ? 'tl-bad' : ''}><td>{i + 1}</td><td>{t.label}</td>
          <td className="num mono">{t.v.toFixed(2)} {unit(t.kind)}</td><td className="num mono">{t.sigma.toFixed(2)} {unit(t.kind)}</td><td className="num mono">{t.r.toFixed(3)}</td>
          <td className="num mono"><b>{unchecked(t) ? '—' : t.w.toFixed(2)}</b></td><td className="num mono">{fmtMdb(t.mdb)} {unit(t.kind)}</td>
          <td><span className={'tag ' + (dg === 'blunder' ? 'err' : dg === 'pass' ? 'ok' : 'warn')}>{dg === 'blunder' ? L.blunder : dg === 'spill' ? L.spill : dg === 'unchecked' ? L.unchecked : L.pass}</span></td></tr> })}</tbody></table></div>
      {!all && list.length > TOP && <button type="button" className="small" onClick={() => setAll(true)}>{L.showAll(list.length)}</button>}
      <p className="muted small">{L.hint}</p>
    </>}
  </>
}
