// Biểu tượng thẻ module Tools – thiết kế lại 03/12/2026 (chủ dự án: "đơn giản – trực quan – khoa học", không trùng nhau).
// Mỗi thẻ MỘT hình riêng = sơ đồ kỹ thuật cốt lõi của bài toán + ký hiệu/công thức đặc trưng; nét mảnh phẳng, nền lưới mờ; màu theo LĨNH VỰC.
// SVG nội tuyến 240 × 140, không tải ảnh ngoài.
import type { CSSProperties, ReactNode } from 'react'

export type ArtGroup = 'dam' | 'geo' | 'settle' | 'tank' | 'convert' | 'exc'
export const GROUP_COLOR: Record<ArtGroup, string> = { dam: '#0b78a8', geo: '#2e8b57', settle: '#d0701a', tank: '#1d4f91', convert: '#b4441a', exc: '#8a5a2b' }
/** Mã thẻ → lĩnh vực (màu). */
export const ART_GROUP: Record<string, ArtGroup> = {
  'ds-hst': 'dam', 'ds-seepage': 'dam', 'fc-seepage': 'dam', 'ds-stability': 'dam', 'ds-thermal': 'dam', 'ds-fem': 'dam',
  'level-fixed': 'geo', 'level-free': 'geo', 'plan-fixed': 'geo', 'plan-free': 'geo',
  settlement: 'settle', 'fc-embankment': 'settle', 'fc-structure': 'settle', 'fc-excavation': 'settle',
  'tank-653': 'tank', geoconvert: 'convert',
  'ex-design': 'exc', 'ex-magnet': 'exc', 'ex-incl': 'exc', 'ex-wall': 'exc', 'ex-model': 'exc', 'ex-damage': 'exc',
}
export const artColor = (id: string) => GROUP_COLOR[ART_GROUP[id] ?? 'dam']

const INK = '#34495e', SOFT = '#9fb3c8', WATER = '#cfe6f7', WATERL = '#3d8fd1', SOIL = '#ece2cd', CONC = '#e4e9ef'
const P = { strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const }

/** Ký hiệu khoa học ở góc trên phải. */
const Tag = ({ c, t }: { c: string; t: string }) =>
  <text x="228" y="22" textAnchor="end" fontSize="13" fontWeight="700" fill={c} fontFamily="'Roboto Mono', ui-monospace, monospace">{t}</text>
/** Mũi tên từ (x1,y1) tới (x2,y2). */
function Arrow({ x1, y1, x2, y2, c, w = 2.5 }: { x1: number; y1: number; x2: number; y2: number; c: string; w?: number }) {
  const a = Math.atan2(y2 - y1, x2 - x1), h = 7
  const p1 = `${x2 - h * Math.cos(a - 0.45)},${y2 - h * Math.sin(a - 0.45)}`, p2 = `${x2 - h * Math.cos(a + 0.45)},${y2 - h * Math.sin(a + 0.45)}`
  return <g><path d={`M${x1} ${y1} L${x2} ${y2}`} stroke={c} strokeWidth={w} {...P} /><path d={`M${p1} L${x2} ${y2} L${p2}`} stroke={c} strokeWidth={w} {...P} /></g>
}
const Dot = ({ x, y, c, r = 4.5, hollow = false }: { x: number; y: number; c: string; r?: number; hollow?: boolean }) =>
  <circle cx={x} cy={y} r={r} fill={hollow ? '#fff' : c} stroke={c} strokeWidth={2} />
/** Mốc cố định (tam giác đặc) – ký hiệu trắc địa. */
const Fixed = ({ x, y, c }: { x: number; y: number; c: string }) => <path d={`M${x} ${y - 8} L${x - 7} ${y + 5} L${x + 7} ${y + 5}Z`} fill={c} />

