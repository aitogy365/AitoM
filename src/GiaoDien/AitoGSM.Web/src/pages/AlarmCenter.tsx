import { lazy, Suspense } from 'react'
import { msg, tx, type MsgRef } from '../lang/tx'
import { AlarmsPage } from './Alarms'
import { ThresholdSetup } from './ThresholdSetup'
const AnomalyReview = lazy(() => import('./AnomalyReview').then(m => ({ default: m.AnomalyReview })))

/**
 * Menu Cảnh báo cấp 1 (hồ sơ giao diện v3 – khung 05, 4.1, 4.2; GD-2): mọi vai trò vào được (trước đây nằm trong Cài đặt – chỉ AITOGY).
 * Thẻ: Đang vượt (mặc định) · Lịch sử (hồ sơ đã đóng) · Duyệt bất thường · Cài ngưỡng (hai thẻ sau chỉ AITOGY).
 */
const TABS: { id: string; label: MsgRef; admin?: boolean }[] = [
  { id: '', label: msg('Đang vượt') }, { id: 'lich-su', label: msg('Lịch sử') },
  { id: 'bat-thuong', label: msg('Duyệt bất thường'), admin: true }, { id: 'cai-nguong', label: msg('Cài ngưỡng'), admin: true },
]

export function AlarmCenter({ admin, tab, go }: { admin: boolean; tab?: string; go: (r: string) => void }) {
  const tabs = TABS.filter(t => admin || !t.admin)
  const cur = tabs.find(t => t.id === (tab ?? ''))?.id ?? ''
  return <>
    <nav className="tabs page-tabs" role="tablist">{tabs.map(t =>
      <a key={t.id} role="tab" href={'#/canh-bao' + (t.id ? '/' + t.id : '')} className={t.id === cur ? 'on' : ''} aria-selected={t.id === cur}>{tx(t.label)}</a>)}</nav>
    {cur === '' && <AlarmsPage key="open" admin={admin} go={go} mode="open" />}
    {cur === 'lich-su' && <AlarmsPage key="history" admin={admin} go={go} mode="history" />}
    {cur === 'bat-thuong' && <Suspense fallback={<div className="muted">…</div>}><AnomalyReview /></Suspense>}
    {cur === 'cai-nguong' && <ThresholdSetup />}
  </>
}
