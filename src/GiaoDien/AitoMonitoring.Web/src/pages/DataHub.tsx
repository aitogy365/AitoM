import type { Me } from '../api'
import { DataPage } from './DataPage'
import { AnalysisPage } from './Analysis'
import { ReportsPage } from './Reports'
import { msg, tx, type MsgRef } from '../lang/tx'

const TABS: [id: string, label: MsgRef][] = [['', msg('Số liệu')], ['phan-tich', msg('Phân tích')], ['bao-cao', msg('Báo cáo')]]

/** Dữ liệu (tái cấu trúc 24/11/2026): mọi việc với số liệu ở một chỗ – xem số liệu, phân tích xu thế/bất thường, lập báo cáo. */
export function DataHub({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const cur = TABS.some(([id]) => id === (tab ?? '')) ? (tab ?? '') : ''
  return (
    <>
      <div className="tabs">{TABS.map(([id, label]) =>
        <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => go(id ? `du-lieu/${id}` : 'du-lieu')}>{tx(label)}</button>)}</div>
      {cur === '' && <DataPage me={me} />}
      {cur === 'phan-tich' && <AnalysisPage admin={me.role === 'AITOGY_ADMIN'} />}
      {cur === 'bao-cao' && <ReportsPage />}
    </>
  )
}
