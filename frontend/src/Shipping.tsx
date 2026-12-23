import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import './Shipping.css'

export type Rates = { standard:number; express:number|null; freeFrom:number|null }
export type Shipment = {shippingMethod:string|null;shippingFee:number;courier:string|null;trackingNumber:string|null}
export type Tracking = {courier:string;trackingNumber:string}
const usd = new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'})
const cost = (fee:number)=>fee===0?'Free':usd.format(fee)

export function ShippingSettings() {
  const [rates,setRates]=useState<Rates>()
  const [error,setError]=useState('')
  const [saved,setSaved]=useState(false)
  const [busy,setBusy]=useState(false)
  useEffect(()=>{
    const controller=new AbortController()
    api<Rates>('/shipping',{signal:controller.signal}).then(setRates)
      .catch(e=>{if(!controller.signal.aborted)setError(e.message)})
    return ()=>controller.abort()
  },[])
  async function save(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form=new FormData(e.currentTarget)
    const value=(key:string)=>form.get(key)?Number(form.get(key)):null
    setBusy(true);setError('');setSaved(false)
    try {
      const body={standard:value('standard'),express:value('express'),freeFrom:value('freeFrom')}
      setRates(await api<Rates>('/shipping',{method:'PUT',body:JSON.stringify(body)}))
      setSaved(true)
    } catch(e){setError(e instanceof Error?e.message:'Could not save rates.')}
    finally{setBusy(false)}
  }
  const input={type:'number',min:0,max:999999,step:0.01}
  return <section className="buyer deals">
    <article className="buyer-box">
      <h2>Delivery rates</h2>
      <p>Set flat rates in USD for new orders. Existing orders keep their original rates.</p>
      {rates && <form onSubmit={save} onChange={()=>setSaved(false)}>
        <label>Standard shipping ($)<input {...input} required name="standard" defaultValue={rates.standard}/></label>
        <label>Express shipping ($)<input {...input} name="express" defaultValue={rates.express??''} placeholder="Disabled"/></label>
        <label>Free standard shipping from ($)<input {...input} name="freeFrom" defaultValue={rates.freeFrom??''} placeholder="No threshold"/></label>
        <button className="button primary" disabled={busy}>Save rates</button>
      </form>}
      {error && <p className="alert error" role="alert">{error}</p>}
      {saved && <p role="status" className="alert success">Shipping rates saved.</p>}
      <p>Enter 0 for free delivery. Leave express blank to disable it. The free standard shipping threshold uses the subtotal after coupons.</p>
    </article>
    <article className="buyer-box"><h2>Dispatching orders</h2>
      <p>Open Orders and move a paid or demo order to Processing. Enter the courier and tracking number, then select Mark shipped. Update the status to Delivered when the courier confirms delivery.</p>
    </article>
  </section>
}

export function ShippingChoice({rates,method,choose,standard,refresh,busy,error}:{
  rates?:Rates;method:string;choose:(method:string)=>void;standard:number;refresh:()=>void;busy:boolean;error:string
}) {
  return <section className="shipping-choice">
    <div className="buyer-tools"><h3>Shipping</h3><button type="button" className="button subtle" onClick={refresh} disabled={busy}>Refresh rates</button></div>
    {error ? <p role="alert">{error}</p> : !rates ? <p>Checking rates…</p> : <>
      <label><input type="radio" name="shippingMethod" disabled={busy} checked={method==='Standard'} onChange={()=>choose('Standard')}/>Standard<b>{cost(standard)}</b></label>
      {rates.express!==null && <label><input type="radio" name="shippingMethod" disabled={busy} checked={method==='Express'} onChange={()=>choose('Express')}/>Express<b>{cost(rates.express)}</b></label>}
      {rates.freeFrom!==null && rates.standard>0 && <small>Free standard shipping from {usd.format(rates.freeFrom)} after discounts.</small>}
    </>}
  </section>
}

export function DeliveryInfo({order}:{order:Shipment & {status:string}}) {
  if(!order.shippingMethod && !order.courier)return null
  return <div className="delivery-info">
    {order.shippingMethod && <span>{order.shippingMethod} shipping · {cost(order.shippingFee)}</span>}
    {order.courier && <strong>{order.status} · {order.courier} · Tracking number {order.trackingNumber}</strong>}
  </div>
}

export function Dispatch({ship}:{ship:(details:Tracking)=>Promise<void>}) {
  const [busy,setBusy]=useState(false)
  async function submit(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const values=new FormData(e.currentTarget)
    setBusy(true)
    try {await ship({courier:String(values.get('courier')),trackingNumber:String(values.get('trackingNumber'))})}
    finally{setBusy(false)}
  }
  return <form className="dispatch" onSubmit={submit}>
    <label>Courier<input required name="courier" maxLength={80} placeholder="Courier name"/></label>
    <label>Tracking number<input required name="trackingNumber" maxLength={100} placeholder="Shipment reference"/></label>
    <button disabled={busy} className="button primary">Mark shipped</button>
  </form>
}
