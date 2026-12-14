import { useState } from 'react'
import qrcode from 'qrcode-generator'
import { api, type Me } from '../api'
import { useT } from '../i18n'
import { ErrorBox, Modal } from '../ui'

/** QR vẽ ngay trên trình duyệt (ảnh data:) – khóa không gửi ra dịch vụ ngoài. */
function Qr({ text }: { text: string }) {
  const q = qrcode(0, 'M'); q.addData(text); q.make()
  return <img className="qr" src={q.createDataURL(5, 4)} alt="QR" width={q.getModuleCount() * 5 + 40} />
}

export function RecoveryCodes({ codes, onClose }: { codes: string[]; onClose: () => void }) {
  const t = useT()
  return (
    <Modal title={t('recoveryTitle')} onClose={onClose}>
      <div className="alert warn">{t('recoveryWarn')}</div>
      <pre className="pre codes">{codes.join('\n')}</pre>
      <div className="actions">
        <button type="button" onClick={() => { void navigator.clipboard?.writeText(codes.join('\n')) }}>{t('copy')}</button>
        <button type="button" className="primary" onClick={onClose}>{t('close')}</button>
      </div>
    </Modal>
  )
}

/** Đăng ký MFA: lấy khóa → quét QR → xác nhận mã → hiện mã khôi phục. */
export function MfaEnroll({ onDone }: { onDone: () => void }) {
  const t = useT()
  const [setup, setSetup] = useState<{ secretBase32: string; otpAuthUri: string } | null>(null)
  const [code, setCode] = useState('')
  const [codes, setCodes] = useState<string[] | null>(null)
  const [error, setError] = useState<unknown>(null)
  if (codes) return <RecoveryCodes codes={codes} onClose={onDone} />
  return (
    <div>
      <p>{t('mfaStep1')}</p>
      {!setup ? <button className="primary" onClick={async () => { setError(null); try { setSetup(await api.mfaSetup()) } catch (e) { setError(e) } }}>{t('mfaStart')}</button> : <>
        <p>{t('mfaStep2')}</p>
        <Qr text={setup.otpAuthUri} />
        <p className="small">{t('mfaKey')}: <code className="mono">{setup.secretBase32.replace(/(.{4})/g, '$1 ').trim()}</code></p>
        <form onSubmit={async e => { e.preventDefault(); setError(null); try { setCodes((await api.mfaEnable(code.trim())).recoveryCodes) } catch (err) { setError(err) } }}>
          <label>{t('mfaStep3')}<input required inputMode="numeric" autoComplete="one-time-code" maxLength={7} value={code} onChange={e => setCode(e.target.value)} /></label>
          <button type="submit" className="primary">{t('mfaConfirm')}</button>
        </form>
      </>}
      <ErrorBox error={error} />
    </div>
  )
}

/** Màn hình chặn cho AITOGY chưa đăng ký (máy chủ cũng chặn mọi API khác). */
export function MfaRequiredScreen({ me, onDone, onLogout }: { me: Me; onDone: () => void; onLogout: () => void }) {
  const t = useT()
  return (
    <div className="login-wrap">
      <section className="card login wide-card">
        <h2>{t('mfaRequiredTitle')}</h2>
        <p className="muted">{me.email} – {t('mfaRequiredText')}</p>
        <MfaEnroll onDone={onDone} />
        <div className="actions"><button onClick={onLogout}>{t('logout')}</button></div>
      </section>
    </div>
  )
}

/** Hộp "Bảo mật": trạng thái, tạo lại mã khôi phục, bật/tắt (tắt chỉ khi không bắt buộc). */
export function SecurityDialog({ me, onClose, onChanged }: { me: Me; onClose: () => void; onChanged: () => void }) {
  const t = useT()
  const [mode, setMode] = useState<'view' | 'enroll' | 'regen' | 'disable'>('view')
  const [code, setCode] = useState(''), [pwd, setPwd] = useState('')
  const [codes, setCodes] = useState<string[] | null>(null)
  const [forgot, setForgot] = useState(false)
  const [error, setError] = useState<unknown>(null)
  if (codes) return <RecoveryCodes codes={codes} onClose={() => { setCodes(null); onChanged(); onClose() }} />
  return (
    <Modal title={t('mfaTitle')} onClose={onClose}>
      <p>{t('status')}: <span className={'tag ' + (me.mfaEnabled ? 'ok' : 'off')}>{me.mfaEnabled ? t('mfaOn') : t('mfaOff')}</span>
        {me.mfaEnabled && <span className="muted small"> · {t('mfaRecoveryLeft')}: {me.mfaRecoveryCodesLeft}</span>}</p>
      {mode === 'view' && <div className="actions left">
        {!me.mfaEnabled && <button className="primary" onClick={() => setMode('enroll')}>{t('mfaStart')}</button>}
        {me.mfaEnabled && <button onClick={() => setMode('regen')}>{t('mfaNewRecovery')}</button>}
        {me.mfaEnabled && <button onClick={async () => { setError(null); try { await api.forgetDevice(); setForgot(true) } catch (err) { setError(err) } }}>{t('forgetDevice')}</button>}
        {me.mfaEnabled && me.role !== 'AITOGY_ADMIN' && <button className="danger" onClick={() => setMode('disable')}>{t('mfaDisable')}</button>}
      </div>}
      {forgot && <div className="alert ok">{t('forgotDevice')}</div>}
      {mode === 'enroll' && <MfaEnroll onDone={() => { onChanged(); onClose() }} />}
      {mode === 'regen' && <form onSubmit={async e => { e.preventDefault(); setError(null); try { setCodes((await api.mfaRecovery(code.trim())).recoveryCodes) } catch (err) { setError(err) } }}>
        <label>{t('mfaCode')}<input required inputMode="numeric" autoComplete="one-time-code" value={code} onChange={e => setCode(e.target.value)} /></label>
        <div className="actions"><button type="submit" className="primary">{t('mfaNewRecovery')}</button></div></form>}
      {mode === 'disable' && <form onSubmit={async e => { e.preventDefault(); setError(null); try { await api.mfaDisable(pwd, code.trim()); onChanged(); onClose() } catch (err) { setError(err) } }}>
        <label>{t('password')}<input type="password" required autoComplete="current-password" value={pwd} onChange={e => setPwd(e.target.value)} /></label>
        <label>{t('mfaCode')}<input required value={code} onChange={e => setCode(e.target.value)} /></label>
        <div className="actions"><button type="submit" className="danger">{t('mfaDisable')}</button></div></form>}
      <ErrorBox error={error} />
    </Modal>
  )
}
