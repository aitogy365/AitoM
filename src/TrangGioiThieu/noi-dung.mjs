// Chữ hiển thị của trang giới thiệu – NGUYÊN VĂN mục 5 của AITOGY-GSM-WEB-R01 (tai-lieu/website/…v1_0.md).
// Không tự thêm lời hứa, con số, tên khách hàng. Kiểm thử kiem-thu/noi-dung.test.mjs đối chiếu từng chuỗi ở đây với mục 5
// (khóa bắt đầu bằng «_» là siêu dữ liệu – đường dẫn, mã – không phải chữ hiển thị).

/** 5.1 Trang chủ / */
export const TRANG_CHU = {
  cauChinh: 'Biết sớm. Quyết đúng. Có bằng chứng.',
  cauPhu: 'AitoGSM — nền tảng quan trắc công trình trên web của AITOGY: một website cho cả hệ thống quan trắc.',
  cta: ['Dùng thử Tools miễn phí', 'Đặt lịch xem trình diễn', 'Gửi danh sách thiết bị'],
  khoi: [
    {
      tieuDe: 'Mở một màn hình, biết cả công trình.',
      cau: ['Tổng quan và Bản đồ tô màu từng điểm đo theo mức cảnh báo.',
        'Cảm biến quá 3 chu kỳ không có số mới được đánh dấu «Trễ / mất kết nối», không lẫn vào số liệu bình thường.'],
      _anh: 'tong-quan',
    },
    {
      tieuDe: 'Không cảnh báo nào rơi vào im lặng.',
      cau: ['Mỗi cảnh báo có người tiếp nhận và hạn xử lý; quá hạn thì tự chuyển bậc.', 'Sự kiện an toàn đập gửi qua Email và Telegram.'],
      _anh: 'canh-bao',
    },
    {
      tieuDe: 'Giữ thiết bị đã mua, bỏ việc chép số.',
      cau: ['AitoGSM đọc trực tiếp ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU, Seneca Z-8AI và tính theo đúng phiếu hiệu chuẩn của hãng.',
        'Số liệu tự về, không chép tay sang Excel.'],
      _anh: 'du-lieu',
    },
    {
      tieuDe: 'Báo cáo kỳ xong ngay trên website.',
      cau: ['Chọn kỳ, chọn điểm, xem trước rồi xuất PDF hoặc Word, tiếng Việt, tiếng Anh hoặc song ngữ.',
        'Bản nháp có người duyệt trước khi phát hành; số liệu gốc không bao giờ bị xóa.'],
      _anh: 'bao-cao',
    },
  ],
  /** Dòng máy cho dải «Thiết bị tương thích» rút gọn – lấy từ Khối 3. */
  dongMay: ['ACE ADL-200A', 'Huasi DCT20S', 'Geositer VW-RTU', 'Seneca Z-8AI'],
  aitogy: [
    'AitoGSM do AITOGY — đơn vị khảo sát và quan trắc công trình tại Việt Nam và Lào — xây dựng và vận hành.',
    'Đội ngũ kỹ sư địa kỹ thuật, trắc địa và địa vật lý của chúng tôi dùng chính nền tảng này trong các hợp đồng quan trắc.',
    'Anh chị làm việc trực tiếp với kỹ sư, bằng tiếng Việt.',
  ],
}

/** 5.1 Chân trang (mọi trang). Email theo W-QĐ-04 (chủ dự án chốt 20/12/2026). */
export const CHAN_TRANG = {
  hotline: 'Hotline +84 867 751 331',
  _tel: 'tel:+84867751331',
  email: 'aitogycoltd@gmail.com', // W-QĐ-04 chủ dự án chốt 20/12/2026 (tài liệu ghi «aitlgycoltd» – gõ nhầm)
  diaChi: 'Aitogy Co., Ltd — Yên Mô, Ninh Bình',
  dieuKhoan: 'Điều khoản sử dụng',
  baoMat: 'Bảo mật dữ liệu',
  banQuyen: '© 2026 Aitogy Co., Ltd',
}

/**
 * 5.2 Trang /thiet-bi. Bảng «Đang phát triển» (mục 3) CHƯA CÓ nội dung ở mục 5.2 → chưa hiện (CHỜ CHỦ DỰ ÁN).
 * Lưu ý: câu «Tất cả các hãng trên toàn cầu» lệch với mục 4 («chỉ nói đúng danh sách») – giữ nguyên văn, CHỜ CHỦ DỰ ÁN quyết.
 */
export const THIET_BI = {
  moTrang: ['Thiết bị anh chị đang có nhiều khả năng dùng được ngay.', 'AitoGSM được thiết kế để đọc nhiều hãng datalogger trên cùng một website.'],
  daKetNoi: { thietBi: 'Tất cả các cảm biến dây rung và Analog.', camBienNhan: 'Cảm biến', camBien: 'Tất cả các hãng trên toàn cầu.' },
  duongTruyen: [
    { ten: 'Máy thu thập AitoGSM tại công trường', mo: 'máy tính Windows đọc RS-485, tự cài dịch vụ, tự chạy lại sau mất điện, đệm số liệu khi mất mạng' },
    { ten: 'Gateway 4G', mo: 'gửi MQTT có mã hóa về máy chủ' },
  ],
  ngoaiDanhSach: ['Thiết bị của anh chị không có trong danh sách?', 'Gửi tài liệu giao thức để kỹ sư AITOGY đánh giá khả năng kết nối.'],
  nutGui: 'Gửi tài liệu thiết bị',
}

