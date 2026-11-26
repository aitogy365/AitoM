import type { Me } from '../api'
import { ProjectSetup } from './ProjectSetup'
import { AlarmsPage } from './Alarms'
import { MaintenancePage } from './Maintenance'
import { SystemPage } from './SystemPage'
import { IngestLog } from './IngestLog'
import { AnomalyReview } from './AnomalyReview'
import { SetupLibraryView } from './SetupLibraryView'
import { TrashPage } from './TrashPage'
import { msg, tx, type MsgRef } from '../lang/tx'

// Tái cấu trúc 26/11/2026 (QĐ chủ dự án): thẻ "Dự án" là MỘT luồng thiết lập (Dự án → Datalogger → Truyền tin → Cảm biến → Xem lại & Lưu),
// thay các màn cũ Thiết lập, Gateway, Dự án & khách hàng, Nâng cao (trạm/thiết bị). Đường dẫn cũ tự về thẻ Dự án.
const TABS: [id: string, label: MsgRef][] = [
  ['', msg('Dự án')], ['canh-bao', msg('Cảnh báo')], ['bao-tri', msg('Bảo trì')], ['bat-thuong', msg('Duyệt bất thường')],
  ['thu-vien', msg('Thư viện')], ['nhat-ky', msg('Nhật ký tiếp nhận')], ['thung-rac', msg('Thùng rác')], ['tai-khoan', msg('Tài khoản & hệ thống')],
]

/**
 * Cài đặt (QĐ đơn giản hóa 24/11/2026): một chỗ cho mọi việc thiết lập. Mặc định là "Thiết bị" – thêm thiết bị bằng một màn hình,
 * phần bên trong (trạm, kênh, phép đo, token, nối kênh) hệ thống tự làm. Các màn chi tiết cũ để ở các thẻ sau khi cần chỉnh đặc biệt.
 */
export function Setup({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const cur = TABS.some(([id]) => id === (tab ?? '')) ? (tab ?? '') : ''
  return (
    <>
      <div className="tabs">{TABS.map(([id, label]) =>
        <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => go(id ? `cai-dat/${id}` : 'cai-dat')}>{tx(label)}</button>)}</div>
      {cur === '' && <ProjectSetup />}
      {cur === 'canh-bao' && <AlarmsPage admin go={go} />}
      {cur === 'bao-tri' && <MaintenancePage />}
      {cur === 'thu-vien' && <SetupLibraryView />}
      {cur === 'bat-thuong' && <AnomalyReview />}
      {cur === 'nhat-ky' && <IngestLog />}
      {cur === 'thung-rac' && <TrashPage />}
      {cur === 'tai-khoan' && <SystemPage me={me} />}
    </>
  )
}
