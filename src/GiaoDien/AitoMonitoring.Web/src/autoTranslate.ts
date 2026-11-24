// Lớp dịch giao diện cho các trang viết sau bộ i18n gốc (Tổng quan, Cài đặt, Cảnh báo, Dữ liệu/Phân tích/Báo cáo, Bảo trì, Trạm & thiết bị).
// Khi ngôn ngữ = EN: dịch nút văn bản và thuộc tính placeholder/title/aria-label KHỚP NGUYÊN câu theo từ điển (không thay một phần câu,
// tránh làm sai dữ liệu người dùng); câu có số chèn giữa dùng mẫu biểu thức. Bỏ qua .mono (mã, serial, số đo), .notranslate, ô nhập.
// Chuyển về VI: App vẽ lại toàn bộ (key = lang) nên chữ gốc trở lại.

const VI = /[àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđÀÁẢÃẠĂẰẮẲẴẶÂẦẤẨẪẬÈÉẺẼẸÊỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌÔỒỐỔỖỘƠỜỚỞỠỢÙÚỦŨỤƯỪỨỬỮỰỲÝỶỸỴĐ]/

const D: Record<string, string> = {
  // ---- Tổng quan
  'Chưa có dự án': 'No project yet', 'Bắt đầu bằng việc tạo dự án, rồi thêm thiết bị.': 'Start by creating a project, then add devices.',
  'Tạo dự án': 'Create project', 'Tài khoản chưa được cấp quyền xem dự án nào.': 'This account has not been granted access to any project.',
  'Dự án': 'Project', '+ Thêm thiết bị': '+ Add device', 'Đang tải…': 'Loading…', 'thiết bị đang chạy': 'devices running',
  'cảm biến có số liệu mới': 'sensors with fresh data', 'cảm biến trễ số liệu': 'sensors with late data', 'chưa có số liệu': 'no data yet',
  'cảm biến đang vượt ngưỡng': 'sensors exceeding thresholds', 'mới': 'new', 'Xem tất cả cảnh báo': 'View all alarms', 'Dự án chưa có thiết bị.': 'This project has no devices yet.',
  'Thêm thiết bị': 'Add device', 'Thiết bị': 'Device', 'Trạm': 'Station', 'Tình trạng': 'Condition', 'Báo về lần cuối': 'Last reported', 'Xử lý': 'Fix',
  'Cảm biến': 'Sensor', 'Vị trí': 'Location', 'Giá trị mới nhất': 'Latest value', 'Lúc': 'At', 'Cảnh báo': 'Alarm', 'Xem đồ thị & lịch sử': 'View charts & history',
  'Đang chạy': 'Running', 'Lỗi đọc': 'Read error', 'Mất liên lạc': 'Lost contact', 'Chưa kết nối': 'Not connected', 'Không vượt': 'Within limits',
  'Chưa đặt ngưỡng': 'No threshold', 'Chưa đủ căn cứ': 'Insufficient evidence', 'Bình thường': 'Normal', 'Trễ số liệu': 'Data late', 'Chưa có số liệu': 'No data yet',
  'Chưa nối thiết bị': 'Not linked to a device', 'Cảnh báo đang hoạt động': 'Active alarms', 'Cập nhật': 'Updated', 'tự làm mới mỗi 30 giây': 'auto-refresh every 30 s',
  'Cảm biến chưa nối': 'Sensor not linked',
  // ---- Cài đặt
  'Bước 1 – Tạo dự án': 'Step 1 – Create a project', 'Chưa có dự án nào.': 'No projects yet.', '+ Dự án mới': '+ New project', '+ Thêm Seneca Z-8AI': '+ Add Seneca Z-8AI',
  'Thêm thiết bị đầu tiên': 'Add your first device', 'Bấm': 'Click', ', nhập số serial, tích các kênh có cảm biến →': ', enter the serial number, tick the channels with sensors →',
  'Thiết lập': 'Set up', 'Trên máy tính nối thiết bị: chạy': 'On the computer connected to the device: run', ', dán token được cấp.': ', paste the issued token.',
  'Xong. Số liệu hiện ở': 'Done. Data appears in', 'Tổng quan': 'Overview', 'sau khoảng một phút.': 'after about a minute.',
  'Thêm kênh / đổi thông số': 'Add channels / change settings', 'Kênh': 'Channel', 'Tín hiệu hiện tại': 'Current signal',
  'Thiết bị loại khác (Huasi, Geositer…) và chỉnh chi tiết: thẻ': 'Other device types (Huasi, Geositer…) and detailed editing: tab',
  'Trạm & kênh (nâng cao)': 'Stations & channels (advanced)', 'Ngưỡng cảnh báo': 'Alarm thresholds', 'Dự án & khách hàng': 'Projects & customers',
  'Điểm quan trắc': 'Monitoring points', 'Hệ số & công thức': 'Coefficients & formulas', 'Thư viện thiết bị': 'Device library', 'Tài khoản & hệ thống': 'Accounts & system',
  'Chưa sử dụng': 'Not used', 'Mất tín hiệu': 'Signal lost', 'Vượt dải đo': 'Out of range', 'Chờ số liệu': 'Waiting for data',
  // ---- Cảnh báo
  'Đang vượt ngưỡng': 'Exceeding', 'Tất cả (lịch sử)': 'All (history)', 'Chỉ chưa xem': 'Unread only', 'Cài đặt ngưỡng': 'Threshold settings',
  'Cảm biến chưa cấu hình ngưỡng sẽ không bao giờ báo vượt ngưỡng – xem cột "Cảnh báo" ở Tổng quan.': 'Sensors without thresholds never raise alarms – see the "Alarm" column in Overview.',
  'Mức': 'Level', 'Giá trị / ngưỡng': 'Value / threshold', 'Đo lúc': 'Measured at', 'Số liệu': 'Data', 'Trạng thái': 'Status', 'Chi tiết': 'Details',
  'Thông tin vượt ngưỡng tự động từ số đo hợp lệ. "Không vượt ngưỡng" không đồng nghĩa công trình an toàn. Số liệu cũ/mất kết nối không tự đóng cảnh báo.':
    'Threshold exceedances are detected automatically from valid readings. "Within thresholds" does not mean the structure is safe. Stale data or lost connection never closes an alarm.',
  'Bắt đầu vượt': 'Exceedance started', 'Đo / nhận gần nhất': 'Last measured / received', 'Quy tắc': 'Rule', 'Diễn biến': 'Timeline', 'Từ': 'From', 'Sang': 'To', 'Giá trị': 'Value',
  'Số đo đã đánh giá': 'Evaluated readings', 'Chất lượng': 'Quality', 'Kết quả': 'Result', 'Xem đồ thị': 'View chart', 'Xem trên bản đồ': 'View on map', 'Đóng': 'Close',
  'Ngưỡng do kỹ sư dự án quyết định – hệ thống không có số ngưỡng mặc định. Cảm biến chưa đặt ngưỡng hiện "Chưa cấu hình ngưỡng", không hiện "Bình thường".':
    'Thresholds are set by the project engineer – the system has no default values. Sensors without a threshold show "No threshold configured", never "Normal".',
  'Đơn vị': 'Unit', 'Ngưỡng hiện hành': 'Current threshold', 'Chưa cấu hình': 'Not configured', 'Bỏ ngưỡng': 'Remove threshold', 'Vượt khi giá trị': 'Exceeds when the value is',
  'lớn hơn ngưỡng trên': 'above the upper limit', 'hoặc': 'or', 'nhỏ hơn ngưỡng dưới': 'below the lower limit',
  '(điền một hoặc cả hai). Mức Đỏ phải xa hơn mức Vàng.': '(fill one or both). Red must be further out than Yellow.',
  'Ngưỡng trên (vượt khi >)': 'Upper limit (exceeds when >)', 'Ngưỡng dưới (vượt khi <)': 'Lower limit (exceeds when <)',
  'Số lần đọc liên tiếp để xác nhận': 'Consecutive readings to confirm', 'Hết vượt khi trở lại (tùy chọn, chống nhấp nháy)': 'Clears when back to (optional, anti-flapping)',
  'Báo ngay ở lần vượt đầu tiên': 'Alert immediately on first exceedance', 'Căn cứ ngưỡng (tài liệu thiết kế, văn bản…)': 'Threshold basis (design document, letter…)',
  'Hủy': 'Cancel', 'Lưu ngưỡng': 'Save threshold', 'Cảm biến sẽ chuyển về "Chưa cấu hình ngưỡng". Cảnh báo đang mở không tự đóng.': 'The sensor returns to "No threshold configured". Open alarms are not closed.',
  'Lý do (bắt buộc – thay đổi cách cảnh báo)': 'Reason (required – changes alarming)', 'Mới': 'Fresh', 'Số liệu cũ': 'Stale data',
  'Không có cảm biến nào đang vượt ngưỡng.': 'No sensor is exceeding a threshold.', 'Chưa có sự kiện vượt ngưỡng.': 'No threshold events yet.', 'Đang vượt': 'Exceeding',
  'Không vượt ngưỡng': 'Within thresholds', 'Hết vượt': 'Cleared', '(gửi bù – chỉ lưu lịch sử)': '(backfill – history only)', 'Chưa cấu hình ngưỡng': 'No threshold configured',
  'Sửa': 'Edit', 'Đặt ngưỡng': 'Set threshold', 'Vàng': 'Yellow', 'Đỏ': 'Red', 'Mỗi mức đang bật cần ít nhất ngưỡng trên hoặc ngưỡng dưới.': 'Each enabled level needs an upper or lower limit.',
  'Bình thường (hết vượt)': 'Normal (cleared)',
  // ---- Dữ liệu / Phân tích
  'Phân tích': 'Analysis', 'Báo cáo': 'Reports', 'Khoảng': 'Range', 'Biểu đồ & So sánh': 'Charts & Comparison', 'Xu thế & Bất thường': 'Trends & Anomalies',
  'Dự án chưa có cảm biến.': 'This project has no sensors.', 'So sánh với': 'Compare with', '— không —': '— none —', 'Không có số đo trong khoảng này.': 'No readings in this range.',
  'Nền xám = khoảng thiếu số liệu (không vẽ thành 0). ◆ đỏ = điểm lệch/xung đột/không hợp lệ; ▲ vàng = nghi vấn. Kéo/cuộn để phóng to.':
    'Grey band = missing data (never drawn as 0). Red ◆ = outlier/conflict/invalid; yellow ▲ = suspect. Drag/scroll to zoom.',
  'Tham số (nâng cao)': 'Parameters (advanced)', 'Cửa sổ điểm lệch (số lẻ)': 'Outlier window (odd number)', 'Độ nhạy k (lớn hơn = ít báo hơn)': 'Sensitivity k (higher = fewer flags)',
  'Báo kẹt số khi ≥ N giá trị bằng nhau (trống = tắt)': 'Flag stuck values when ≥ N identical (blank = off)', 'Độ lặp lại thiết bị (cùng đơn vị, trống = chưa biết)': 'Instrument repeatability (same unit, blank = unknown)',
  'Phân tích chạy trên số liệu đã lưu, không sửa dữ liệu. Cùng số liệu + tham số cho cùng kết quả (lưu phiên để đối chiếu, báo cáo).':
    'Analysis runs on stored data and never changes it. Same data + parameters give the same result (runs are kept for comparison and reporting).',
  'khoảng thiếu số liệu': 'data gaps', 'mục cần xác minh': 'items to verify', 'Thay đổi chưa vượt độ lặp lại – chưa đủ căn cứ là xu thế': 'Change within repeatability – not enough evidence of a trend',
  'Mục cần xem xét': 'Items to review', 'Loại': 'Type', 'Thời điểm': 'Time', 'Mức thay đổi': 'Magnitude', 'Phương pháp': 'Method', 'Kết luận': 'Conclusion',
  'Tích các bằng chứng đã có. Hệ thống tự xếp loại; thiếu kiểm tra QA hoặc đối chiếu độc lập thì vẫn là "Cần xác minh".':
    'Tick the evidence you have. The system classifies automatically; without QA and independent cross-checking it stays "To verify".',
  'Căn cứ (bắt buộc)': 'Basis (required)', 'Lưu kết luận': 'Save conclusion', '24 giờ': '24 hours', '7 ngày': '7 days', '30 ngày': '30 days', '90 ngày': '90 days', '1 năm': '1 year',
  'Điểm lệch': 'Outlier', 'Bước nhảy': 'Step change', 'Kẹt số': 'Stuck value', 'Khoảng thiếu': 'Data gap', 'Cần xác minh': 'To verify', 'Lỗi thiết bị/hệ thống': 'Instrument/system fault',
  'Nhiễu/dao động bình thường': 'Normal noise/fluctuation', 'Ứng xử thật – giải thích được': 'Real behaviour – explained', 'Ứng xử thật – chưa giải thích được': 'Real behaviour – unexplained',
  'Đang phân tích…': 'Analysing…', 'Đã kiểm tra chất lượng số liệu (QA)': 'Data quality checked (QA)', 'Đã đối chiếu độc lập (cảm biến lân cận / đo tay / nhật ký)': 'Independently cross-checked (neighbouring sensor / manual reading / log)',
  'Xác nhận lỗi thiết bị/hệ thống': 'Instrument/system fault confirmed', 'Xác nhận nằm trong dao động bình thường': 'Confirmed within normal fluctuation',
  'Xác nhận là ứng xử thật của công trình': 'Confirmed as real structural behaviour', 'Nguyên nhân đã có tài liệu': 'Cause documented', 'Nguyên nhân đang nghiên cứu': 'Cause under investigation',
  'Số đo': 'Readings', 'Đầy đủ': 'Completeness', 'Trung vị': 'Median', 'Xu thế': 'Trend',
  // ---- Báo cáo
  'Đến ngày (bao gồm)': 'To date (inclusive)', 'Từ ngày không được sau Đến ngày.': 'From date cannot be after To date.', 'So sánh với kỳ liền trước': 'Compare with previous period',
  'Tuần bắt đầu Thứ Hai. Kỳ tính theo múi giờ dự án; kỳ chưa kết thúc chỉ tổng hợp đến thời điểm chốt dữ liệu.':
    'Weeks start on Monday. Periods use the project time zone; an unfinished period is summarised up to the data cut-off.',
  'Phạm vi': 'Scope', 'Toàn bộ điểm quan trắc của dự án': 'All monitoring points of the project', 'Chọn điểm': 'Select points', 'Dự án chưa có điểm quan trắc.': 'This project has no monitoring points.',
  'Nội dung': 'Content', '(bắt buộc)': '(required)', '(tùy chọn)': '(optional)', 'Chọn ít nhất một nội dung ngoài Thông tin chung.': 'Select at least one section besides General information.',
  'Mức trình bày': 'Detail level', 'Đang lập bản xem trước…': 'Building preview…', 'Làm mới dữ liệu': 'Refresh data', 'Tên tệp': 'File name', 'Tùy chọn trình bày': 'Layout options',
  'Khổ A3': 'A3 paper', 'Mục lục': 'Table of contents', 'Số trang': 'Page numbers', 'Lựa chọn đã thay đổi – quay lại bước Xem trước để chốt dữ liệu trước khi xuất.': 'Selections changed – go back to Preview to pin the data before exporting.',
  'Quay lại': 'Back', 'Tiếp theo': 'Next', 'Chọn mẫu': 'Choose template', 'Chọn khoảng thời gian': 'Choose period', 'Chọn nội dung': 'Choose content', 'Xem trước': 'Preview',
  'Xuất báo cáo': 'Export report', 'Ngày': 'Day', 'Tuần': 'Week', 'Tháng': 'Month', 'Quý': 'Quarter', 'Năm': 'Year', 'Tùy chọn': 'Custom', 'Ngắn gọn': 'Brief', 'Tiêu chuẩn': 'Standard',
  'Không có dữ liệu (đã kiểm tra)': 'No data (checked)', 'Dữ liệu không đầy đủ': 'Incomplete data', 'Không truy cập được nguồn dữ liệu': 'Data source unavailable',
  'Tạo tệp không thành công': 'File generation failed', 'Tệp rỗng': 'Empty file', 'Từ ngày': 'From date', 'Ngày bất kỳ trong kỳ': 'Any date in the period', 'Đang tạo tệp…': 'Generating file…',
  'Báo cáo tổng hợp quan trắc': 'Monitoring summary report', 'Thông tin chung': 'General information', 'Tổng hợp kết quả quan trắc': 'Monitoring results summary',
  'Biểu đồ quan trắc': 'Monitoring charts', 'Nhận xét và đánh giá': 'Remarks and assessment', 'Cảnh báo và sự kiện': 'Alarms and events', 'Tình trạng thiết bị': 'Device status',
  'Bảng số liệu chi tiết': 'Detailed data table', 'Phụ lục': 'Appendix',
  // ---- Bảo trì
  'Công việc': 'Work', 'Lịch sử': 'History', 'cần thực hiện': 'to do', 'đang thực hiện': 'in progress', 'quá hạn': 'overdue', 'chờ kiểm tra trở lại vận hành': 'awaiting return-to-service check',
  'Việc còn mở': 'Open work', 'Mọi loại': 'All types', 'Mọi hạn': 'Any due date', 'Quá hạn': 'Overdue', 'Đến hạn trong 14 ngày': 'Due within 14 days', 'Kế hoạch định kỳ': 'Recurring plans',
  '+ Tạo công việc': '+ Create work order', 'Không có công việc phù hợp bộ lọc.': 'No work orders match the filter.', 'Mã': 'Code', 'Thiết bị / đối tượng': 'Device / object', 'Hạn': 'Due',
  'Ưu tiên': 'Priority', 'Phụ trách': 'Assignee', 'từ cảnh báo': 'from alarm', 'Mở': 'Open',
  'Quá hạn là thuộc tính của công việc – không làm số liệu thành không hợp lệ và không đóng cảnh báo.': 'Overdue is a property of the work order – it never invalidates data or closes alarms.',
  'Khác (modem, nguồn, cáp, tủ…)': 'Other (modem, power, cable, cabinet…)', 'Tên đối tượng': 'Object name', 'Loại công việc': 'Work type', 'Người phụ trách': 'Assignee',
  'Mục tiêu / lý do': 'Goal / reason', 'Tạo': 'Create', 'Bắt đầu': 'Start', 'Hoàn thành': 'Completed', 'Hủy phiếu': 'Cancel work order', 'Lý do hủy': 'Cancellation reason',
  'Xác nhận hủy': 'Confirm cancellation', '1. Thông tin thực hiện': '1. Execution', 'Người thực hiện': 'Performed by', 'Bắt đầu thực tế': 'Actual start', 'Kết thúc thực tế': 'Actual end',
  'Thao tác đã làm': 'Actions taken', '2. Kiểm tra trước – sau và danh mục': '2. Before/after checks and checklist', 'Hạng mục': 'Item',
  'Giá trị (để trống nếu không đo được)': 'Value (leave blank if not measured)', 'Nguồn / dụng cụ': 'Source / instrument', '+ Thêm số đo': '+ Add reading', 'Mục kiểm tra': 'Check item',
  'Ghi chú': 'Remarks', 'Đạt': 'Pass', 'Không đạt': 'Fail', 'Không áp dụng': 'Not applicable', 'Firmware trước': 'Firmware before', 'Firmware sau': 'Firmware after',
  '3. Ảnh hưởng, kết quả và trở lại vận hành': '3. Impact, result and return to service', 'Số liệu nghi vấn từ': 'Suspect data from', 'đến': 'to', 'Mất giám sát từ': 'Monitoring outage from',
  'Ảnh hưởng zero / baseline / hiệu chuẩn': 'Impact on zero / baseline / calibration', 'Cần tính lại kết quả kỹ thuật (thực hiện tại Hệ số & công thức)': 'Engineering results need recalculation (done in Coefficients & formulas)',
  'Kết quả công việc': 'Work result', 'Trở lại vận hành (đánh giá riêng, không tự đạt khi phiếu hoàn thành)': 'Return to service (assessed separately, not implied by completing the work order)',
  'Hạn chế còn lại': 'Remaining restrictions', 'Lý do sửa phiếu đã hoàn thành': 'Reason for editing a completed work order', '✓ Đã lưu': '✓ Saved', 'Lưu phiếu': 'Save work order',
  'Ảnh': 'Photo', 'Biên bản': 'Minutes', 'Nhật ký': 'Log', 'Chứng chỉ': 'Certificate', 'Dữ liệu': 'Data', 'Tải lên': 'Upload', 'Đối tượng': 'Object', 'Chu kỳ': 'Interval',
  'Nguồn chu kỳ': 'Interval source', 'Hạn tiếp theo': 'Next due', 'Tạo công việc cho kế hoạch đến hạn (14 ngày)': 'Create work orders for plans due (14 days)', 'Thêm kế hoạch': 'Add plan',
  'Khác…': 'Other…', 'Chu kỳ (ngày)': 'Interval (days)', 'Ngày bắt đầu': 'Start date', 'Nguồn của chu kỳ (hướng dẫn hãng, tiêu chuẩn, yêu cầu dự án…)': 'Source of the interval (manufacturer guide, standard, project requirement…)',
  'Chưa có lịch sử.': 'No history yet.', 'Kiểm tra': 'Inspection', 'Bảo dưỡng': 'Maintenance', 'Xác minh lỗi': 'Fault verification', 'Sửa chữa': 'Repair',
  'Xác nhận hiệu chuẩn': 'Calibration check', 'Hiệu chuẩn lại': 'Recalibration', 'Thay thế': 'Replacement', 'Cập nhật firmware': 'Firmware update', 'Phục hồi': 'Recovery',
  'Cần thực hiện': 'To do', 'Đang thực hiện': 'In progress', 'Đã hủy': 'Cancelled', 'Thấp': 'Low', 'Trung bình': 'Medium', 'Cao': 'High', 'Đủ điều kiện': 'Fit for service',
  'Có hạn chế': 'Restricted', 'Chưa đủ': 'Not fit', 'Tìm mã phiếu, thiết bị, serial…': 'Search code, device, serial…', 'Tạo công việc bảo trì': 'Create maintenance work order',
  'Bộ ghi': 'Logger', 'Phiếu bảo trì': 'Work order', 'Đo / kiểm tra trước can thiệp': 'Readings / checks before intervention', 'Đo / xác minh sau can thiệp': 'Readings / verification after intervention',
  'Nguồn đo': 'Measurement source', 'Cấu hình': 'Configuration', 'Chuỗi số liệu sau can thiệp': 'Data series after intervention', 'Kế hoạch bảo trì định kỳ': 'Recurring maintenance plans',
  'Tìm theo serial, thiết bị, điểm, mã phiếu…': 'Search by serial, device, point, work order code…', 'Lắp': 'Installed', 'Tháo': 'Removed', 'Bằng chứng': 'Evidence',
  'Nguồn điện / ắc quy': 'Power supply / battery', 'Đèn trạng thái thiết bị': 'Device status LEDs', 'Kết nối truyền thông': 'Communication link', 'Đọc thử số liệu': 'Test reading',
  'Cáp, đầu nối, chống ẩm': 'Cables, connectors, moisture protection', 'Tủ, khóa, vệ sinh': 'Cabinet, lock, cleaning', 'Mô tả hiện tượng lỗi': 'Fault symptoms',
  'Nguyên nhân xác định': 'Identified cause', 'Biện pháp khắc phục': 'Corrective action', 'Đọc kiểm tra sau khắc phục': 'Check reading after fix', 'Nguồn': 'Source',
  'Đơn vị ': 'Unit', 'Baseline': 'Baseline',
  // ---- Trạm & thiết bị (thiết lập nhanh, trạng thái kết nối)
  '+ Thêm Z-8AI nhanh': '+ Quick add Z-8AI', 'trên máy trạm. Hệ thống chỉ ĐỌC (FC03), không ghi cấu hình vào thiết bị.': 'on the station PC. The system only READS (FC03) and never writes device configuration.',
  'Thông số phải đúng với thiết bị thật – dò bằng': 'Settings must match the real device – detect them with',
  'Đổi phép đo': 'Change measurement', 'Có phép đo đang nhận số liệu từ nhiều kênh cùng lúc (dòng tô màu). Mỗi cảm biến cần một phép đo riêng – bấm "Đổi phép đo" để tách.':
    'A measurement is receiving data from several channels at once (highlighted rows). Each sensor needs its own measurement – click "Change measurement" to split.',
  'Trạng thái kết nối': 'Connection status', 'Chưa có heartbeat của collector cho thiết bị này. Kiểm tra collector đang chạy trên máy trạm và token còn hiệu lực.':
    'No collector heartbeat for this device yet. Check that the collector is running on the station PC and the token is valid.',
  'Kết nối được': 'Connected', 'Tham số': 'Settings', 'Đọc lần cuối': 'Last read', 'Mẫu tốt cuối': 'Last good sample', 'N (gốc)': 'N (raw)', 'Giá trị điện': 'Electrical value',
  'Kiểm tra trực tiếp tại máy trạm (không cần máy chủ):': 'Test directly on the station PC (no server needed):', '. Lịch sử và đồ thị: Menu 07.': '. History and charts: Data.',
  'Hiện tại:': 'Current:', '. Ánh xạ cũ được đóng tại thời điểm "Hiệu lực từ"; số liệu trước đó giữ nguyên.': '. The old mapping ends at "Effective from"; earlier data is kept.',
  'Lý do đổi (bắt buộc – thay đổi số liệu)': 'Reason (required – changes data)', 'Phép đo': 'Measurement', 'Bước cuối – tại máy tính nối Z-8AI': 'Last step – on the computer connected to the Z-8AI',
  'Chạy': 'Run', ', chương trình hỏi token thì dán token dưới đây và Enter. Token': ', paste the token below when asked and press Enter. The token is', 'chỉ hiện một lần': 'shown only once',
  'Dùng collector đã có của dự án – máy trạm đang chạy sẽ tự nhận thiết bị trong vòng 5 phút (hoặc khởi động lại aito-collector).':
    'Uses the project\'s existing collector – the running station picks up the device within 5 minutes (or restart aito-collector).',
  'Số serial (trên tem thiết bị)': 'Serial number (on the device label)', 'Kênh có cảm biến': 'Channels with sensors', 'Kênh không tích = chưa sử dụng (không báo lỗi).': 'Unticked channel = not used (no error).',
  'Cổng COM': 'COM port', 'Địa chỉ slave': 'Slave address', 'Đổi': 'Change', 'Chu kỳ đọc (giây)': 'Poll interval (s)', 'Thông số khác mặc định? Dò tại máy trạm:': 'Non-default settings? Detect on the station PC:',
  'Cổng COM (vd. COM4)': 'COM port (e.g. COM4)', 'Địa chỉ thiết bị (slave ID)': 'Device address (slave ID)', 'Thời gian chờ phản hồi (ms)': 'Response timeout (ms)',
  'Địa chỉ Z-KEY (LAN/VPN)': 'Z-KEY address (LAN/VPN)', 'Cổng TCP': 'TCP port', 'Không có cổng COM trên máy trạm': 'COM port not found on the station PC',
  'Cổng đang bị phần mềm khác giữ': 'Port is held by other software', 'Mất kết nối cổng (rút USB?)': 'Port disconnected (USB unplugged?)', 'Đang chờ thử mở lại cổng': 'Waiting to reopen the port',
  'Xung đột tham số cổng (hai thiết bị cùng bus khác baud/parity)': 'Port settings conflict (two devices on one bus with different baud/parity)',
  'Thiết bị không phản hồi – kiểm baud/parity/slave/dây A-B/nguồn': 'Device not responding – check baud/parity/slave/A-B wiring/power', 'Phản hồi thiếu byte (nhiễu/dây)': 'Incomplete response (noise/wiring)',
  'Sai CRC (nhiễu/sai parity)': 'CRC error (noise/wrong parity)', 'Sai địa chỉ slave': 'Wrong slave address', 'Khung trả lời sai': 'Malformed response', 'Thiết bị báo lỗi Modbus': 'Device returned a Modbus exception',
  'Lỗi I/O cổng': 'Port I/O error', 'Cấu hình kết nối chưa đủ/sai': 'Connection configuration incomplete/invalid', 'Đang dùng – hợp lệ': 'In use – valid', 'Tắt trong thiết bị': 'Disabled in device',
  'Chưa sử dụng (chưa gán cảm biến)': 'Not used (no sensor assigned)', 'Thang đo không hợp lệ': 'Invalid scale', 'MẤT TÍN HIỆU': 'SIGNAL LOST', 'Chưa rõ': 'Unknown',
  'Kiểm tra kết nối': 'Check connection', 'Dòng': 'Current', 'Áp': 'Voltage', 'Hiệu lực từ': 'Effective from', 'Đã thiết lập Z-8AI': 'Z-8AI set up', 'Đã sao chép': 'Copied', 'Sao chép': 'Copy',
  'Thiết lập nhanh': 'Quick setup', 'Truyền thông:': 'Communication:', 'đọc mỗi': 'poll every', 'giây': 's', 'Xong': 'Done', 'Kênh tín hiệu': 'Signal channel',
  'Khai báo cảm biến': 'Register sensor', 'Đổi hồ sơ cảm biến': 'Change sensor profile', 'Tiếng Việt': 'Vietnamese',
  // ---- mảnh câu (React tách câu có biểu thức chèn giữa thành nhiều nút chữ)
  '· tự làm mới mỗi 30 giây': '· auto-refresh every 30 s', '⚠ Cảnh báo đang hoạt động (': '⚠ Active alarms (', '(ngưỡng': '(threshold', '· kênh': '· channel', 'Vượt': 'Exceeds',
  ') · lớn nhất': ') · peak', '(hệ thống phát hiện': '(detected by system', 'Phiên bản': 'Revision', '· phiên bản': '· revision', 'từ': 'from',
  'Lưu sẽ tạo phiên bản': 'Saving creates revision', '; phiên bản cũ kết thúc từ bây giờ, cảnh báo đã có giữ nguyên lịch sử.': '; the old one ends now, existing alarms keep their history.',
  'số đo (': 'readings (', 'đưa vào phân tích)': 'analysed)', 'đầy đủ theo chu kỳ': 'complete vs. schedule', 'Xu thế:': 'Trend:', 'cặp,': 'pairs,', 'ngày)': 'days)',
  '· nhỏ nhất': '· min', '· lớn nhất': '· max', 'Kiểm định xu thế Mann–Kendall:': 'Mann–Kendall trend test:', 'Phiên': 'Run', '· số liệu tới': '· data up to',
  '· xuất': '· exports', 'Số liệu đến': 'Data up to', '· chốt dữ liệu lúc': '· data pinned at', '· đã cắt ở 20.000 điểm': '· truncated at 20,000 points',
  '(hết kỳ)': '(period complete)', '· kỳ chưa kết thúc': '· period not finished', '· tạo từ cảnh báo (cảnh báo giữ nguyên)': '· created from alarm (alarm unchanged)',
  'Hiển thị': 'Showing', '– lọc để thu hẹp.': '– filter to narrow down.', '· ưu tiên': '· priority', '· hạn': '· due', 'Bằng chứng (': 'Evidence (', 'Nhật ký (': 'Log (',
  'ngày': 'days', 'cảm biến': 'sensor', 'tại điểm': 'at point', '(cùng đại lượng': '(same quantity as', ', đọc mỗi': ', poll every', 'giây.': 's.',
  'Kênh Loại': 'Channel Type',
}

