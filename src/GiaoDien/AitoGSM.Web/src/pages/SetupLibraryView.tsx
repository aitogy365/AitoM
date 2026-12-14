import { useEffect, useState } from 'react'
import { api, type SetupLibraryData } from '../api'
import { msg, tx, type MsgRef } from '../lang/tx'
import { ErrorBox } from '../ui'

const KIND: Record<string, MsgRef> = { VW: msg('kênh dây rung'), AI: msg('kênh analog') }
/** Nhóm loại cảm biến: A dây rung · B analog. */
const GROUPS: [string, MsgRef][] = [['VW', msg('A. Cảm biến dây rung')], ['ANALOG', msg('B. Cảm biến analog (4–20 mA, 0–10 V)')]]

/** Thư viện (chỉ xem – lập sẵn bằng lập trình): loại datalogger, loại cảm biến, công thức. */
export function SetupLibraryView() {
  const [lib, setLib] = useState<SetupLibraryData | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => { api.setupLibrary().then(setLib, setError) }, [])
  return <>
    <ErrorBox error={error} />
    <p className="muted small">{tx('Thư viện do AITOGY lập sẵn bằng lập trình. Khi thiết lập chỉ cần chọn đúng loại; cần thêm loại mới thì báo bộ phận kỹ thuật.')}</p>
    {lib && <>
      <section className="card"><h3>{tx('Loại datalogger')}</h3><table className="grid small">
        <thead><tr><th>{tx('Loại')}</th><th>{tx('Số kênh')}</th><th>{tx('Loại kênh')}</th><th>{tx('Trạng thái')}</th></tr></thead>
        <tbody>{lib.dataloggerTypes.map(d => <tr key={d.profileCode}><td>{d.nameVi}</td><td>{d.defaultChannels}</td><td>{tx(KIND[d.channelKind] ?? msg('Khác'))}</td>
          <td>{d.ready ? <span className="tag ok">{tx('Sẵn sàng')}</span> : <span className="tag warn">{d.notReadyReason}</span>}</td></tr>)}</tbody></table></section>
      <section className="card spaced"><h3>{tx('Loại cảm biến')}</h3><table className="grid small">
        <thead><tr><th>{tx('Loại')}</th><th>{tx('Tín hiệu')}</th><th>{tx('Đại lượng · đơn vị')}</th><th>{tx('Công thức')}</th></tr></thead>
        <tbody>{GROUPS.flatMap(([g, label]) => [<tr key={'g-' + g}><th colSpan={4} style={{ textAlign: 'left' }}>{tx(label)}</th></tr>,
          ...lib.sensorTypes.filter(t => t.group === g).map(t => <tr key={t.code}><td>{t.nameVi}</td><td>{t.signals.map(s => s.labelVi).join(', ')}</td>
          <td>{t.quantities.map(q => `${q.labelVi} (${q.units.join(', ')})`).join('; ')}</td>
          <td>{t.methods.map(m => <div key={m.code}>{m.name}<div className="muted mono small">{m.formula}</div></div>)}</td></tr>)])}</tbody></table></section>
    </>}
  </>
}
