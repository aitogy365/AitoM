// GD-v3 7.1 / 7.4 / 7.6: ngăn trái màn hình Đồ họa – cây bộ bản vẽ (3 nhóm thu gọn được, chấm cảnh báo, biểu tượng loại, 2 dòng) và danh sách «Chưa đặt» khi đặt cảm biến.
import { useMemo, useState } from 'react'
import { Icon } from '../../icons'
import { nhomLoai, type NhomLoai } from '../../bobanve'
import type { Dict } from './tudien'
import { extOf, groupOf, type Group, type MLine, type Sheet, type SPoint } from './kieu'

const GROUP_ICON: Record<Group, string> = { TMB: 'Map', MCD: 'ChartLine', MCN: 'Rows3' }

export function DhCay({ L, projectName, all, shown, sel, onOpen, q, setQ, alarmOnly, setAlarmOnly, onEnter, foot, lines, crsName }: {
  L: Dict; projectName: string; all: Sheet[]; shown: Sheet[]; sel: string; onOpen: (id: string) => void; q: string; setQ: (s: string) => void
  alarmOnly: boolean; setAlarmOnly: (v: boolean) => void; onEnter: () => void; foot: { sheets: number; placed: number; unplaced: number } | null
  lines: MLine[]; crsName: (id: string | null) => string | null
}) {
  const [shut, setShut] = useState<Set<Group>>(new Set())
  const toggle = (g: Group) => setShut(s => { const n = new Set(s); if (n.has(g)) n.delete(g); else n.add(g); return n })
  const line2 = (x: Sheet) => {
    const g = groupOf(x)
    if (g === 'TMB') return [L.plan, crsName(x.crsId), extOf(x)].filter(Boolean).join(' · ')
    if (g === 'MCD') { const l = lines.find(z => z.lineId === x.lineId); return [l?.description || l?.name, extOf(x)].filter(Boolean).join(' · ') }
    return [x.block, extOf(x)].filter(Boolean).join(' · ')
  }
  const empty = all.length === 0
  return <aside className="dv-tree">
    <b className="dv-tree-h">{L.setTitle(projectName)}</b>
    {!empty && <>
      <label className="dv-search"><Icon name="Search" size={14} /><input type="search" value={q} placeholder={L.search} aria-label={L.search} onChange={e => setQ(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter') onEnter() }} /></label>
      <label className="check small"><input type="checkbox" checked={alarmOnly} onChange={e => setAlarmOnly(e.target.checked)} /> {L.alarmOnly}</label>
    </>}
    <div className="dv-groups">
      {(['TMB', 'MCD', 'MCN'] as const).map(gk => {
        const list = shown.filter(x => groupOf(x) === gk)
        const total = all.filter(x => groupOf(x) === gk).length
        const closed = shut.has(gk)
        return <div key={gk} className="dv-group">
          <button type="button" className="dv-gh" aria-expanded={!closed} title={L.collapse} onClick={() => toggle(gk)}>
            <Icon name={closed ? 'ChevronRight' : 'ChevronDown'} size={14} /><span>{gk === 'TMB' ? L.gTMB : gk === 'MCD' ? L.gMCD : L.gMCN}</span><span className="dv-gn">{total}</span></button>
          {!closed && (total === 0 ? <p className="dv-none">{L.noSheet}</p> : list.map(x => {
            const red = (x.alarmRed ?? 0) > 0, warn = !red && ((x.alarmOrange ?? 0) + (x.alarmYellow ?? 0)) > 0
            return <button key={x.drawingId} type="button" className={'dv-node' + (x.drawingId === sel ? ' on' : '')} onClick={() => onOpen(x.drawingId)} aria-current={x.drawingId === sel ? 'true' : undefined}>
              <Icon name={GROUP_ICON[gk]} size={16} className="dv-ni" />
              <span className="dv-nt"><b>{[x.code, x.name].filter(Boolean).join(' · ')}</b><small>{line2(x)}</small></span>
              {(red || warn) && <i className={'dv-dot ' + (red ? 'r' : (x.alarmOrange ?? 0) > 0 ? 'o' : 'y')} title={L.alarmDot} />}
              <span className="dv-nc" title={L.sensorsOnSheet}>{x.sensorCount ?? 0}</span></button>
          }))}
        </div>
      })}
    </div>
    {foot && !empty && <p className="dv-foot">{L.foot(foot.sheets, foot.placed, foot.unplaced)}<br />{L.footKeys}</p>}
  </aside>
}

/** 7.4: ngăn trái khi đặt cảm biến – «Chưa đặt trên <mã> · n», tìm, nhóm theo loại, tay kéo. */
export function DhChuaDat({ L, code, unplaced, dragging, onDrag }: { L: Dict; code: string; unplaced: SPoint[]; dragging: string | null; onDrag: (p: SPoint | null) => void }) {
  const [q, setQ] = useState('')
  const groups = useMemo(() => {
    const k = q.trim().toLowerCase()
    const m = new Map<NhomLoai, SPoint[]>()
    for (const p of unplaced) {
      const g = nhomLoai(p)
      if (k && !p.code.toLowerCase().includes(k) && !L.grp[g].toLowerCase().includes(k) && !p.pointType.toLowerCase().includes(k)) continue
      m.set(g, [...(m.get(g) ?? []), p])
    }
    return (['PIEZO', 'JOINT', 'SETTLE', 'SEEP', 'LEVEL', 'OTHER'] as const).filter(g => m.has(g)).map(g => [g, m.get(g)!] as const)
  }, [unplaced, q, L])
  const LIMIT = 40
  let shown = 0
  const total = groups.reduce((a, [, l]) => a + l.length, 0)
  return <aside className="dv-tree">
    <b className="dv-tree-h">{L.unplacedOn(code, unplaced.length)}</b>
    <label className="dv-search"><Icon name="Search" size={14} /><input type="search" value={q} placeholder={L.searchUnplaced} aria-label={L.searchUnplaced} onChange={e => setQ(e.target.value)} /></label>
    <div className="dv-groups">
      {unplaced.length === 0 && <p className="dv-none">{L.allPlaced}</p>}
      {groups.map(([g, list]) => {
        if (shown >= LIMIT) return null
        const take = list.slice(0, LIMIT - shown); shown += take.length
        return <div key={g} className="dv-group"><div className="dv-gh static">{L.grp[g]}<span className="dv-gn">{list.length}</span></div>
          {take.map(p => <div key={p.pointId} className={'dv-chip' + (dragging === p.code ? ' on' : '')} draggable title={p.name}
            onDragStart={e => { e.dataTransfer.setData('text/aito-point', p.pointId); e.dataTransfer.effectAllowed = 'move'; onDrag(p) }} onDragEnd={() => onDrag(null)}>
            <Icon name="GripVertical" size={14} className="dv-grip" /><b className="mono">{p.code}</b><span className="muted">{L.dragIn}</span></div>)}
        </div>
      })}
    </div>
    {(total > shown || dragging) && <p className="dv-foot">{total > shown ? L.moreN(total - shown) : ''}{total > shown && dragging ? ' · ' : ''}{dragging ? L.dragging(dragging) : ''}</p>}
  </aside>
}