/** Câu có số/biến chèn giữa. */
const P: [RegExp, (...m: string[]) => string][] = [
  [/^(\d+) số đo · (\d+) khoảng thiếu · (\d+) điểm không đưa vào phân tích \(nghi vấn\/không hợp lệ\/trùng\/xung đột\)(.*)$/, (_, a, b, c, t) => `${a} readings · ${b} gaps · ${c} points excluded from analysis (suspect/invalid/duplicate/conflict)${t ? ' · truncated at 20,000 points' : ''}`],
  [/^Hết vượt (.+)$/, (_, t) => `Cleared ${t}`], [/^Đã hết vượt lúc (.+)$/, (_, t) => `Cleared at ${t}`],
  [/^Đoạn (\d+) \(tách tại thay đổi hiệu chuẩn\/zero\/ánh xạ\) ·$/, (_, n) => `Segment ${n} (split at calibration/zero/mapping change) ·`],
  [/^chưa đánh giá – (.+)$/, (_, r) => `not evaluated – ${r}`],
  [/^Kết luận – (\S+(?: \S+)*?) (\d.*)$/, (_, k, t) => `Conclusion – ${D[k] ?? k} ${t}`],
  [/^Lý do hủy: (.+)$/, (_, r) => `Cancellation reason: ${r}`], [/^· Lý do hủy: (.+)$/, (_, r) => `· Cancellation reason: ${r}`],
  [/^Đổi phép đo – kênh (.*)$/, (_, r) => `Change measurement – channel ${r}`],
  [/^(.+) – (Kiểm tra|Bảo dưỡng|Xác minh lỗi|Sửa chữa|Xác nhận hiệu chuẩn|Hiệu chuẩn lại|Thay thế|Cập nhật firmware|Phục hồi)$/, (_, c, k) => `${c} – ${D[k]}`],
  [/^Định kỳ (\d+) ngày – (.+)$/, (_, n, s) => `Every ${n} days – ${s}`],
  [/^Thêm Seneca Z-8AI – dự án (.+)$/, (_, p) => `Add Seneca Z-8AI – project ${p}`],
  [/^Phân tích (.+)$/, (_, c) => `Analyse ${c}`],
  [/^Ngưỡng cảnh báo – (.+)$/, (_, c) => `Alarm threshold – ${c}`],
  [/^Bỏ ngưỡng – (.+)$/, (_, c) => `Remove threshold – ${c}`],
  [/^Mức (Vàng|Đỏ)$/, (_, l) => `Level ${l === 'Vàng' ? 'Yellow' : 'Red'}`],
  [/^Vượt (.+)$/, (_, l) => `Exceeds ${D[l] ?? l}`],
  [/^Đang vượt (.+)$/, (_, l) => `Exceeding ${D[l] ?? l}`],
  [/^(\d+) giây trước$/, (_, n) => `${n} s ago`], [/^(\d+) phút trước$/, (_, n) => `${n} min ago`], [/^(\d+) giờ trước$/, (_, n) => `${n} h ago`], [/^(\d+) ngày trước$/, (_, n) => `${n} d ago`],
  [/^Cập nhật (.+) · tự làm mới mỗi 30 giây$/, (_, t) => `Updated ${t} · auto-refresh every 30 s`],
  [/^⚠ Cảnh báo đang hoạt động \((\d+)\)$/, (_, n) => `⚠ Active alarms (${n})`],
  [/^Hiển thị (\d+)\/(\d+) – lọc để thu hẹp\.$/, (_, a, b) => `Showing ${a}/${b} – filter to narrow down.`],
  [/^Đã tạo (\d+) công việc đến hạn trong 14 ngày \(không tạo trùng\)\.$/, (_, n) => `Created ${n} work orders due within 14 days (no duplicates).`],
  [/^Đã tạo (.+) \((\d+) KB\)\.$/, (_, f, k) => `Created ${f} (${k} KB).`],
  [/^(\d+) ngày$/, (_, n) => `${n} days`],
  [/^(Lần gần nhất|Ngày bắt đầu) \+ (\d+) ngày$/, (_, a, n) => `${a === 'Lần gần nhất' ? 'Last done' : 'Start date'} + ${n} days`],
  [/^số đo \((\d+) đưa vào phân tích\)$/, (_, n) => `readings (${n} analysed)`],
  [/^đầy đủ theo chu kỳ (\d+) s$/, (_, n) => `complete vs. ${n} s schedule`],
  [/^Đoạn (\d+) \(tách tại thay đổi hiệu chuẩn\/zero\/ánh xạ\) · $/, (_, n) => `Segment ${n} (split at calibration/zero/mapping change) · `],
  [/^Xu thế: (.+) (.+)\/ngày$/, (_, v, u) => `Trend: ${v} ${u}/day`],
  [/^\(Theil–Sen, (\d+) cặp, (.+) ngày\)$/, (_, n, d) => `(Theil–Sen, ${n} pairs, ${d} days)`],
  [/^TẠM THỜI – chuỗi ngắn, chưa bao phủ chu kỳ mùa\/vận hành$/, () => 'PROVISIONAL – short series, does not cover seasonal/operational cycles'],
  [/^Số liệu đến (.+?)( \(hết kỳ\)| · kỳ chưa kết thúc) · chốt dữ liệu lúc (.+)$/, (_, a, c, b) => `Data up to ${a}${c.includes('hết') ? ' (period complete)' : ' · period not finished'} · data pinned at ${b}`],
  [/^Đã xem$/, () => 'Read'],
  [/^Phiên bản (\d+)$/, (_, n) => `Revision ${n}`],
  [/^ · phiên bản (\d+) từ (.+)$/, (_, n, d) => ` · revision ${n} from ${d}`],
  [/^Lưu sẽ tạo phiên bản (\d+); phiên bản cũ kết thúc từ bây giờ, cảnh báo đã có giữ nguyên lịch sử\.$/, (_, n) => `Saving creates revision ${n}; the old one ends now, existing alarms keep their history.`],
]

