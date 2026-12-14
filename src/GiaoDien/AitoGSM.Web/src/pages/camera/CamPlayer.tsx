import { useEffect, useRef, useState } from 'react'
import type HlsType from 'hls.js'
import { ApiError } from '../../api'
import { camApi, camError, type Cam, type CamPreview, type CamView } from '../../camera'
import { tx } from '../../lang/tx'

type Src = Pick<CamView, 'kind' | 'url' | 'token'> | CamPreview

/**
 * Trình phát HLS (QĐ Q4): hls.js gắn vé xem ngắn hạn ?t=… vào MỌI yêu cầu (danh sách phát + đoạn); giữ vé mỗi 60 s, đóng vé khi rời.
 * onFrame chỉ gọi khi trình duyệt ĐÃ GIẢI MÃ được khung hình (videoWidth &gt; 0) – dùng để kiểm chứng thật (AT-07), không dựa vào "cổng mở".
 */
export function CamPlayer({ src, onFrame, onFail, fit = 'contain', controls = false }: { src: Src; onFrame?: (w: number, h: number) => void; onFail?: (code: string) => void
  fit?: 'contain' | 'cover'; controls?: boolean }) {
  const ref = useRef<HTMLVideoElement>(null)
  const [state, setState] = useState<'loading' | 'playing' | 'error'>('loading')
  useEffect(() => {
    const v = ref.current; if (!v) return
    let hls: HlsType | null = null; let dead = false; let reported = false
    const token = src.token
    const withToken = (u: string) => token ? u + (u.includes('?') ? '&' : '?') + 't=' + encodeURIComponent(token) : u
    const frame = () => {
      if (!reported && v.videoWidth > 0) { reported = true; setState('playing'); onFrame?.(v.videoWidth, v.videoHeight) }
    }
    v.addEventListener('loadeddata', frame); v.addEventListener('playing', frame)
    void import('hls.js').then(({ default: Hls }) => {
      if (dead) return
      if (Hls.isSupported()) {
        hls = new Hls({ enableWorker: false, lowLatencyMode: true, maxBufferLength: 6, backBufferLength: 10,
          xhrSetup: (xhr, url) => { xhr.open('GET', withToken(url), true) } })
        hls.on(Hls.Events.ERROR, (_e, d) => { if (d.fatal) { setState('error'); onFail?.('VIDEO_UNAVAILABLE') } })
        hls.loadSource(withToken(src.url)); hls.attachMedia(v)
      } else if (v.canPlayType('application/vnd.apple.mpegurl') && !token) { v.src = src.url }
      else { setState('error'); onFail?.('CODEC_UNSUPPORTED') }
      void v.play().catch(() => { /* chặn tự phát – người dùng bấm */ })
    })
    const keep = token ? window.setInterval(() => { void camApi.keepalive(token).catch(() => { /* vé hết – ô sẽ báo lỗi */ }) }, 60000) : 0
    return () => {
      dead = true; window.clearInterval(keep); v.removeEventListener('loadeddata', frame); v.removeEventListener('playing', frame)
      hls?.destroy(); v.removeAttribute('src'); v.load()
      if (token) void camApi.close(token).catch(() => { /* đã hết hạn */ })
    }
  }, [src.url, src.token]) // eslint-disable-line react-hooks/exhaustive-deps
  return <div className="cam-video">
    <video ref={ref} muted playsInline autoPlay controls={controls} style={{ objectFit: fit }} />
    {state === 'loading' && <span className="cam-over">{tx('Đang tải hình…')}</span>}
    {state === 'error' && <span className="cam-over err">{tx('Không phát được hình')}</span>}
  </div>
}

/** Một ô xem: tự xin vé (ô nhỏ = luồng phụ; toàn màn hình = luồng chính, vượt giới hạn thì tự lùi về luồng phụ – AC-STREAM-01). */
export function CamTile({ projectId, cam, main, onOpen }: { projectId: string; cam: Cam; main?: boolean; onOpen?: () => void }) {
  const [view, setView] = useState<CamView | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [note, setNote] = useState<string | null>(null)
  useEffect(() => {
    let live = true; setView(null); setErr(null); setNote(null)
    const ask = async (q: 'sub' | 'main') => {
      try { const v = await camApi.view(projectId, cam.cameraId, q); if (live) setView(v) }
      catch (e) {
        if (e instanceof ApiError && e.code === 'RATE_LIMITED' && q === 'main') { if (live) setNote(tx('Đường truyền yếu / đủ luồng – đang xem chất lượng thấp')); return ask('sub') }
        if (live) setErr(e instanceof ApiError ? e.code : 'INTERNAL_ERROR')
      }
    }
    void ask(main ? 'main' : 'sub')
    return () => { live = false }
  }, [projectId, cam.cameraId, main])
  return <div className={'cam-tile' + (onOpen ? ' link' : '')} onClick={onOpen} role={onOpen ? 'button' : undefined} tabIndex={onOpen ? 0 : undefined}
    onKeyDown={e => { if (onOpen && e.key === 'Enter') onOpen() }}>
    {view ? <CamPlayer src={view} fit={main ? 'contain' : 'cover'} onFail={c => setErr(c)} /> : <div className="cam-video"><span className={'cam-over' + (err ? ' err' : '')}>{err ? camError(err) : tx('Đang kết nối…')}</span></div>}
    <div className="cam-cap"><b>{cam.displayName}</b>{note && <span className="small muted"> · {note}</span>}</div>
  </div>
}