function draw(id: string, c: string): ReactNode {
  switch (id) {
    // ================= Đập – hồ chứa
    case 'ds-hst': return <>
      <path d="M20 60 H108 V118 H20Z" fill={WATER} /><path d="M20 60 H108" stroke={WATERL} strokeWidth="2" {...P} />
      <path d="M108 32 H122 L168 118 H108Z" fill={CONC} stroke={INK} strokeWidth="2" {...P} />
      <path d="M115 36 V96" stroke={INK} strokeWidth="1.5" {...P} /><Dot x={115} y={100} c={c} r={4} />
      <path d="M115 100 H178" stroke={SOFT} strokeWidth="1.2" strokeDasharray="3 3" {...P} /><Arrow x1={180} y1={100} x2={206} y2={100} c={c} /><text x="188" y="92" fontSize="13" fill={c} fontStyle="italic" fontWeight="700">δ</text>
      <path d="M26 44 q8 -10 16 0 t16 0 t16 0" stroke={SOFT} strokeWidth="2" {...P} />
      <Tag c={c} t="δ = f(H,S,θ)" /></>
    case 'ds-seepage': return <>
      <path d="M10 60 H81 L40 118 H10Z" fill={WATER} /><path d="M10 60 H81" stroke={WATERL} strokeWidth="2" {...P} />
      <path d="M40 118 L95 40 H125 L200 118Z" fill={SOIL} stroke={INK} strokeWidth="2" {...P} />
      <path d="M81 60 C118 64 150 88 190 112" stroke={c} strokeWidth="2.5" strokeDasharray="7 5" {...P} />
      {[[112, 66], [140, 80], [166, 97]].map(([x, y]) => <g key={x}><path d={`M${x} 34 V${y + 14}`} stroke={INK} strokeWidth="2" {...P} /><Dot x={x} y={y} c={c} r={3.5} /></g>)}
      <Tag c={c} t="h = z + u/γw" /></>
    case 'fc-seepage': return <>
      <path d="M24 26 V118 H226" stroke={INK} strokeWidth="2" {...P} />
      <path d="M26 80 C50 50 70 50 92 80 S136 110 160 80 S204 50 222 70" stroke={WATERL} strokeWidth="2" strokeDasharray="5 4" {...P} />
      <path d="M26 92 C54 66 76 64 100 90 S146 116 170 92 S206 70 222 80" stroke={c} strokeWidth="3" {...P} />
      <Arrow x1={92} y1={44} x2={104} y2={44} c={SOFT} w={2} /><text x="70" y="40" fontSize="11" fill={INK}>trễ τ</text>
      <Tag c={c} t="h(t) ← H(t−τ)" /></>
    case 'ds-stability': return <>
      <path d="M14 118 H226" stroke={INK} strokeWidth="2" {...P} />
      <path d="M82 118 V30 H100 L160 118Z" fill={CONC} stroke={INK} strokeWidth="2" {...P} />
      <Arrow x1={104} y1={74} x2={104} y2={106} c={c} /><text x="109" y="94" fontSize="12" fill={c} fontWeight="700">W</text>
      <Arrow x1={36} y1={96} x2={78} y2={96} c={WATERL} /><text x="40" y="90" fontSize="12" fill={WATERL} fontWeight="700">P</text>
      {[92, 112, 132, 150].map((x, i) => <Arrow key={x} x1={x} y1={136 - i * 0} x2={x} y2={122 + i * 2.5} c={SOFT} w={2} />)}
      <text x="168" y="134" fontSize="12" fill={SOFT} fontWeight="700">U</text>
      <Tag c={c} t="FS = R/T" /></>
    case 'ds-thermal': return <>
      <rect x="36" y="58" width="76" height="60" fill={CONC} stroke={INK} strokeWidth="2" /><rect x="128" y="58" width="76" height="60" fill={CONC} stroke={INK} strokeWidth="2" />
      <rect x="104" y="78" width="32" height="10" rx="2" fill="#fff" stroke={c} strokeWidth="2" /><path d="M112 70 V96 M128 70 V96" stroke={c} strokeWidth="1.5" {...P} />
      <path d="M36 36 q20 -18 40 0 t40 0 t40 0 t40 0" stroke={c} strokeWidth="2.5" {...P} /><text x="40" y="52" fontSize="11" fill={INK}>T(t)</text>
      <Tag c={c} t="w = a + b·T" /></>
    case 'ds-fem': {
      const pts: [number, number][] = [[70, 118], [100, 118], [130, 118], [160, 118], [70, 88], [95, 88], [120, 88], [70, 58], [88, 58], [70, 30], [82, 30]]
      const tri = [[0, 1, 4], [1, 5, 4], [1, 2, 5], [2, 6, 5], [2, 3, 6], [4, 5, 7], [5, 8, 7], [5, 6, 8], [7, 8, 9], [8, 10, 9]]
      const fill = ['#5b9bd5', '#8fbfe6', '#c8dff2', '#f6d7c3', '#f1a983', '#a9cbe9', '#dceaf6', '#fbe5d6', '#e8f1fa', '#fff2e9']
      return <>{tri.map((t, i) => <path key={i} d={`M${t.map(k => pts[k].join(' ')).join(' L')}Z`} fill={fill[i]} stroke={INK} strokeWidth="1.2" {...P} />)}
        <path d="M14 118 H226" stroke={INK} strokeWidth="2" {...P} />
        <rect x="178" y="40" width="10" height="60" fill="url(#fem-scale)" stroke={INK} strokeWidth="1" />
        <text x="194" y="48" fontSize="10" fill={INK}>kéo</text><text x="194" y="100" fontSize="10" fill={INK}>nén</text>
        <Tag c={c} t="[K]{u} = {F}" /></>
    }
    // ================= Trắc địa
    case 'level-fixed': return <>
      <path d="M14 118 H226" stroke={INK} strokeWidth="2" {...P} />
      {[46, 194].map(x => <g key={x}><rect x={x - 4} y="38" width="8" height="80" fill="#fff" stroke={INK} strokeWidth="1.5" />{[48, 60, 72, 84, 96, 108].map(y => <path key={y} d={`M${x - 4} ${y} h5`} stroke={INK} strokeWidth="1.2" />)}</g>)}
      <path d="M120 72 L108 118 M120 72 L132 118 M120 72 V118" stroke={INK} strokeWidth="1.5" {...P} /><rect x="106" y="62" width="28" height="10" rx="2" fill="#fff" stroke={INK} strokeWidth="2" />
      <path d="M106 66 H50 M134 66 H190" stroke={c} strokeWidth="2" strokeDasharray="6 4" {...P} />
      <Fixed x={46} y={126} c={c} /><text x="58" y="58" fontSize="12" fill={c} fontWeight="700">a</text><text x="176" y="58" fontSize="12" fill={c} fontWeight="700">b</text>
      <Tag c={c} t="Δh = a − b" /></>
    case 'level-free': {
      const v: [number, number][] = [[60, 96], [92, 46], [152, 40], [186, 86], [132, 114]]
      return <><path d={`M${v.map(p => p.join(' ')).join(' L')}Z`} stroke={c} strokeWidth="2.5" {...P} /><path d="M92 46 L132 114" stroke={c} strokeWidth="1.5" strokeDasharray="5 4" {...P} />
        {v.map(([x, y], i) => <Dot key={i} x={x} y={y} c={c} hollow />)}
        <circle cx="60" cy="96" r="12" stroke={INK} strokeWidth="1.2" strokeDasharray="3 3" {...P} /><circle cx="152" cy="40" r="12" stroke={INK} strokeWidth="1.2" strokeDasharray="3 3" {...P} />
        <Tag c={c} t="Σ δH = 0" /></>
    }
    case 'plan-fixed': return <>
      <path d="M58 104 L110 36 L178 62 L150 116 Z M58 104 L178 62 M110 36 L150 116" stroke={c} strokeWidth="2.2" {...P} />
      <Fixed x={58} y={104} c={INK} />{[[110, 36], [178, 62], [150, 116]].map(([x, y]) => <Dot key={x} x={x} y={y} c={c} />)}
      <Arrow x1={58} y1={104} x2={58} y2={44} c={INK} w={1.8} /><text x="52" y="38" fontSize="12" fill={INK} fontWeight="700">N</text>
      <path d="M58 80 A24 24 0 0 1 72 85" stroke={INK} strokeWidth="1.5" {...P} /><text x="66" y="76" fontSize="11" fill={INK}>α</text>
      <Tag c={c} t="β · S · α" /></>
    case 'plan-free': return <>
      <path d="M58 104 L110 36 L178 62 L150 116 Z M58 104 L178 62" stroke={SOFT} strokeWidth="2" {...P} />
      {[[58, 104, 10, -6], [110, 36, 4, 9], [178, 62, -9, -4], [150, 116, 12, 4]].map(([x, y, dx, dy]) => <g key={x}>
        <circle cx={x} cy={y} r="13" stroke={c} strokeWidth="1.2" strokeDasharray="3 3" {...P} /><Dot x={x} y={y} c={c} r={3.5} /><Arrow x1={x} y1={y} x2={x + dx} y2={y + dy} c={c} w={2} /></g>)}
      <Tag c={c} t="Δs ≤ ε" /></>
    // ================= Lún
    case 'settlement': return <>
      <path d="M30 18 V118 H222" stroke={INK} strokeWidth="2" {...P} /><path d="M30 118 L126 22" stroke={SOFT} strokeWidth="1.5" strokeDasharray="5 4" {...P} />
      <path d="M44 112 L150 50" stroke={c} strokeWidth="2.5" {...P} />
      {[[52, 107], [74, 94], [96, 82], [116, 70], [134, 59]].map(([x, y]) => <Dot key={x} x={x} y={y} c={c} r={3.8} />)}
      <circle cx="103" cy="45" r="5" fill="#fff" stroke={INK} strokeWidth="2" /><text x="110" y="40" fontSize="12" fill={INK} fontWeight="700">S∞</text>
      <text x="196" y="134" fontSize="11" fill={INK}>Sₙ₋₁</text><text x="6" y="26" fontSize="11" fill={INK}>Sₙ</text>
      <Tag c={c} t="Sₙ = β₀ + β₁Sₙ₋₁" /></>
    case 'fc-embankment': return <>
      <path d="M30 18 V118 H222" stroke={INK} strokeWidth="2" {...P} />
      <path d="M32 116 L70 116 L70 96 L110 96 L110 80 L222 80" stroke={SOFT} strokeWidth="2" {...P} /><text x="180" y="74" fontSize="10" fill={SOFT}>tải</text>
      <path d="M32 40 C60 42 80 58 110 74 S180 100 222 104" stroke={c} strokeWidth="3" {...P} /><text x="180" y="98" fontSize="10" fill={c}>lún</text>
      <Tag c={c} t="S = m·ΣΔp·U(t)" /></>
    case 'fc-structure': return <>
      <path d="M14 118 H226" stroke={INK} strokeWidth="2" {...P} />
      <rect x="64" y="30" width="112" height="82" fill={CONC} stroke={INK} strokeWidth="2" />
      {[44, 60, 76, 92].map(y => [78, 106, 134, 158].map(x => <rect key={`${x}${y}`} x={x} y={y} width="10" height="8" fill="#fff" stroke={SOFT} strokeWidth="1" />))}
      <path d="M58 116 L182 128" stroke={c} strokeWidth="2.5" strokeDasharray="7 4" {...P} />
      {[[64, 116.5], [120, 122], [176, 127.5]].map(([x, y]) => <Dot key={x} x={x} y={y} c={c} r={4} />)}
      <Tag c={c} t="s = a + bx + cy" /></>
    case 'fc-excavation': return <>
      <path d="M14 56 H80 M160 56 H226" stroke={INK} strokeWidth="2" {...P} /><path d="M80 56 V122 H160 V56" fill="#f6f1e7" stroke={INK} strokeWidth="2" {...P} />
      <path d="M160 56 C170 82 186 84 226 60" stroke={c} strokeWidth="2.5" {...P} />
      {[[172, 72], [186, 76], [204, 69], [220, 62]].map(([x, y]) => <Dot key={x} x={x} y={y} c={c} r={3.5} />)}
      <path d="M164 128 H200" stroke={INK} strokeWidth="1.5" {...P} /><text x="168" y="138" fontSize="10" fill={INK}>d</text>
      <Tag c={c} t="δv(d/He)" /></>
    // ================= Bồn chứa
    case 'tank-653': return <>
      <ellipse cx="120" cy="34" rx="56" ry="10" fill="#fff" stroke={INK} strokeWidth="2" /><path d="M64 34 V84 A56 10 0 0 0 176 84 V34" fill={CONC} stroke={INK} strokeWidth="2" {...P} />
      <path d="M30 118 V100 M30 118 H210" stroke={INK} strokeWidth="1.5" {...P} />
      <path d="M30 108 C60 98 90 98 120 108 S180 120 210 110" stroke={c} strokeWidth="2.5" {...P} />
      {[[45, 104], [80, 100], [120, 108], [160, 116], [195, 113]].map(([x, y]) => <Dot key={x} x={x} y={y} c={c} r={3.2} />)}
      <Tag c={c} t="API 653" /></>
    // ================= Chuyển đổi
    case 'geoconvert': return <>
      <g stroke={c} strokeWidth="1.5" {...P}>{[-1, 0, 1].map(k => <path key={k} d={`M${62 + k * 22} 36 Q${62 + k * 30} 72 ${62 + k * 22} 108`} />)}
        {[48, 72, 96].map(y => <path key={y} d={`M28 ${y} Q62 ${y - 6} 96 ${y}`} />)}<ellipse cx="62" cy="72" rx="36" ry="38" /></g>
      <g stroke={INK} strokeWidth="1.5" {...P}><rect x="144" y="36" width="72" height="72" />{[160, 176, 192].map(x => <path key={x} d={`M${x} 36 V108`} />)}{[52, 68, 84, 100].map(y => <path key={y} d={`M144 ${y} H216`} />)}</g>
      <Arrow x1={104} y1={72} x2={138} y2={72} c={c} />
      <Tag c={c} t="φ,λ → X,Y" /></>
    // ================= Hố đào – tầng hầm
    case 'ex-design': return <>
      <path d="M14 50 H226" stroke={INK} strokeWidth="2" {...P} /><path d="M82 50 V122 H158 V50" fill="#f6f1e7" stroke={INK} strokeWidth="2" {...P} />
      <path d="M158 50 V122" stroke={INK} strokeWidth="4" {...P} /><path d="M158 122 L214 50" stroke={c} strokeWidth="2.2" strokeDasharray="6 4" {...P} />
      <path d="M158 38 H214" stroke={c} strokeWidth="1.5" {...P} /><path d="M158 33 V43 M214 33 V43" stroke={c} strokeWidth="1.5" {...P} /><text x="178" y="32" fontSize="12" fill={c} fontWeight="700">B₀</text>
      <path d="M158 100 A22 22 0 0 0 172 104" stroke={INK} strokeWidth="1.2" {...P} />
      <Tag c={c} t="tg(45°−φ/2)" /></>
    case 'ex-magnet': return <>
      <path d="M14 34 H226" stroke={INK} strokeWidth="2" {...P} /><rect x="112" y="30" width="16" height="96" fill="#fff" stroke={INK} strokeWidth="2" />
      {[52, 74, 96, 118].map((y, i) => <g key={y}><ellipse cx="120" cy={y} rx="22" ry="5" fill="none" stroke={c} strokeWidth="2.5" /><Arrow x1={158} y1={y - 8} x2={158} y2={y - 8 + (12 - i * 3)} c={c} w={2} /></g>)}
      <path d="M90 24 L84 34 H96Z" fill={INK} /><text x="62" y="22" fontSize="11" fill={INK}>H đỉnh</text>
      <Tag c={c} t="S = ΔH − ΔL" /></>
    case 'ex-incl': return <>
      <path d="M14 30 H226" stroke={INK} strokeWidth="2" {...P} /><path d="M110 30 V126" stroke={SOFT} strokeWidth="1.5" strokeDasharray="5 4" {...P} />
      <path d="M110 126 C110 100 114 80 126 62 S140 40 142 30" stroke={c} strokeWidth="3" {...P} />
      {[[110, 126], [112, 106], [118, 86], [128, 66], [138, 46]].map(([x, y]) => <Dot key={y} x={x} y={y} c={c} r={3.5} />)}
      <path d="M126 62 L142 62" stroke={INK} strokeWidth="1.2" {...P} /><text x="146" y="66" fontSize="11" fill={INK}>θ</text>
      <Tag c={c} t="Σ L·sinθ" /></>
    case 'ex-wall': return <>
      <path d="M60 40 H180 V110 H60Z" fill="#f6f1e7" stroke={INK} strokeWidth="3" {...P} />
      {[[90, 40, 0, -1, 10], [130, 40, 0, -1, 16], [180, 70, 1, 0, 14], [150, 110, 0, 1, 9], [60, 80, -1, 0, 12]].map(([x, y, nx, ny, l], i) =>
        <Arrow key={i} x1={x} y1={y} x2={x + nx * (l + 8)} y2={y + ny * (l + 8)} c={c} />)}
      <text x="96" y="80" fontSize="11" fill={INK}>hố đào</text>
      <Tag c={c} t="q⊥ · q∥" /></>
    case 'ex-model': return <>
      <path d="M26 20 V118 H222" stroke={INK} strokeWidth="2" {...P} /><path d="M30 104 Q120 10 218 100" stroke={c} strokeWidth="2.5" {...P} />
      {[[44, 96, 86], [72, 62, 70], [100, 54, 50], [128, 44, 48], [156, 58, 52], [184, 66, 72], [208, 96, 90]].map(([x, y, m]) =>
        <g key={x}><path d={`M${x} ${y} V${m}`} stroke={SOFT} strokeWidth="1.5" {...P} /><Dot x={x} y={y} c={INK} r={3.2} /></g>)}
      <Tag c={c} t="min Σv²" /></>
    case 'ex-damage': return <>
      <path d="M14 120 H226" stroke={INK} strokeWidth="2" {...P} />
      <path d="M60 40 H180 V108 L60 120Z" fill={CONC} stroke={INK} strokeWidth="2" {...P} />
      <path d="M104 46 L112 62 L106 74 L118 92 L112 104" stroke={c} strokeWidth="2.5" {...P} />
      <path d="M60 120 L180 108" stroke={c} strokeWidth="1.5" strokeDasharray="5 4" {...P} /><path d="M180 108 V120" stroke={c} strokeWidth="1.5" {...P} />
      <text x="186" y="118" fontSize="11" fill={c} fontWeight="700">Δ</text><text x="116" y="134" fontSize="11" fill={INK}>L</text>
      <Tag c={c} t="β = Δ/L" /></>
    default: return <Tag c={c} t="∑" />
  }
}