function translate(text: string): string | null {
  if (!VI.test(text)) return null
  const lead = /^\s*/.exec(text)![0], trail = /\s*$/.exec(text)![0]
  const core = text.trim()
  const hit = D[core]
  if (hit !== undefined) return lead + hit + trail
  for (const [re, fn] of P) { const m = re.exec(core); if (m) return lead + fn(...m) + trail }
  return null
}

const SKIP = new Set(['SCRIPT', 'STYLE', 'TEXTAREA', 'INPUT', 'CODE', 'PRE'])
function skipped(el: Element | null): boolean {
  for (let e = el; e; e = e.parentElement) {
    if (SKIP.has(e.tagName) || e.classList.contains('mono') || e.classList.contains('notranslate') || e.getAttribute('translate') === 'no') return true
  }
  return false
}
function doText(n: Text) { if (!skipped(n.parentElement)) { const t = translate(n.nodeValue ?? ''); if (t !== null && t !== n.nodeValue) n.nodeValue = t } }
function doAttrs(el: Element) {
  for (const a of ['placeholder', 'title', 'aria-label']) {
    const v = el.getAttribute(a)
    if (v) { const t = translate(v); if (t !== null) el.setAttribute(a, t) }
  }
}
function walk(root: Node) {
  if (root.nodeType === Node.TEXT_NODE) { doText(root as Text); return }
  if (root.nodeType !== Node.ELEMENT_NODE) return
  const el = root as Element
  if (SKIP.has(el.tagName) && el.tagName !== 'INPUT' && el.tagName !== 'TEXTAREA') return
  doAttrs(el)
  const it = document.createTreeWalker(el, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT)
  for (let n = it.nextNode(); n; n = it.nextNode()) {
    if (n.nodeType === Node.TEXT_NODE) doText(n as Text); else doAttrs(n as Element)
  }
}

let observer: MutationObserver | null = null
/** Bật/tắt lớp dịch theo ngôn ngữ. */
export function setAutoTranslate(lang: string) {
  observer?.disconnect(); observer = null
  if (lang !== 'en' || typeof MutationObserver === 'undefined') return
  walk(document.body)
  observer = new MutationObserver(ms => {
    for (const m of ms) {
      if (m.type === 'characterData') doText(m.target as Text)
      else if (m.type === 'attributes') doAttrs(m.target as Element)
      else m.addedNodes.forEach(walk)
    }
  })
  observer.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['placeholder', 'title', 'aria-label'] })
}
