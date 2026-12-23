import { useEffect, useState, type FormEvent } from 'react'
import { QRCodeSVG } from 'qrcode.react'
import { api } from './api'
import './TwoFactor.css'

const root = '/auth/two-factor'
type Status = {enabled:boolean; remaining:number}
type Action = 'setup'|'enable'|'disable'|'regenerate'
const titles = {setup:'Set up authenticator',enable:'Enable 2FA',disable:'Disable 2FA',regenerate:'Replace recovery codes'}

export function CodeField({recovery}:{recovery:boolean}) {
  return <label>{recovery?'Recovery code':'6-digit code'}
    <input key={String(recovery)} name="code" required inputMode={recovery?'text':'numeric'}
      pattern={recovery?undefined:'[0-9]{6}'} maxLength={recovery?32:6} autoComplete="one-time-code" spellCheck={false}/>
  </label>
}

export function TwoFactor({email}:{email:string}) {
  const [status,setStatus]=useState<Status>()
  const [action,setAction]=useState<Action>()
  const [secret,setSecret]=useState('')
  const [codes,setCodes]=useState<string[]>([])
  const [recovery,setRecovery]=useState(false)
  const [busy,setBusy]=useState(false)
  const [error,setError]=useState('')
  useEffect(()=>{
    const controller=new AbortController()
    api<Status>(root,{signal:controller.signal}).then(setStatus).catch(e=>{if(!controller.signal.aborted)setError(e.message)})
    return ()=>controller.abort()
  },[])
  function change(next?:Action) {
    setAction(next);setSecret('');setError('');setRecovery(false)
  }
  async function submit(event:FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if(!action || busy)return
    const fields=new FormData(event.currentTarget)
    const body=JSON.stringify({password:fields.get('password'),code:fields.get('code'),recovery})
    setBusy(true);setError('')
    try {
      if(action==='setup'){
        const result=await api<{key:string}>(root+'/setup',{method:'POST',body})
        setSecret(result.key);setAction('enable')
      }else{
        const result=await api<{codes:string[]}>(root+'/'+action,{method:'POST',body})
        setStatus({enabled:action!=='disable',remaining:result.codes.length})
        setCodes(result.codes);change()
      }
    } catch(e){setError(e instanceof Error?e.message:'Please retry.')}
    finally{setBusy(false)}
  }
  const uri='otpauth://totp/StockPilot:'+encodeURIComponent(email)+'?secret='+encodeURIComponent(secret)+'&issuer=StockPilot&digits=6&period=30'
  return <section className="buyer factor">
    <article className="buyer-box">
      <div className="buyer-tools"><h2>Authenticator app</h2>
        {status && <strong className={status.enabled?'factor-on':''}>{status.enabled?'Enabled':'Off'}</strong>}
      </div>
      <p>{email}</p>
      {error && <p role="alert" className="alert error">{error}</p>}
      {!status && !error && <p>Checking settings…</p>}
      {codes.length>0 ? <>
        <h3>Save your recovery codes</h3>
        <p>Each code works once. Save them in a private place away from your phone. You won’t see this list again.</p>
        <div className="factor-codes">{codes.map(code=><code key={code}>{code}</code>)}</div>
        <button className="button primary" onClick={()=>setCodes([])}>I saved my codes</button>
      </> : action ? <form key={action} onSubmit={submit}>
        {action==='enable' && <>
          <p>In Google Authenticator or Microsoft Authenticator, add an account and scan this QR code.</p>
          <QRCodeSVG value={uri} size={208} marginSize={4} title="StockPilot authenticator setup"/>
          <details><summary>Enter a setup key instead</summary>
            <p>Choose a time-based key. Keep this key private.</p><code>{secret}</code>
          </details>
          <p>Enter your password again and the current code from the app to finish.</p>
        </>}
        {action==='disable' && <p>Turning off 2FA removes the authenticator and all recovery codes.</p>}
        {action==='regenerate' && <p>Your existing recovery codes will stop working immediately.</p>}
        <input hidden readOnly autoComplete="username" value={email}/>
        <label>Current password<input type="password" required name="password" autoComplete="current-password"/></label>
        {action!=='setup' && <CodeField recovery={recovery}/>}
        {action==='disable' && <button className="button subtle" type="button" disabled={busy}
          onClick={()=>setRecovery(!recovery)}>{recovery?'Use authenticator':'Use a recovery code'}</button>}
        <div className="buyer-tools">
          <button className="button primary" disabled={busy}>{titles[action]}</button>
          <button type="button" className="button subtle" disabled={busy} onClick={()=>change()}>Cancel</button>
        </div>
      </form> : status?.enabled ? <>
        <p>Sign in with your password and an app code. You have {status.remaining} recovery codes left.</p>
        <p>Lost your phone? Use a spare recovery code and your password to disable 2FA, then set it up again.</p>
        <div className="buyer-tools">
          <button className="button subtle" onClick={()=>change('regenerate')}>Replace recovery codes</button>
          <button className="button subtle" onClick={()=>change('disable')}>Disable 2FA</button>
        </div>
      </> : status && <>
        <p>Require a six-digit code from your authenticator app after your password. Keep your phone nearby for setup.</p>
        <button className="button primary" onClick={()=>change('setup')}>Set up 2FA</button>
      </>}
    </article>
  </section>
}
