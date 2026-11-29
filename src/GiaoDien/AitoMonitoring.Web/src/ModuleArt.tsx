// Hình minh họa thẻ module (chủ dự án 28/11/2026 – mẫu ảnh: viền màu, hình vẽ phía trên, dải tên màu phía dưới). SVG nội tuyến, không tải ảnh ngoài.
export type ArtKind = 'level' | 'plan' | 'tank' | 'asaoka' | 'hst' | 'structure' | 'excavation' | 'seepage' | 'convert'

export const ART_COLOR: Record<ArtKind, string> = {
  level: '#1f6fd1', plan: '#2e9e4a', tank: '#1d4f91', asaoka: '#f07c12', hst: '#14a08a', structure: '#6b4fc4', excavation: '#a0662b', seepage: '#0a8fc7', convert: '#c2410c',
}

const sky = (id: string, a: string, b: string) => <linearGradient id={id} x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor={a} /><stop offset="1" stopColor={b} /></linearGradient>
const node = (x: number, y: number, c: string, r = 7) => <g><circle cx={x} cy={y} r={r} fill={c} /><circle cx={x - r * 0.3} cy={y - r * 0.3} r={r * 0.35} fill="#fff" opacity=".55" /></g>

export function ModuleArt({ kind }: { kind: ArtKind }) {
  const c = ART_COLOR[kind]
  return <svg viewBox="0 0 240 140" className="art-svg" role="img" aria-hidden="true">
    <defs>{sky(`bg-${kind}`, '#f6fbff', '#e6f1fb')}{sky(`w-${kind}`, '#7cc3f2', '#2f8fd8')}
      <pattern id={`g-${kind}`} width="16" height="16" patternUnits="userSpaceOnUse"><path d="M16 0H0V16" fill="none" stroke="#cfe0ef" strokeWidth=".6" /></pattern></defs>
    <rect width="240" height="140" fill={`url(#bg-${kind})`} />
    {kind === 'convert' && <>
      <rect x="0" width="240" height="140" fill={`url(#g-${kind})`} />
      <g transform="translate(26 30)"><rect width="74" height="80" rx="4" fill="#fff" stroke="#29527f" strokeWidth="2" /><path d="M12 62 L30 28 L48 50 L62 18" fill="none" stroke={c} strokeWidth="3" />
        <text x="37" y="76" textAnchor="middle" fontSize="11" fontWeight="700" fill="#29527f">DWG</text></g>
      <g transform="translate(140 30)"><path d="M0 4 L24 0 L50 6 L74 0 V80 L50 86 L24 80 L0 84Z" fill="#e8f5e9" stroke="#2e7d32" strokeWidth="2" /><path d="M10 60 C22 30 40 66 62 22" fill="none" stroke="#2e7d32" strokeWidth="3" />
        <circle cx="62" cy="22" r="5" fill={c} /><text x="37" y="78" textAnchor="middle" fontSize="11" fontWeight="700" fill="#2e7d32">KML</text></g>
      <path d="M106 62 H134 M128 54 l8 8 -8 8 M134 82 H106 M112 74 l-8 8 8 8" fill="none" stroke={c} strokeWidth="3" strokeLinecap="round" />
      <text x="120" y="22" textAnchor="middle" fontSize="12" fontWeight="700" fill={c}>VN-2000 ⇄ WGS 84</text>
    </>}
    {kind === 'level' && <>
      <path d="M0 104 Q60 90 120 104 T240 104 V140 H0Z" fill="#a9d6f5" /><path d="M0 116 Q60 104 120 116 T240 116 V140 H0Z" fill={`url(#w-${kind})`} opacity=".8" />
      <path d="M118 30 L72 86 L170 86 Z" fill="none" stroke={c} strokeWidth="3" strokeDasharray="7 5" />
      <path d="M118 30 H190 M170 86 H190" stroke={c} strokeWidth="2" strokeDasharray="5 4" /><path d="M186 36 V80" stroke={c} strokeWidth="3" /><path d="M180 44 l6-10 6 10 M180 72 l6 10 6-10" fill={c} />
      {node(118, 30, c)}{node(72, 86, c)}{node(170, 86, c)}<path d="M72 86 V102 M170 86 V102" stroke={c} strokeWidth="1.5" strokeDasharray="3 3" />
    </>}
    {kind === 'plan' && <>
      <rect width="240" height="140" fill={`url(#g-${kind})`} />
      <path d="M0 122 Q70 108 130 120 T240 116 V140 H0Z" fill="#cfe9d4" />
      <path d="M70 52 L132 34 L176 74 L150 118 L84 106 Z M70 52 L120 82 L176 74 M120 82 L150 118 M120 82 L84 106" fill="none" stroke={c} strokeWidth="2.6" />
      {[[70, 52], [132, 34], [176, 74], [150, 118], [84, 106]].map(([x, y]) => <g key={x}>{node(x, y, '#1f6fd1', 7)}</g>)}
      <circle cx="120" cy="82" r="14" fill="none" stroke={c} strokeWidth="2.5" /><path d="M120 62 V102 M100 82 H140" stroke={c} strokeWidth="2" /><circle cx="120" cy="82" r="6" fill={c} opacity=".5" />
    </>}
    {kind === 'tank' && <>
      <rect x="0" y="118" width="240" height="22" fill="#d9dee5" />
      <rect x="62" y="58" width="116" height="62" fill="#e9eef3" stroke="#9aa7b5" strokeWidth="2" />
      {[70, 82, 94, 106].map(y => <path key={y} d={`M62 ${y} H178`} stroke="#c3ccd6" strokeWidth="1.5" />)}
      <path d="M58 58 Q120 30 182 58 Z" fill="#dfe5eb" stroke="#9aa7b5" strokeWidth="2" /><path d="M120 37 v-6" stroke="#9aa7b5" strokeWidth="3" />
      <path d="M150 116 L182 62 M158 116 L190 62" stroke="#6f7d8c" strokeWidth="1.8" />{[0, 1, 2, 3, 4, 5].map(i => <path key={i} d={`M${154 + i * 5.4} ${108 - i * 9} h8`} stroke="#6f7d8c" strokeWidth="1.5" />)}
      <rect x="132" y="10" width="92" height="28" rx="6" fill={c} /><text x="178" y="30" textAnchor="middle" fill="#fff" fontWeight="800" fontSize="16" fontFamily="system-ui">API 653</text>
      <path d="M120 28 Q118 16 132 18" fill="none" stroke="#2f8fd8" strokeWidth="3" />
    </>}
    {kind === 'asaoka' && <>
      <path d="M30 18 V118 H226" fill="none" stroke="#1d4f91" strokeWidth="3" /><path d="M24 26 l6-10 6 10 M218 112 l10 6 -10 6" fill="#1d4f91" />
      <path d="M32 46 H220" stroke="#1d4f91" strokeWidth="1.2" strokeDasharray="5 5" opacity=".5" />
      <path d="M32 116 C52 80 70 64 100 56 S170 48 214 46" fill="none" stroke={c} strokeWidth="4" />
      {[[48, 90], [70, 68], [100, 56], [130, 51], [160, 48], [186, 47], [212, 46]].map(([x, y]) => <g key={x}>{node(x, y, '#1f6fd1', 6)}</g>)}
    </>}
    {kind === 'hst' && <>
      <path d="M0 52 H104 L120 120 H0Z" fill={`url(#w-${kind})`} />{[64, 80, 96].map(y => <path key={y} d={`M10 ${y} q10 -5 20 0 t20 0 t20 0`} stroke="#fff" strokeWidth="1.5" fill="none" opacity=".7" />)}
      <path d="M100 30 H132 L176 120 H104 Z" fill="#cfd6de" stroke="#8a96a3" strokeWidth="2" /><rect x="96" y="24" width="40" height="8" fill="#b8c1cb" />
      <path d="M176 120 H240 V100 Q210 96 176 104Z" fill="#9fd3c4" />
      <path d="M196 30 V120" stroke="#29527f" strokeWidth="4" /><rect x="186" y="34" width="20" height="26" rx="3" fill="#fff" stroke="#29527f" strokeWidth="2" /><rect x="190" y="39" width="12" height="7" fill={c} />
      {[0, 1, 2].map(i => <path key={i} d={`M${186 - i * 6} ${22 - i * 6} q10 -${8 + i * 4} 20 0`} fill="none" stroke={c} strokeWidth="2.5" />)}
    </>}
    {kind === 'structure' && <>
      <rect x="0" y="112" width="240" height="28" fill="#d8cdbb" />
      <path d="M70 36 H170 V112 H70 Z" fill="#e8e4f6" stroke="#8b7fbf" strokeWidth="2" />{[50, 66, 82, 98].map(y => [84, 112, 140].map(x => <rect key={`${x}${y}`} x={x} y={y} width="16" height="10" fill="#b7aee0" />))}
      <path d="M56 112 Q120 126 184 112" fill="none" stroke={c} strokeWidth="3" strokeDasharray="6 4" />
      {[[70, 114], [120, 120], [170, 114]].map(([x, y]) => <g key={x}>{node(x, y, c, 6)}</g>)}
      <path d="M206 54 V96" stroke={c} strokeWidth="3" /><path d="M199 88 l7 12 7-12" fill={c} /><text x="206" y="48" textAnchor="middle" fontSize="13" fontWeight="800" fill={c} fontFamily="system-ui">Δs</text>
    </>}
    {kind === 'excavation' && <>
      <path d="M0 52 H80 V122 H160 V52 H240 V140 H0Z" fill="#d6b98f" /><path d="M80 52 V122 H160 V52" fill="#f1e3cc" />
      <path d="M78 46 V124 M162 46 V124" stroke="#5d6a78" strokeWidth="5" /><path d="M82 72 H158 M82 96 H158" stroke="#8a96a3" strokeWidth="3" />
      <path d="M0 52 Q40 52 76 64 M164 64 Q200 52 240 52" fill="none" stroke={c} strokeWidth="3" strokeDasharray="6 4" />
      {[[22, 53], [50, 57], [190, 57], [218, 53]].map(([x, y]) => <g key={x}>{node(x, y, '#1f6fd1', 5.5)}</g>)}
      <path d="M120 22 V44" stroke={c} strokeWidth="3" /><path d="M113 38 l7 12 7-12" fill={c} />
    </>}
    {kind === 'seepage' && <>
      <path d="M0 58 H70 L110 122 H0Z" fill={`url(#w-${kind})`} />
      <path d="M60 40 H130 L210 122 H20 Z" fill="#d9c7a3" stroke="#a08756" strokeWidth="2" />
      <path d="M66 58 Q120 70 150 92 T206 116" fill="none" stroke={c} strokeWidth="3" strokeDasharray="7 5" />
      {[[100, 46, 66], [140, 50, 86], [176, 70, 104]].map(([x, top, y]) => <g key={x}><path d={`M${x} ${top} V${y + 10}`} stroke="#29527f" strokeWidth="3" />{node(x, y, c, 6)}</g>)}
      <path d="M210 122 H240" stroke="#2f8fd8" strokeWidth="4" />
    </>}
  </svg>
}

export function ArtCard({ kind, title, sub, onClick, badge }: { kind: ArtKind; title: string; sub?: string; onClick: () => void; badge?: string }) {
  return <button type="button" className={'art-card k-' + kind} onClick={onClick}>
    <span className="art-pic"><ModuleArt kind={kind} />{badge && <span className="art-badge">{badge}</span>}</span>
    <span className="art-name">{title}</span>
    {sub && <span className="art-sub">{sub}</span>}
  </button>
}
