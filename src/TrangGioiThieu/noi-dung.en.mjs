// WEB-12 (AITOGY-GSM-WEB-R01): bản TIẾNG ANH các trang công khai – LỜI EN DO CHỦ DỰ ÁN CẤP (mục 0: «chờ chủ dự án duyệt bản VI, lời EN do
// chủ dự án cấp»). Khuôn này có đúng các khóa của bản VI (noi-dung.mjs + nhan-giao-dien.mjs), mọi chuỗi để trống. Khi ĐỦ mọi chuỗi,
// lần build sau tự sinh /en/…, hreflang và nút chuyển ngôn ngữ; còn thiếu một chuỗi thì chưa sinh trang EN nào. Khóa «_…» giữ nguyên.
export const EN = {
  CHAN_TRANG: {
    hotline: '',
    _tel: 'tel:+84867751331',
    email: '',
    diaChi: '',
    dieuKhoan: '',
    baoMat: '',
    banQuyen: ''
  },
  DICH_VU: {
    moTrang: '',
    truongHop: [
      {
        ten: '',
        cau: [
          '',
          ''
        ]
      },
      {
        ten: '',
        cau: [
          '',
          ''
        ]
      }
    ],
    quyTrinh: [
      '',
      '',
      '',
      '',
      ''
    ],
    gia: '',
    nutBaoGia: ''
  },
  LIEN_HE: {
    formA: {
      tieuDe: '',
      nhan: [
        '',
        '',
        '',
        '',
        '',
        '',
        ''
      ],
      congTrinh: [
        {
          _v: 'dap-ho-chua',
          nhan: ''
        },
        {
          _v: 'nen-dap',
          nhan: ''
        },
        {
          _v: 'bon-chua',
          nhan: ''
        },
        {
          _v: 'khac',
          nhan: ''
        }
      ],
      nutGui: ''
    },
    formB: {
      tieuDe: '',
      nhan: [
        '',
        '',
        '',
        '',
        '',
        ''
      ],
      nutGui: ''
    },
    camKet: ''
  },
  META: {
    '/': {
      title: '',
      description: ''
    },
    '/thiet-bi': {
      title: '',
      description: ''
    },
    '/dich-vu': {
      title: '',
      description: ''
    },
    '/lien-he': {
      title: '',
      description: ''
    }
  },
  NHAN_MUC_3: {
    dongY: '',
    banThao: ''
  },
  THIET_BI: {
    moTrang: [
      '',
      ''
    ],
    daKetNoi: {
      thietBi: '',
      camBienNhan: '',
      camBien: ''
    },
    duongTruyen: [
      {
        ten: '',
        mo: ''
      },
      {
        ten: '',
        mo: ''
      }
    ],
    ngoaiDanhSach: [
      '',
      ''
    ],
    nutGui: ''
  },
  TRANG_CHU: {
    cauChinh: '',
    cauPhu: '',
    cta: [
      '',
      '',
      ''
    ],
    khoi: [
      {
        tieuDe: '',
        cau: [
          '',
          ''
        ],
        _anh: 'tong-quan'
      },
      {
        tieuDe: '',
        cau: [
          '',
          ''
        ],
        _anh: 'canh-bao'
      },
      {
        tieuDe: '',
        cau: [
          '',
          ''
        ],
        _anh: 'du-lieu'
      },
      {
        tieuDe: '',
        cau: [
          '',
          ''
        ],
        _anh: 'bao-cao'
      }
    ],
    dongMay: [
      '',
      '',
      '',
      ''
    ],
    aitogy: [
      '',
      '',
      ''
    ]
  },
  NHAN: {
    dangNhap: '',
    menuChinh: '',
    thietBi: '',
    dichVu: '',
    lienHe: '',
    toolsMienPhi: '',
    dungThuTools: '',
    aitogy: '',
    hoSoNangLuc: '',
    daKetNoi: '',
    haiDuongTruyen: '',
    quyTrinh: '',
    gia: '',
    duLieuThu: '',
    anhManHinh: '',
    dieuKhoanTieuDe: '',
    baoMatTieuDe: '',
    guiOk: '',
    guiLoi: ''
  }
}
