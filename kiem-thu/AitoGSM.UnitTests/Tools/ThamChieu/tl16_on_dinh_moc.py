"""TL-16 – tham chiếu numpy ĐỘC LẬP cho kiểm định ổn định mốc lưới tự do (Pelzer + F(2,f)).
Lưới 5 mốc A..E (như kịch bản kiểm toán), góc 2″, cạnh 2 mm + 2 ppm, nhiễu seed 7. Tọa độ chu kỳ trước = tọa độ đúng, riêng mốc `moved` lệch `shift` (m) theo X.
In: trị đo (để dán vào test C#) + kết quả tham chiếu."""
import sys, math, json
import numpy as np
sys.stdout.reconfigure(encoding='utf-8')
moved = sys.argv[1] if len(sys.argv) > 1 else 'C'
shift = float(sys.argv[2]) if len(sys.argv) > 2 else 0.015
sprev = float(sys.argv[3]) if len(sys.argv) > 3 else 0.0     # mm
sa = float(sys.argv[4]) if len(sys.argv) > 4 else 2.0
da, db = (float(sys.argv[5]), float(sys.argv[6])) if len(sys.argv) > 6 else (2.0, 2.0)
rng = np.random.default_rng(7)
true = {'A': (1000.0, 1000.0), 'B': (1150.0, 1900.0), 'C': (1800.0, 1500.0), 'D': (1700.0, 600.0), 'E': (1400.0, 1250.0)}
names = list(true)
def az(P, p, q): return math.degrees(math.atan2(P[q][1] - P[p][1], P[q][0] - P[p][0])) % 360
def dist(P, p, q): return math.hypot(P[q][0] - P[p][0], P[q][1] - P[p][1])
angs = [('B','A','E'),('E','A','D'),('A','B','E'),('E','B','C'),('B','C','E'),('E','C','D'),('C','D','E'),('E','D','A'),('A','E','B'),('B','E','C'),('C','E','D')]
dl = [('A','B'),('B','C'),('C','D'),('D','A'),('A','E'),('B','E'),('C','E'),('D','E')]
ang = [(l, m, r, round((az(true, m, r) - az(true, m, l)) % 360 + rng.normal(0, sa) / 3600, 9)) for l, m, r in angs]
dd = [(f, t, round(dist(true, f, t) + rng.normal(0, da + db * dist(true, f, t) / 1000) / 1000, 5)) for f, t in dl]
prev = dict(true); prev[moved] = (true[moved][0] - shift, true[moved][1])   # mốc đã dịch +shift theo X so với chu kỳ trước
RHO = 180 * 3600 / math.pi
idx = {k: i for i, k in enumerate(names)}
u = 2 * len(names)

def adjust(group):
    X = {k: np.array(prev[k], float) for k in names}
    for it in range(30):
        rows, l, p = [], [], []
        def azr(a, b):
            dx, dy = X[b] - X[a]; d2 = dx * dx + dy * dy; r = np.zeros(u); k = RHO / 1000 / d2
            r[2*idx[b]] += -dy * k; r[2*idx[b]+1] += dx * k; r[2*idx[a]] += dy * k; r[2*idx[a]+1] += -dx * k
            return r, math.degrees(math.atan2(dy, dx))
        for L, M, R, v in ang:
            r1, a1 = azr(M, R); r2, a2 = azr(M, L)
            rows.append(r1 - r2); l.append(((v - (a1 - a2) % 360 + 180) % 360 - 180) * 3600); p.append(1.0)
        for f, t, v in dd:
            dx, dy = X[t] - X[f]; d = math.hypot(dx, dy); r = np.zeros(u)
            r[2*idx[t]] = dx/d; r[2*idx[t]+1] = dy/d; r[2*idx[f]] = -dx/d; r[2*idx[f]+1] = -dy/d
            s = da + db * v / 1000
            rows.append(r); l.append((v - d) * 1000); p.append(sa * sa / (s * s))
        A = np.array(rows); l = np.array(l); P = np.diag(p)
        N = A.T @ P @ A; n = A.T @ P @ l
        G = kernel(X)
        B = G.copy()
        for k in names:
            if k not in group: B[2*idx[k]:2*idx[k]+2] = 0
        dv = np.concatenate([(np.array(prev[k]) - X[k]) * 1000 for k in names])
        K = np.block([[N, B], [B.T, np.zeros((3, 3))]]); rhs = np.concatenate([n, B.T @ dv])
        Ki = np.linalg.inv(K); x = (Ki @ rhs)[:u]; Q = Ki[:u, :u]
        for k in names: X[k] = X[k] + x[2*idx[k]:2*idx[k]+2] / 1000
        if abs(x).max() < 1e-7: break
    # số dư tại nghiệm hội tụ
    v = []
    for L, M, R, val in ang:
        c = (az(X, M, R) - az(X, M, L)) % 360; v.append(((c - val + 180) % 360 - 180) * 3600)
    for f, t, val in dd: v.append((dist(X, f, t) - val) * 1000)
    v = np.array(v); pvv = float(v @ P @ v); dof = len(v) - u + 3
    return X, Q, math.sqrt(pvv / dof), dof

