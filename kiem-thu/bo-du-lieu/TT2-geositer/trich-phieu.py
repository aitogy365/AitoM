"""TT2 – trích bảng hiệu chuẩn từ phiếu Geositer (pdftotext -layout) thành JSON. Đối số: thư mục Geositer, tệp JSON ra."""
import json, os, re, subprocess, sys
sys.stdout.reconfigure(encoding="utf-8"); sys.stderr.reconfigure(encoding="utf-8")

src, out = sys.argv[1], sys.argv[2]
NUM = r'-?\d+(?:\.\d+)?'


def text(pdf):
    return subprocess.run(['pdftotext', '-enc', 'UTF-8', '-layout', pdf, '-'], capture_output=True, text=True, encoding='utf-8', errors='replace').stdout


def parse(pdf, kind, unit, serial_rx, steps_expected):
    t = text(pdf)
    # mỗi phiếu bắt đầu bằng dòng tên công ty
    parts = re.split(r'\n\s*Geositter Instruments Limited\s*\n', '\n' + t)
    sheets = []
    for p in parts:
        m = re.search(serial_rx, p)
        if not m or 'Polynomial' not in p:
            continue
        g = re.search(r'G\s*=\s*(' + NUM + ')', p)
        a = re.search(r'A\s*=\s*(' + NUM + ')', p)
        b = re.search(r'B\s*=\s*(' + NUM + ')', p)
        c = re.search(r'C\s*=\s*(' + NUM + ')', p)
        k = re.search(r'K\s*=\s*(' + NUM + ')', p)
        model = re.search(r'(GS-[A-Z0-9]+-[0-9.]+(?:MPa|mm))', p)
        steps = []
        for line in p.splitlines():
            nums = re.findall(NUM, line)
            # dòng bảng: mốc chuẩn, 3 lần đo, trung bình, tuyến tính, sai số, đa thức[, sai số]
            if len(nums) >= 8 and re.match(r'^\s*' + NUM + r'\s+' + NUM, line):
                v = [float(x) for x in nums[:8]]
                steps.append({'base': v[0], 'reads': v[1:4], 'mean': v[4], 'linear': v[5], 'linearAccFs': v[6], 'poly': v[7]})
        if len(steps) != steps_expected or not all([g, a, b, c, k]):
            print('BỎ QUA', os.path.basename(pdf), m.group(1), len(steps), file=sys.stderr)
            continue
        sheets.append({'kind': kind, 'model': model.group(1) if model else None, 'serial': m.group(1), 'unit': unit,
                       'G': float(g.group(1)), 'A': float(a.group(1)), 'B': float(b.group(1)), 'C': float(c.group(1)), 'K': float(k.group(1)),
                       'steps': steps})
    return sheets


files = os.listdir(src)
data = []
data += parse(os.path.join(src, next(f for f in files if f.startswith('Piezometer'))), 'PIEZOMETER', 'kPa', r'Batch[^0-9]{0,20}(\d{6,})', 6)
data += parse(os.path.join(src, next(f for f in files if f.startswith('VW Joint'))), 'JOINT_METER', 'mm', r'S/N\.[^0-9]{0,30}(\d{6,})', 6)
doc = {
    'nguon': 'Phiếu hiệu chuẩn thật của hãng Geositter (DU LIEU PHAT TRIEN AITOMONITORING/Geositer, nhận 30/11/2026): '
             'Piezometer GS-P01-0.5MPa (lô 23 cái, 23/07/2026) và Surface VW Joint Meter GS-VWJM01-50mm (20 cái, 23/07/2026)',
    'cachTrich': 'pdftotext -layout + kiem-thu/bo-du-lieu/TT2-geositer/trich-phieu.py; số đọc = modulus f²/1000 (digit)',
    'trangThai': 'PREPARED (Claude, 19/12/2026) – chờ kỹ sư chuyên ngành CHECK',
    'phieu': data,
}
json.dump(doc, open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(len(data), 'phiếu:', sum(1 for d in data if d['kind'] == 'PIEZOMETER'), 'piezometer,', sum(1 for d in data if d['kind'] == 'JOINT_METER'), 'joint meter')
