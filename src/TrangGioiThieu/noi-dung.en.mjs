// WEB-12 (AITOGY-GSM-WEB-R01): bản TIẾNG ANH các trang công khai. Ngày 21/12/2026 chủ dự án giao «tự dịch sang tiếng Anh luôn» →
// lời EN dưới đây do phiên AI dịch từ bản VI (noi-dung.mjs + nhan-giao-dien.mjs), cùng khóa, cùng thứ tự. Đổi chữ VI thì sửa cả bản này
// (kiem-thu/tieng-anh.test.mjs kiểm khuôn khóa trùng nhau và đủ lời). Khóa «_…» là siêu dữ liệu, giữ nguyên.
export const EN = {
  CHAN_TRANG: {
    hotline: 'Hotline +84 867 751 331',
    _tel: 'tel:+84867751331',
    email: 'aitogycoltd@gmail.com',
    diaChi: 'Aitogy Co., Ltd — Yen Mo, Ninh Binh, Vietnam',
    dieuKhoan: 'Terms of use',
    baoMat: 'Data privacy',
    banQuyen: '© 2026 Aitogy Co., Ltd'
  },
  DICH_VU: {
    moTrang: 'Choose one of two ways to use AitoGSM.',
    truongHop: [
      {
        ten: 'Option 1 — AITOGY full service',
        cau: [
          'AITOGY supplies the instruments, installs them, operates the monitoring and prepares the reports.',
          'Web viewing is free of charge — viewer accounts for the owner and the project management unit are included in the service.'
        ]
      },
      {
        ten: 'Option 2 — You install your own instruments',
        cau: [
          'for organisations that already own instruments and operate them themselves, and only send data to AitoGSM for tracking, alarms and reports.',
          'In this case a platform usage fee applies.'
        ]
      }
    ],
    quyTrinh: [
      'Receive your requirements and instrument list',
      'Propose a configuration and quotation',
      'Install, connect and commission each channel',
      'Operate, track and raise alarms',
      'Periodic reports and handover of records'
    ],
    gia: 'Every project differs in channel count, site conditions and scope of work, so AITOGY quotes each project individually.',
    nutBaoGia: 'Get a service quotation'
  },
  LIEN_HE: {
    formA: {
      tieuDe: 'Book a demo',
      nhan: [
        'Full name*',
        'Phone number*',
        'Email',
        'Organisation',
        'Structure of interest',
        'Preferred time',
        'Message'
      ],
      congTrinh: [
        {
          _v: 'dap-ho-chua',
          nhan: 'dam/reservoir'
        },
        {
          _v: 'nen-dap',
          nhan: 'embankment'
        },
        {
          _v: 'bon-chua',
          nhan: 'storage tank'
        },
        {
          _v: 'khac',
          nhan: 'other'
        }
      ],
      nutGui: 'Book a demo'
    },
    formB: {
      tieuDe: 'Send your instrument list / get a quotation',
      nhan: [
        'Full name*',
        'Phone number*',
        'Email',
        'Organisation',
        'Instrument list file (Excel/PDF/image, max. 5 MB)',
        'Message'
      ],
      nutGui: 'Send instrument list'
    },
    camKet: 'AITOGY uses this information only to contact you for consultation and never shares it with third parties.'
  },
  META: {
    '/': {
      title: 'AitoGSM — Web-based structural monitoring platform',
      description: 'Monitor dams, reservoirs and structures on one website: data arrives automatically, every alarm has an owner, periodic PDF/Word reports. By AITOGY.'
    },
    '/thiet-bi': {
      title: 'AitoGSM compatible instruments',
      description: 'AitoGSM reads ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU and Seneca Z-8AI, via an RS-485 site data collector or a 4G gateway.'
    },
    '/dich-vu': {
      title: 'Services and pricing — AitoGSM',
      description: 'Hire AITOGY to install and monitor: web viewing is free. Install your own instruments: a platform fee applies. Quoted per project.'
    },
    '/lien-he': {
      title: 'Contact AITOGY — Book an AitoGSM demo',
      description: 'Book a demo or send your instrument list for a quotation. Hotline +84 867 751 331.'
    }
  },
  NHAN_MUC_3: {
    dongY: 'I agree that AITOGY may store and use the information above to contact me for consultation',
    banThao: 'Draft — under legal review'
  },
  THIET_BI: {
    moTrang: [
      'The instruments you already have can most likely be used straight away.',
      'AitoGSM is designed to read many datalogger brands on one website.'
    ],
    daKetNoi: {
      thietBi: 'All vibrating wire and analog sensors.',
      camBienNhan: 'Sensors',
      camBien: 'All manufacturers worldwide.'
    },
    duongTruyen: [
      {
        ten: 'AitoGSM site data collector',
        mo: 'a Windows PC reading RS-485, installs itself as a service, restarts automatically after power loss and buffers data when the network is down'
      },
      {
        ten: '4G gateway',
        mo: 'sends encrypted MQTT to the server'
      }
    ],
    ngoaiDanhSach: [
      'Your instrument is not on the list?',
      'Send us its protocol documentation and AITOGY engineers will assess whether it can be connected.'
    ],
    nutGui: 'Send instrument documents'
  },
  TRANG_CHU: {
    cauChinh: 'Know early. Decide right. With evidence.',
    cauPhu: 'AitoGSM — AITOGY’s web-based structural monitoring platform: one website for your entire monitoring system.',
    cta: [
      'Try Tools for free',
      'Book a demo',
      'Send instrument list'
    ],
    khoi: [
      {
        tieuDe: 'Open one screen, see the whole structure.',
        cau: [
          'The Overview and Map colour every monitoring point by alarm level.',
          'Sensors with no new reading for more than 3 cycles are flagged «Late / disconnected» and never mixed with normal data.'
        ],
        _anh: 'tong-quan'
      },
      {
        tieuDe: 'No alarm goes unanswered.',
        cau: [
          'Every alarm has an assignee and a response deadline; when overdue it escalates automatically.',
          'Dam safety events are sent by Email and Telegram.'
        ],
        _anh: 'canh-bao'
      },
      {
        tieuDe: 'Keep the instruments you bought, stop copying numbers.',
        cau: [
          'AitoGSM reads ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU and Seneca Z-8AI directly and computes using each manufacturer’s calibration sheet.',
          'Data arrives automatically — no more hand-copying into Excel.'
        ],
        _anh: 'du-lieu'
      },
      {
        tieuDe: 'Periodic reports done right on the website.',
        cau: [
          'Choose the period and the points, preview, then export to PDF or Word — in Vietnamese, English or bilingual.',
          'Drafts are approved by a reviewer before release; original readings are never deleted.'
        ],
        _anh: 'bao-cao'
      }
    ],
    dongMay: [
      'ACE ADL-200A',
      'Huasi DCT20S',
      'Geositer VW-RTU',
      'Seneca Z-8AI'
    ],
    aitogy: [
      'AitoGSM is built and operated by AITOGY — a survey and structural monitoring company working in Vietnam and Laos.',
      'Our geotechnical, surveying and geophysical engineers use this same platform on our own monitoring contracts.',
      'You work directly with engineers.'
    ]
  },
  NHAN: {
    dangNhap: 'Sign in',
    menuChinh: 'Main menu',
    thietBi: 'Compatible instruments',
    dichVu: 'Services and pricing',
    lienHe: 'Contact',
    toolsMienPhi: 'Free Tools',
    dungThuTools: 'Try Tools',
    aitogy: 'AITOGY',
    hoSoNangLuc: 'Company profile',
    daKetNoi: 'Connected and verified',
    haiDuongTruyen: '2 data transmission paths',
    quyTrinh: 'Service process',
    gia: 'Pricing',
    duLieuThu: 'Sample data',
    anhManHinh: 'AitoGSM screenshot',
    dieuKhoanTieuDe: 'Terms of use — AitoGSM',
    baoMatTieuDe: 'Data privacy — AitoGSM',
    guiOk: 'Sent.',
    guiLoi: 'Could not send.',
    zaloQr: 'Scan to chat with AITOGY engineers on Zalo',
    zaloMo: 'Chat on Zalo',
    zaloAnh: 'AITOGY Zalo QR code'
  }
}
