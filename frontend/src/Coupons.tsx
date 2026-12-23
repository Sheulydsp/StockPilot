import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import './Coupons.css'

type Coupon = {
  code:string; percentage:boolean; value:number; minimum:number; usageLimit:number|null
  expiresUtc:string|null; uses:number; active:boolean
}
export type Quote = { code:string; discount:number; total:number }
const usd = new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'})
const failure = (e:unknown)=>e instanceof Error ? e.message : 'Please try again.'

export function Coupons() {
  const [now,setNow] = useState(Date.now)
  useEffect(()=>{
    const timer = window.setInterval(()=>setNow(Date.now()),10000)
    return ()=>window.clearInterval(timer)
  },[])
  const [rows,setRows] = useState<Coupon[]>()
  const [busy,setBusy] = useState(false)
  const [error,setError] = useState('')
  const [percent,setPercent] = useState(true)
  const [revision,reload] = useState(0)
  useEffect(()=>{
    const c = new AbortController()
    api<Coupon[]>('/coupons',{signal:c.signal}).then(setRows).catch(e=>{if(!c.signal.aborted)setError(failure(e))})
    return ()=>c.abort()
  },[revision])
  async function save(path:string,body:unknown,form?:HTMLFormElement) {
    setBusy(true);setError('')
    try {
      await api('/coupons'+path,{method:form?'POST':'PUT',body:JSON.stringify(body)})
      if(form){form.reset();setPercent(true)}
      reload(n=>n+1)
    } catch(e){setError(failure(e))}
    finally{setBusy(false)}
  }
  function create(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = e.currentTarget
    const input = new FormData(form)
    const expiry = String(input.get('expiry'))
    void save('',{
      code:String(input.get('code')).trim(), percentage:percent, value:Number(input.get('value')),
      minimum:Number(input.get('minimum')), usageLimit:input.get('limit')?Number(input.get('limit')):null,
      expiresUtc:expiry?new Date(expiry).toISOString():null
    },form)
  }
  return <div className="buyer deals">
    <article className="buyer-box">
      <h2>Create coupon</h2>
      <form onSubmit={create}>
        <label>Code<input name="code" placeholder="SAVE20" required pattern="[a-zA-Z0-9_\\-]{3,32}" title="3–32 letters, digits, underscores or hyphens" maxLength={32}/></label>
        <label>Discount type<select value={percent?'percent':'fixed'} onChange={e=>setPercent(e.target.value==='percent')}>
          <option value="percent">Percentage</option><option value="fixed">Fixed amount</option>
        </select></label>
        <label>{percent?'Discount (%)':'Discount ($)'}<input required type="number" name="value" step="0.01" min="0.01" max={percent?99.99:999999999}/></label>
        <label>Minimum subtotal ($)<input type="number" name="minimum" defaultValue="0" min="0" step="0.01"/></label>
        <label>Usage limit<input type="number" name="limit" min="1" placeholder="Unlimited"/></label>
        <label>Expires (local time, optional)<input type="datetime-local" name="expiry"/></label>
        <button className="button primary" disabled={busy}>Create coupon</button>
      </form>
      <p>Each placed order counts once, including pending payments. Cancellations and refunds do not restore uses.</p>
    </article>
    {error && <div role="alert" className="alert error">{error}</div>}
    <article className="buyer-box">
      <div className="buyer-tools"><h2>Coupon usage</h2><button className="button subtle" onClick={()=>{setError('');reload(n=>n+1)}}>Refresh</button></div>
      {!rows ? <p>Loading coupons…</p> : !rows.length ? <p>No coupons yet.</p> : rows.map(c=>{
        const expired = c.expiresUtc && Date.parse(c.expiresUtc)<=now
        const spent = c.usageLimit && c.uses>=c.usageLimit
        return <div className="deal-row" key={c.code}>
          <div><b>{c.code}</b> · {c.percentage?c.value+'%':usd.format(c.value)} off
            <small>Minimum {usd.format(c.minimum)} · {c.expiresUtc?'Expires '+new Date(c.expiresUtc).toLocaleString():'No expiry'}</small></div>
          <div>{expired?'Expired':spent?'Limit reached':c.active?'Active':'Inactive'}
            <small>{c.uses} / {c.usageLimit ?? '∞'} uses</small></div>
          <button className="button subtle" disabled={busy || !!expired || !!spent}
            onClick={()=>save('/'+c.code+'/active',!c.active)}>{c.active?'Deactivate':'Activate'}</button>
        </div>
      })}
    </article>
  </div>
}

export function CouponBox({quote,code,change,apply,remove,busy}:{code:string;change:(value:string)=>void;quote?:Quote;apply:(code:string)=>Promise<void>;remove:()=>void;busy:boolean}) {
  const [error,setError] = useState('')
  async function submit(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    setError('')
    try {await apply(code.trim())}
    catch(e){setError(failure(e))}
  }
  return <div className="coupon-box">
    {quote ? <div role="status">
      <div className="buyer-tools"><span>Subtotal</span><b>{usd.format(quote.total+quote.discount)}</b></div>
      <div className="buyer-tools"><strong>{quote.code} · −{usd.format(quote.discount)}</strong>
        <button className="button subtle" disabled={busy} onClick={remove}>Remove coupon</button></div>
      <small>Discount applied. If you change your cart, reapply the code to update the total.</small>
    </div> : <form onSubmit={submit}>
      <input required name="code" disabled={busy} value={code} onChange={e=>{change(e.target.value);setError('')}} maxLength={32} placeholder="Coupon code" aria-label="Coupon code"/>
      <button className="button subtle" disabled={busy}>Apply coupon</button>
      {code.trim() && <button type="button" className="button subtle" disabled={busy} onClick={()=>{remove();setError('')}}>Clear code</button>}
    </form>}
    {!quote && code.trim() && !error && <p role="status">{busy?'Checking coupon…':'Apply this code to see your discount, or clear it to continue at full price.'}</p>}
    {error && <p role="alert">{error}</p>}
  </div>
}
