import type { Me } from '../api'
import { ProjectSetup } from './ProjectSetup'
import { AlarmsPage, ThresholdSetup } from './Alarms'
import { MaintenancePage } from './Maintenance'
import { SystemPage } from './SystemPage'
import { IngestLog } from './IngestLog'
import { AnomalyReview } from './AnomalyReview'
import { SetupLibraryView } from './SetupLibraryView'
import { TrashPage } from './TrashPage'
import { AssistantAdmin } from './AssistantAdmin'
import { DataImport } from './DataImport'
import { msg, tx, type MsgRef } from '../lang/tx'

// Tái cấu trúc 26/11/2026 (QĐ chủ dự án): thẻ "Dự án" là MỘT luồng thiết lập (Dự án → Datalogger → Truyền tin → Cảm biến → Xem lại & Lưu),
// thay các màn cũ Thiết lập, Gateway, Dự án & khách hàng, Nâng cao (trạm/thiết bị). Đường dẫn cũ tự về thẻ Dự án.
// Cài đặt gọn 5 thẻ (chủ dự án duyệt C1–C3, 26/11/2026). Thẻ con giữ đường dẫn riêng (#/cai-dat/<id>) để liên kết từ trang khác vẫn đúng chỗ.
type Sub = [id: string, label: MsgRef]
const TABS: { id: string; label: MsgRef; subs?: Sub[] }[] = [
  { id: '', label: msg('Dự án') },
  { id: 'canh-bao', label: msg('Cảnh báo'), subs: [['canh-bao', msg('Đang cảnh báo')], ['lich-su-canh-bao', msg('Lịch sử')], ['bat-thuong', msg('Duyệt bất thường')], ['cai-nguong', msg('Cài ngưỡng')]] }, // C7 (BC 16/12) + hồ sơ giao diện 4.2
  { id: 'nhap-so-lieu', label: msg('Nhập số liệu') }, // Kiến trúc R01 tầng ⓪: nhập tệp CSV trên web (15/12/2026)
  { id: 'bao-tri', label: msg('Bảo trì') },
  { id: 'thu-vien', label: msg('Thư viện') },
  { id: 'tai-khoan', label: msg('Hệ thống'), subs: [['tai-khoan', msg('Tài khoản')], ['nhat-ky', msg('Nhật ký tiếp nhận')], ['thung-rac', msg('Thùng rác')], ['tro-ly-ai', msg('Trợ lý AI')]] },
]

/**
 * Cài đặt (QĐ đơn giản hóa 24/11/2026): một chỗ cho mọi việc thiết lập. Mặc định là "Thiết bị" – thêm thiết bị bằng một màn hình,
 * phần bên trong (trạm, kênh, phép đo, token, nối kênh) hệ thống tự làm. Các màn chi tiết cũ để ở các thẻ sau khi cần chỉnh đặc biệt.
 */
export function Setup({ me, tab, go }: { me: Me; tab?: string; go: (r: string) => void }) {
  const want = tab ?? ''
  const group = TABS.find(g => g.id === want || g.subs?.some(([id]) => id === want)) ?? TABS[0]
  const cur = group.id === want || group.subs?.some(([id]) => id === want) ? want : group.id
  const to = (id: string) => go(id ? `cai-dat/${id}` : 'cai-dat')
  return (
    <>
      <div className="tabs">{TABS.map(g =>
        <button key={g.id} type="button" className={group === g ? 'on' : ''} onClick={() => to(g.id)}>{tx(g.label)}</button>)}</div>
      {group.subs && <div className="tabs subtabs">{group.subs.map(([id, label]) =>
        <button key={id} type="button" className={cur === id ? 'on' : ''} onClick={() => to(id)}>{tx(label)}</button>)}</div>}
      {cur === '' && <ProjectSetup />}
      {cur === 'canh-bao' && <AlarmsPage key="a" admin go={go} status="ACTIVE" />}
      {cur === 'lich-su-canh-bao' && <AlarmsPage key="h" admin go={go} status="" />}
      {cur === 'nhap-so-lieu' && <DataImport />}
      {cur === 'bao-tri' && <MaintenancePage />}
      {cur === 'thu-vien' && <SetupLibraryView />}
      {cur === 'bat-thuong' && <AnomalyReview />}
      {cur === 'cai-nguong' && <ThresholdSetup />}
      {cur === 'nhat-ky' && <IngestLog />}
      {cur === 'thung-rac' && <TrashPage />}
      {cur === 'tai-khoan' && <SystemPage me={me} />}
      {cur === 'tro-ly-ai' && <AssistantAdmin />}
    </>
  )
}