def kernel(X):
    cx = np.mean([X[k][0] for k in names]); cy = np.mean([X[k][1] for k in names])
    G = np.zeros((u, 3))
    for k in names:
        i = idx[k]; G[2*i, 0] = 1; G[2*i+1, 1] = 1; G[2*i, 2] = -(X[k][1] - cy) / 1000; G[2*i+1, 2] = (X[k][0] - cx) / 1000
    return G

def strans(d, Q, G, group):
    M = np.zeros(u)
    for k in group: M[2*idx[k]] = M[2*idx[k]+1] = 1
    B = G * M[:, None]
    S = np.eye(u) - G @ np.linalg.inv(B.T @ G) @ B.T
    return S @ d, S @ Q @ S.T, S

def qf(Q, d, tol=1e-9):
    w, V = np.linalg.eigh(Q); keep = w > tol * w.max()
    return float(sum((V[:, j] @ d) ** 2 / w[j] for j in range(len(w)) if keep[j])), int(keep.sum())

def finv(p, d1, d2):
    # phân vị F bằng tích phân số hàm mật độ (không dùng scipy)
    x = np.linspace(0, 60, 600001)[1:]
    lg = math.lgamma((d1 + d2) / 2) - math.lgamma(d1 / 2) - math.lgamma(d2 / 2)
    pdf = np.exp(lg + (d1 / 2) * math.log(d1 / d2) + (d1 / 2 - 1) * np.log(x) - ((d1 + d2) / 2) * np.log1p(d1 * x / d2))
    cdf = np.concatenate([[0], np.cumsum((pdf[1:] + pdf[:-1]) / 2 * np.diff(x))])
    if d1 == 1: cdf += 2 * math.sqrt(x[0]) * math.exp(lg + 0.5 * math.log(d1 / d2))  # phần kỳ dị gần 0
    return float(np.interp(p, cdf, x))

out = {'ang': ang, 'dd': dd, 'prev': prev}
X, Q, mo, dof = adjust(names)
G = kernel(X)
d = np.concatenate([(X[k] - np.array(prev[k])) * 1000 for k in names])
Qp = (sprev / sa) ** 2 * np.eye(u)
Qt = Q + Qp
out['mo'] = mo; out['dof'] = dof
out['ds_all'] = {k: float(np.hypot(*d[2*idx[k]:2*idx[k]+2])) for k in names}
group = list(names); steps = []
while True:
    dg, Qg, S = strans(d, Qt, G, group)
    sel = [j for k in group for j in (2*idx[k], 2*idx[k]+1)]
    om, h = qf(Qg[np.ix_(sel, sel)], dg[sel])
    T = om / (h * mo * mo); fc = finv(0.95, h, dof)
    st = {'group': list(group), 'omega': om, 'h': h, 'T': T, 'F': fc, 'pass': T <= fc}
    steps.append(st)
    if T <= fc or len(group) <= 2: break
    best = None
    for j in group:
        g2 = [k for k in group if k != j]
        d2, Q2, _ = strans(d, Qt, G, g2)
        s2 = [i for k in g2 for i in (2*idx[k], 2*idx[k]+1)]
        o2, _ = qf(Q2[np.ix_(s2, s2)], d2[s2])
        if best is None or o2 < best[1]: best = (j, o2)
    st['removed'] = best[0]; group.remove(best[0])
out['steps'] = steps
pa = {}
for k in names:
    i = 2 * idx[k]; di = d[i:i+2]; qi = Qt[i:i+2, i:i+2]; om, h = qf(qi, di)
    pa[k] = {'ds': float(np.hypot(*di)), 'T': om / (h * mo * mo), 'h': h}
out['pts_all'] = pa
# nghiệm cuối theo nhóm ổn định (bình sai lại, phi tuyến)
X, Q, mo, dof = adjust(group)
G = kernel(X)
d = np.concatenate([(X[k] - np.array(prev[k])) * 1000 for k in names])
_, _, S = strans(d, Q, G, group)
Qt = Q + S @ Qp @ S.T
pts = {}
for k in names:
    i = 2 * idx[k]; di = d[i:i+2]; qi = Qt[i:i+2, i:i+2]
    om, h = qf(qi, di); ds = float(np.hypot(*di))
    uvec = di / ds if ds > 0 else np.array([1, 0]) / 1
    sds = mo * math.sqrt(float(uvec @ qi @ uvec))
    T = om / (h * mo * mo); fc = (dof / 2) * (0.05 ** (-2 / dof) - 1) if h == 2 else finv(0.95, h, dof)
    pts[k] = {'dx': float(di[0]), 'dy': float(di[1]), 'ds': ds, 'sds': sds, 'T': T, 'h': h, 'F': fc, 'sig': T > fc}
out['final_group'] = group; out['mo_final'] = mo; out['pts'] = pts
print(json.dumps(out, ensure_ascii=False, indent=1))