/** 5.3 Trang /dich-vu. Cam kết phản hồi theo W-QĐ-06 – CHỜ CHỦ DỰ ÁN (chưa hiện). */
export const DICH_VU = {
  moTrang: 'Anh chị chọn một trong hai cách dùng AitoGSM.',
  truongHop: [
    { ten: 'Trường hợp 1 — Thuê AITOGY trọn gói',
      cau: ['AITOGY cung cấp thiết bị, lắp đặt, vận hành quan trắc và lập báo cáo.',
        'Xem trên web không tính phí — tài khoản xem cho chủ đầu tư và ban quản lý nằm trong dịch vụ.'] },
    { ten: 'Trường hợp 2 — Anh chị tự lắp thiết bị',
      cau: ['đơn vị đã có thiết bị và tự vận hành, chỉ đưa dữ liệu lên AitoGSM để theo dõi, cảnh báo và báo cáo.',
        'Trường hợp này tính phí sử dụng nền tảng.'] },
  ],
  quyTrinh: ['Tiếp nhận nhu cầu và danh sách thiết bị', 'Đề xuất cấu hình và báo giá', 'Lắp đặt, kết nối, nghiệm thu kênh đo',
    'Vận hành, theo dõi, cảnh báo', 'Báo cáo kỳ và bàn giao hồ sơ'],
  gia: 'Mỗi công trình khác nhau về số kênh, điều kiện hiện trường và phạm vi công việc, vì vậy AITOGY báo giá theo từng công trình.',
  nutBaoGia: 'Nhận báo giá dịch vụ',
}

/** 5.4 Trang /lien-he – nhãn biểu mẫu. Nút gửi dùng đúng nhãn CTA của 5.1. */
export const LIEN_HE = {
  formA: {
    tieuDe: 'Đặt lịch xem trình diễn',
    nhan: ['Họ tên*', 'Số điện thoại*', 'Email', 'Đơn vị', 'Công trình quan tâm', 'Thời gian mong muốn', 'Lời nhắn'],
    congTrinh: [{ _v: 'dap-ho-chua', nhan: 'đập/hồ chứa' }, { _v: 'nen-dap', nhan: 'nền đắp' }, { _v: 'bon-chua', nhan: 'bồn chứa' }, { _v: 'khac', nhan: 'khác' }],
    nutGui: 'Đặt lịch xem trình diễn',
  },
  formB: {
    tieuDe: 'Gửi danh sách thiết bị / nhận báo giá',
    nhan: ['Họ tên*', 'Số điện thoại*', 'Email', 'Đơn vị', 'Tệp danh sách thiết bị (Excel/PDF/ảnh, tối đa 5 MB)', 'Lời nhắn'],
    nutGui: 'Gửi danh sách thiết bị',
  },
  camKet: 'AITOGY chỉ dùng thông tin này để liên hệ tư vấn, không chia sẻ cho bên thứ ba.',
}

/** Nhãn cho sẵn ở MỤC 3 của yêu cầu (không có ở mục 5) – kiểm thử đối chiếu với mục 3. */
export const NHAN_MUC_3 = {
  /** WEB-05: ô đồng ý – bắt buộc tick. */
  dongY: 'Tôi đồng ý cho AITOGY lưu và dùng thông tin trên để liên hệ tư vấn',
  /** WEB-06: nhãn đầu trang pháp lý cho đến khi luật sư duyệt. */
  banThao: 'Bản thảo — đang được rà soát pháp lý',
}

/** 5.6 Meta từng trang (title ≤ 60, description ≤ 160 ký tự – kiem-thu/seo.test.mjs). Dùng cho <title>, description, OG. */
export const META = {
  '/': { title: 'AitoGSM — Nền tảng quan trắc công trình trên web',
    description: 'Theo dõi đập, hồ chứa và công trình trên một website: dữ liệu tự về, cảnh báo có người nhận, báo cáo kỳ PDF/Word. Của AITOGY, Việt Nam.' },
  '/thiet-bi': { title: 'Thiết bị tương thích AitoGSM',
    description: 'AitoGSM đọc ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU, Seneca Z-8AI; truyền qua máy thu thập RS-485 hoặc gateway 4G.' },
  '/dich-vu': { title: 'Dịch vụ và chi phí — AitoGSM',
    description: 'Thuê AITOGY lắp đặt và quan trắc: xem web không tính phí. Tự lắp thiết bị: tính phí nền tảng. Báo giá theo công trình.' },
  '/lien-he': { title: 'Liên hệ AITOGY — Đặt lịch trình diễn AitoGSM',
    description: 'Đặt lịch xem trình diễn hoặc gửi danh sách thiết bị để nhận báo giá. Hotline +84 867 751 331.' },
}
