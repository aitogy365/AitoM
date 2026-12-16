#!/usr/bin/env python3
"""AR5 (R04, 16/12/2026): sinh ma trận truy vết yêu cầu → tệp mã → test từ chú thích trong mã nguồn.
Chạy:  python3 tai-lieu/truy-vet/tao-ma-tran.py   (ghi tai-lieu/truy-vet/MA-TRAN-TRUY-VET.md)
Thêm --kiem-tra để thoát mã 1 khi có mã yêu cầu trong mã nguồn mà không có test nào nhắc tới (dùng cho CI khi đã đủ test)."""
import pathlib, re, subprocess, sys, collections

ROOT = pathlib.Path(__file__).resolve().parents[2]
PAT = re.compile(r"\b(?:[A-Z]{2,4}-)?(?:SRS|ICD|REQ|TC)(?:-[A-Z]{2,4})?-\d{1,3}\b")
files = subprocess.run(["git", "ls-files", "src", "kiem-thu"], cwd=ROOT, capture_output=True, text=True, check=True).stdout.split()
src, test = collections.defaultdict(set), collections.defaultdict(set)
for f in files:
    if not f.endswith((".cs", ".ts", ".tsx")) or "/Migrations/" in f:
        continue
    try:
        text = (ROOT / f).read_text(encoding="utf-8", errors="ignore")
    except OSError:
        continue
    is_test = f.startswith("kiem-thu/") or f.endswith((".test.ts", ".spec.ts"))
    for code in set(PAT.findall(text)):
        (test if is_test else src)[code].add(f)

def key(c):
    m = re.match(r"(.*?)-(\d+)$", c)
    return (m.group(1), int(m.group(2))) if m else (c, 0)

codes = sorted(set(src) | set(test), key=key)
no_test = [c for c in codes if c in src and c not in test]
out = ["# Ma trận truy vết yêu cầu – mã – test (tự sinh, AR5 R04)", "",
       "Sinh bằng `python3 tai-lieu/truy-vet/tao-ma-tran.py`. Không sửa tay. Nguồn: chú thích mã yêu cầu trong `src/` và `kiem-thu/`.", "",
       f"Tổng: **{len(codes)}** mã · có test nhắc tới: **{len(codes) - len(no_test)}** · chưa có test: **{len(no_test)}**.", "",
       "| Mã yêu cầu | Tệp mã | Tệp test |", "|---|---|---|"]
for c in codes:
    s = "<br>".join(sorted(src.get(c, []))[:6]) + (f"<br>… +{len(src[c]) - 6}" if len(src.get(c, [])) > 6 else "")
    t = "<br>".join(sorted(test.get(c, []))[:4]) or "**CHƯA CÓ TEST**"
    out.append(f"| {c} | {s or '—'} | {t} |")
(ROOT / "tai-lieu/truy-vet/MA-TRAN-TRUY-VET.md").write_text("\n".join(out) + "\n", encoding="utf-8")
print(f"{len(codes)} mã, {len(no_test)} chưa có test")
if "--kiem-tra" in sys.argv and no_test:
    sys.exit(1)
