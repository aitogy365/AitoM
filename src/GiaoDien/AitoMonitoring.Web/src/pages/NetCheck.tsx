// Kiểm tra trước bình sai (chủ dự án 03/12/2026): máy chủ tách phần lưới đạt / không đạt điều kiện, trả vị trí (bảng, dòng) + nguyên nhân có thể.
// Người dùng chọn: bình sai phần đạt, hoặc quay lại sửa – bấm từng vị trí để nhảy tới đúng dòng trong bảng nhập (ô được tô đỏ kèm chú thích).
export type NetRef = { table: string; row: number }
export type NetIssue = { kind: 'extra-fixed' | 'open-part' | 'undetermined'; points: string[]; refs: NetRef[]; message: string; hint: string | null }
export type NetScreen = { obsTotal: number; obsKept: number; pointsTotal: number; pointsKept: number; fixedTotal: number; fixedKept: number; issues: NetIssue[] }

const TXT = {
  vi: {
    title: 'Kiểm tra trước bình sai', ok: 'Phần đạt điều kiện', bad: 'Phần không đạt', obs: 'trị đo', pts: 'điểm', fixed: 'điểm gốc',
    accept: 'Bình sai phần đạt', back: 'Quay lại sửa', go: 'Đi tới', more: (n: number) => `+${n} dòng`,
    kind: { 'extra-fixed': 'Điểm gốc thừa', 'open-part': 'Lưới hở', undetermined: 'Điểm thiếu trị đo' },
    lead: 'Một phần lưới chưa đủ điều kiện đưa vào bình sai. Chọn "Bình sai phần đạt" để tính phần còn lại (các trị đo dưới đây không được dùng), hoặc "Quay lại sửa" – các ô cần xem được tô đỏ trong bảng.',
    row: (t: string, r: number) => `${t} dòng ${r}`,
  },
  en: {
    title: 'Pre-adjustment check', ok: 'Valid part', bad: 'Excluded part', obs: 'observations', pts: 'points', fixed: 'fixed points',
    accept: 'Adjust the valid part', back: 'Go back and fix', go: 'Go to', more: (n: number) => `+${n} rows`,
    kind: { 'extra-fixed': 'Unused fixed point', 'open-part': 'Open network', undetermined: 'Point lacking observations' },
    lead: 'Part of the network is not fit for adjustment. Choose "Adjust the valid part" to compute the rest (the observations below are not used), or "Go back and fix" – the cells to check are highlighted in red.',
    row: (t: string, r: number) => `${t} row ${r}`,
  },
}

/** Dòng hiển thị (1-based, theo bảng nhập) từ vị trí máy chủ (chỉ số trong mảng đã gửi). */
export type RowMap = (ref: NetRef) => { tab: string; label: string; row: number } | null

export function NetCheck({ lang, screen, rowOf, onAccept, onBack, onGoto, busy }: {
  lang: string; screen: NetScreen; rowOf: RowMap; onAccept: () => void; onBack: () => void; onGoto: (tab: string, row: number) => void; busy?: boolean
}) {
  const L = lang === 'en' ? TXT.en : TXT.vi
  return <div className="nc" role="dialog" aria-label={L.title}>
    <h4>⚠ {L.title}</h4>
    <p className="muted small">{L.lead}</p>
    <div className="ln-summary">
      <span className="ok">✓ {L.ok}: {screen.obsKept} {L.obs} · {screen.pointsKept} {L.pts} · {screen.fixedKept} {L.fixed}</span>
      <span className="bad">✗ {L.bad}: {screen.obsTotal - screen.obsKept} {L.obs} · {screen.pointsTotal - screen.pointsKept} {L.pts} · {screen.fixedTotal - screen.fixedKept} {L.fixed}</span>
    </div>
    <ol className="nc-list">{screen.issues.map((x, i) => {
      const locs = x.refs.map(rowOf).filter((v): v is NonNullable<typeof v> => v != null)
      return <li key={i}>
        <b className="nc-kind">{L.kind[x.kind] ?? x.kind}</b> {x.message}
        {x.hint && <div className="nc-hint">💡 {x.hint}</div>}
        {locs.length > 0 && <div className="nc-locs">{locs.slice(0, 12).map((l, k) =>
          <button key={k} type="button" className="small" onClick={() => onGoto(l.tab, l.row)} title={L.go}>↪ {L.row(l.label, l.row + 1)}</button>)}
          {locs.length > 12 && <span className="muted small">{L.more(locs.length - 12)}</span>}</div>}
      </li>
    })}</ol>
    <div className="nc-actions">
      <button type="button" onClick={onBack}>{L.back}</button>
      <button type="button" className="primary" disabled={busy || screen.obsKept === 0} onClick={onAccept}>{L.accept}</button>
    </div>
  </div>
}

/** Ô cần xem (tô đỏ trong SheetGrid): khóa "dòng-cột" → chú thích, theo từng bảng. */
export function issueCells(screen: NetScreen | null, rowOf: RowMap): Map<string, Map<string, string>> {
  const m = new Map<string, Map<string, string>>()
  for (const x of screen?.issues ?? []) for (const ref of x.refs) {
    const l = rowOf(ref); if (!l) continue
    if (!m.has(l.tab)) m.set(l.tab, new Map())
    m.get(l.tab)!.set(`${l.row}-0`, x.message + (x.hint ? ' – ' + x.hint : ''))
  }
  return m
}
