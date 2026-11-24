import type { Me } from '../api'
import { CustomersProjects } from './CustomersProjects'
import { StationsDevices } from './StationsDevices'
import { AlarmsPage } from './Alarms'
import { MaintenancePage } from './Maintenance'
import { SystemPage } from './SystemPage'
import { IngestLog } from './IngestLog'
import { AnomalyReview } from './AnomalyReview'
import { SensorSetup, SetupLibraryView } from './SensorSetup'
import { TrashPage } from './TrashPage'
import { msg, tx, type MsgRef } from '../lang/tx'

// Tái cấu trúc theo cảm biến (QĐ 24/11/2026): "Thiết lập" (datalogger → kênh → lắp cảm biến) thay các thẻ Thiết bị, Điểm quan trắc,
// Hệ số & công thức, Ngưỡng cảnh báo. Trạm & kênh chi tiết để ở "Nâng cao" cho trường hợp đặc biệt; đường dẫn cũ tự về Thiết lập.
const TABS: [id: string, label: MsgRef][] = [
  ['', msg('Thiết lập')], ['canh-bao', msg('Cảnh báo')], ['bao-tri', msg('Bảo trì')], ['bat-thuong', msg('Duyệt bất thường')], ['du-an', msg('Dự án & khách hàng')],
  ['thu-vien', msg('Thư viện')], ['nhat-ky', msg('Nhật ký tiếp nhận')], ['nang-cao', msg('Nâng cao')], ['thung-rac', msg('Thùng rác')], ['tai-khoan', msg('Tài khoản & hệ thống')],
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
      {cur === '' && <SensorSetup go={go} />}
      {cur === 'canh-bao' && <AlarmsPage admin go={go} />}
      {cur === 'bao-tri' && <MaintenancePage />}
      {cur === 'du-an' && <CustomersProjects />}
      {cur === 'nang-cao' && <StationsDevices />}
      {cur === 'thu-vien' && <SetupLibraryView />}
      {cur === 'bat-thuong' && <AnomalyReview />}
      {cur === 'nhat-ky' && <IngestLog />}
      {cur === 'thung-rac' && <TrashPage />}
      {cur === 'tai-khoan' && <SystemPage me={me} />}
    </>
  )
}
