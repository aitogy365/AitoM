"""TL-19 – tham chiếu numpy ĐỘC LẬP: bình sai lưới mặt bằng với trị đo HƯỚNG, mỗi vòng đo (trạm, vòng) một ẩn định hướng z (mô hình Gauss–Markov
đầy đủ, KHÔNG khử ẩn định hướng – khác cách khử Schreiber trong mã C#), cạnh 2 mm + 2 ppm. Lưới 5 mốc A–E, A, B cố định (phụ thuộc).
Chạy: python -I tl19_huong_do.py  → in trị đo (dán vào test C#) và kết quả tham chiếu (JSON)."""
import sys, math, json
import numpy as np
sys.stdout.reconfigure(encoding='utf-8')
rng = np.random.default_rng(19)
true = {'A': (1000.0, 1000.0), 'B': (1150.0, 1900.0), 'C': (1800.0, 1500.0), 'D': (1700.0, 600.0), 'E': (1400.0, 1250.0)}
fixed = ['A', 'B']
sr, da, db = 1.5, 2.0, 2.0   # σ hướng (″), cạnh a (mm), b (ppm)
def az(P, p, q): return math.degrees(math.atan2(P[q][1] - P[p][1], P[q][0] - P[p][0])) % 360
def dist(P, p, q): return math.hypot(P[q][0] - P[p][0], P[q][1] - P[p][1])
sets = [('A', '1', ['B', 'E', 'D']), ('B', '1', ['A', 'E', 'C']), ('C', '1', ['B', 'E', 'D']), ('D', '1', ['C', 'E', 'A']),
        ('E', '1', ['A', 'B', 'C', 'D']), ('E', '2', ['A', 'C'])]
dirs = []
for st, k, tg in sets:
    z = rng.uniform(0, 360)   # hướng 0 của bàn độ
    for t in tg:
        dirs.append((st, t, round((az(true, st, t) - z) % 360 + rng.normal(0, sr) / 3600, 9), k))
dl = [('A','B'),('B','C'),('C','D'),('D','A'),('A','E'),('B','E'),('C','E'),('D','E')]
dd = [(f, t, round(dist(true, f, t) + rng.normal(0, da + db * dist(true, f, t) / 1000) / 1000, 5)) for f, t in dl]

RHO = 180 * 3600 / math.pi
unk = [k for k in true if k not in fixed]
setkeys = [(st, k) for st, k, _ in sets]
ic = {k: 2 * i for i, k in enumerate(unk)}
iz = {s: 2 * len(unk) + j for j, s in enumerate(setkeys)}
u = 2 * len(unk) + len(setkeys)
X = {k: np.array(true[k]) + (np.array([0.3, -0.2]) if k not in fixed else 0) for k in true}
Z = {}
for (st, k) in setkeys:
    ds = [d for d in dirs if d[0] == st and d[3] == k]
    Z[(st, k)] = (az(X, st, ds[0][1]) - ds[0][2]) % 360
for it in range(30):
    A = []; l = []; p = []
    for st, t, r, k in dirs:
        dx, dy = X[t] - X[st]; d2 = dx * dx + dy * dy; row = np.zeros(u); kk = RHO / 1000 / d2
        if t in ic: row[ic[t]] += -dy * kk; row[ic[t] + 1] += dx * kk
        if st in ic: row[ic[st]] += dy * kk; row[ic[st] + 1] += -dx * kk
        row[iz[(st, k)]] = -1                       # r = α − z  → ∂/∂z = −1 (z tính bằng giây)
        calc = (az(X, st, t) - Z[(st, k)]) % 360
        A.append(row); l.append(((r - calc + 180) % 360 - 180) * 3600); p.append(1.0)
    for f, t, v in dd:
        dx, dy = X[t] - X[f]; d = math.hypot(dx, dy); row = np.zeros(u)
        if t in ic: row[ic[t]] = dx / d; row[ic[t] + 1] = dy / d
        if f in ic: row[ic[f]] = -dx / d; row[ic[f] + 1] = -dy / d
        s = da + db * v / 1000
        A.append(row); l.append((v - d) * 1000); p.append(sr * sr / (s * s))
    A = np.array(A); l = np.array(l); P = np.diag(p)
    N = A.T @ P @ A; Q = np.linalg.inv(N); x = Q @ A.T @ P @ l
    for k in unk: X[k] = X[k] + x[ic[k]:ic[k] + 2] / 1000
    for s in setkeys: Z[s] = (Z[s] + x[iz[s]] / 3600) % 360
    if abs(x).max() < 1e-8: break
# số dư tại nghiệm
v = []
for st, t, r, k in dirs: v.append((((az(X, st, t) - Z[(st, k)]) % 360 - r + 180) % 360 - 180) * 3600)
for f, t, val in dd: v.append((dist(X, f, t) - val) * 1000)
v = np.array(v); pvv = float(v @ P @ v); dof = len(v) - u; mo = math.sqrt(pvv / dof)
Qv = np.linalg.inv(P) - A @ Q @ A.T; red = np.diag(Qv @ P)
out = {
    'dirs': dirs, 'dd': dd, 'mo': mo, 'dof': dof,
    'xy': {k: [float(X[k][0]), float(X[k][1])] for k in unk},
    'mxy': {k: [mo * math.sqrt(Q[ic[k], ic[k]]) / 1000, mo * math.sqrt(Q[ic[k] + 1, ic[k] + 1]) / 1000] for k in unk},
    'orient': {f'{s[0]}/{s[1]}': float(Z[s]) for s in setkeys},
    'v': [float(x) for x in v], 'r': [float(x) for x in red],
    'w': [float(v[i] / (math.sqrt(1 / p[i]) * sr * math.sqrt(red[i]))) if red[i] > 1e-9 else 0.0 for i in range(len(v))],
}
print(json.dumps(out, ensure_ascii=False, indent=1))