export function ModuleArt({ kind }: { kind: string }) {
  const c = artColor(kind)
  return <svg viewBox="0 0 240 140" className="art-svg" role="img" aria-hidden="true">
    <defs>
      <pattern id={`g-${kind}`} width="14" height="14" patternUnits="userSpaceOnUse"><path d="M14 0H0V14" fill="none" stroke="#e3ebf3" strokeWidth=".7" /></pattern>
      <linearGradient id="fem-scale" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#e9765b" /><stop offset=".5" stopColor="#fff" /><stop offset="1" stopColor="#3f7fc4" /></linearGradient>
    </defs>
    <rect width="240" height="140" fill="#fbfdff" /><rect width="240" height="140" fill={`url(#g-${kind})`} />
    <g fill="none">{draw(kind, c)}</g>
  </svg>
}

export function ArtCard({ kind, title, sub, onClick, badge }: { kind: string; title: string; sub?: string; onClick: () => void; badge?: string }) {
  return <button type="button" className={'art-card g-' + (ART_GROUP[kind] ?? 'dam')} style={{ '--art': artColor(kind) } as CSSProperties} onClick={onClick}>
    <span className="art-pic"><ModuleArt kind={kind} />{badge && <span className="art-badge">{badge}</span>}</span>
    <span className="art-name">{title}</span>
    {sub && <span className="art-sub">{sub}</span>}
  </button>
}
