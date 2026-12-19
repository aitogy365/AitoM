"""
Trích ký hiệu thiết bị quan trắc từ TCVN 8215:2009 – Phụ lục B (trang 34) thành thư viện SVG cho AitoGSM.
Lấy ĐÚNG nét vector của tiêu chuẩn (không vẽ lại), chuẩn hóa từng ô về khung 48 × 48 (giữ tỷ lệ, căn giữa).
Cách chạy: python -I cong-cu/ky-hieu/trich-tcvn8215.py "<tệp PDF>" src/GiaoDien/AitoGSM.Web/src/kyhieu-tcvn8215.ts
"""
import json, sys, pymupdf
sys.stdout.reconfigure(encoding="utf-8")

src, out = sys.argv[1], sys.argv[2]
page = pymupdf.open(src)[33]
ROWS = [156, 194, 231, 269, 306, 344, 381, 419, 456, 493, 531, 568, 606, 643, 681, 718, 756]   # biên hàng (pt)
COLS = {'elev': (266, 359), 'plan': (359, 452), 'side': (452, 538)}                              # Mặt đứng · Mặt bằng · Mặt cạnh
SYM = [  # mã · tên (vi) · tên (en) – đúng thứ tự Phụ lục B
    ('M.M', 'Mốc đo lún mặt', 'Surface settlement monument'),
    ('M.S', 'Mốc đo lún sâu', 'Deep settlement monument'),
    ('M.N', 'Mốc ngắm đo chuyển vị ngang', 'Horizontal displacement target'),
    ('Hn', 'Thiết bị hầm đo chuyển vị ngang', 'Plumb-line shaft (horizontal displacement)'),
    ('Kh', 'Thiết bị đo khe hở', 'Joint / crack meter'),
    ('BH', 'Thiết bị đo đường bão hoà', 'Phreatic line (standpipe) gauge'),
    ('AKT', 'Áp kế đo áp lực nước thấm', 'Seepage pressure piezometer'),
    ('AKĐ', 'Áp kế đo áp lực đất', 'Earth pressure cell'),
    ('AKRO', 'Áp kế đo áp lực kẽ rỗng', 'Pore pressure piezometer'),
    ('AKCT', 'Áp kế đo áp lực cốt thép', 'Rebar stress meter'),
    ('NKB', 'Nhiệt kế đo nhiệt độ của bê tông', 'Concrete thermometer'),
    ('AKB1', 'Thiết bị đo ứng suất trong bê tông loại đơn', 'Concrete strain gauge – single'),
    ('AKB2', 'Thiết bị đo ứng suất trong bê tông loại kép 2', 'Concrete strain gauge – 2-way'),
    ('AKB3', 'Thiết bị đo ứng suất trong bê tông loại kép 3', 'Concrete strain gauge – 3-way'),
    ('AKĐO', 'Thiết bị đo áp lực mạch động', 'Fluctuating pressure transducer'),
    ('AKR', 'Thiết bị đo rung động do mạch động', 'Vibration (flow-induced) sensor'),
]
PAD = 0.6  # bỏ nét lưới bảng ở mép ô

def cell_items(x0, y0, x1, y1):
    res = []
    for g in page.get_drawings():
        for it in g['items']:
            pts = [it[1], it[2]] if it[0] == 'l' else ([it[1].tl, it[1].br] if it[0] == 're' else list(it[1]))
            xs, ys = [q.x for q in pts], [q.y for q in pts]
            if min(xs) < x0 + PAD or max(xs) > x1 - PAD or min(ys) < y0 + PAD or max(ys) > y1 - PAD: continue
            if it[0] == 're' and (it[1].width < 1.2 and it[1].height > 20 or it[1].height < 1.2 and it[1].width > 60): continue  # mảnh lưới
            res.append((it, bool(g.get('fill')) and g.get('type') in ('f', 'fs')))
    return res

def to_svg(items):
    xs, ys = [], []
    for it, _ in items:
        pts = [it[1], it[2]] if it[0] == 'l' else ([it[1].tl, it[1].br] if it[0] == 're' else list(it[1]))
        xs += [q.x for q in pts]; ys += [q.y for q in pts]
    if not xs: return {'d': '', 'fill': ''}
    bx0, by0, bx1, by1 = min(xs), min(ys), max(xs), max(ys)
    s = 40 / max(bx1 - bx0, by1 - by0, 1e-6)
    ox, oy = 24 - (bx0 + bx1) / 2 * s, 24 - (by0 + by1) / 2 * s
    P = lambda q: f'{q.x * s + ox:.2f} {q.y * s + oy:.2f}'
    stroke, fill = [], []
    for it, filled in items:
        if it[0] == 'l': seg = f'M{P(it[1])}L{P(it[2])}'
        elif it[0] == 're': r = it[1]; seg = f'M{P(r.tl)}L{P(r.tr)}L{P(r.br)}L{P(r.bl)}Z'
        else: q = it[1]; seg = f'M{P(q.ul)}L{P(q.ur)}L{P(q.lr)}L{P(q.ll)}Z'
        (fill if filled else stroke).append(seg)
    return {'d': ''.join(stroke), 'fill': ''.join(fill)}

lib = []
for i, (code, vi, en) in enumerate(SYM):
    y0, y1 = ROWS[i], ROWS[i + 1]
    views = {k: to_svg(cell_items(x0, y0, x1, y1)) for k, (x0, x1) in COLS.items()}
    lib.append({'code': code, 'vi': vi, 'en': en, **views})

hdr = '''// TỰ ĐỘNG – không sửa tay. Sinh bởi cong-cu/ky-hieu/trich-tcvn8215.py từ TCVN 8215:2009 – Phụ lục B «Ký hiệu một số thiết bị đo thông dụng» (trang 34).
// Nét vector lấy đúng từ tiêu chuẩn, chuẩn hóa về khung 48 × 48. Ba hình chiếu: elev (mặt đứng) · plan (mặt bằng) · side (mặt cạnh).
// d = nét vẽ (không tô), fill = phần tô kín.
export interface SymbolView { d: string; fill: string }
export interface InstrumentSymbol { code: string; vi: string; en: string; elev: SymbolView; plan: SymbolView; side: SymbolView }
export const TCVN8215_SYMBOLS: InstrumentSymbol[] = '''
open(out, 'w', encoding='utf-8', newline='\n').write(hdr + json.dumps(lib, ensure_ascii=False, indent=1) + '\n')
print('ký hiệu:', len(lib), '· ô trống:', [f"{x['code']}:{k}" for x in lib for k in ('elev', 'plan', 'side') if not x[k]['d'] and not x[k]['fill']])
