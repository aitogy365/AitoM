import { useContext, useState } from 'react'
import { LangContext } from '../i18n'
import { CsvImport } from './CsvImport'
import { ManualSheet } from './ManualSheet'

/**
 * Cài đặt › Nhập số liệu (15/12/2026): hai cách đưa số liệu không qua thiết bị truyền tin – gõ tay theo đợt đo, hoặc nhập tệp.
 * Nhớ cách dùng lần trước trong trình duyệt. Từ điển vi/en riêng (CO_TU_DIEN_RIENG).
 */
const T = {
  vi: { manual: 'Nhập tay đợt đo', manualSub: 'Mốc lún, bàn đo lún, quả dọi, giếng nước… gõ hoặc dán từ Excel', file: 'Nhập tệp số liệu', fileSub: 'CSV / TXT / DAT từ datalogger, Excel lưu CSV' },
  en: { manual: 'Manual survey entry', manualSub: 'Survey marks, settlement plates, plumb lines, wells… type or paste from Excel', file: 'Import data file', fileSub: 'CSV / TXT / DAT from dataloggers, Excel saved as CSV' },
}
const KEY = 'aito.import.mode'

export function DataImport() {
  const L = useContext(LangContext) === 'en' ? T.en : T.vi
  const [mode, setMode] = useState<'manual' | 'file'>(() => { try { return localStorage.getItem(KEY) === 'file' ? 'file' : 'manual' } catch { return 'manual' } })
  const pick = (m: 'manual' | 'file') => { setMode(m); try { localStorage.setItem(KEY, m) } catch { /* bỏ qua */ } }
  return <>
    <div className="di-pick" role="tablist">
      <button type="button" role="tab" aria-selected={mode === 'manual'} className={'tm-card' + (mode === 'manual' ? ' on' : '')} onClick={() => pick('manual')}>
        <span className="di-ico">✍</span><b>{L.manual}</b><small className="muted">{L.manualSub}</small></button>
      <button type="button" role="tab" aria-selected={mode === 'file'} className={'tm-card' + (mode === 'file' ? ' on' : '')} onClick={() => pick('file')}>
        <span className="di-ico">📄</span><b>{L.file}</b><small className="muted">{L.fileSub}</small></button>
    </div>
    {mode === 'manual' ? <ManualSheet /> : <CsvImport />}
  </>
}
