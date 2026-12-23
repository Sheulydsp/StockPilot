import {useState} from 'react'
import {paymentAction, type PaymentDetails} from './payments'
import './Payment.css'

export function Payment({order,admin=false,reload}:{order:PaymentDetails;admin?:boolean;reload:()=>void}) {
  const [busy,setBusy]=useState(false)
  const [error,setError]=useState('')
  if(!order.paymentStatus) return null
  const pending=order.paymentStatus==='Pending'
  async function act(action:'checkout'|'cancel'|'refresh'){
    if(action==='cancel'&&!window.confirm('Cancel this unpaid order and release the reserved items?')) return
    setBusy(true);setError('')
    try { await paymentAction(order.id,action); reload() }
    catch(e){setError((e as Error).message)}
    finally {setBusy(false)}
  }
  return <div className="test-payment">
    <strong>Stripe test · {order.paymentStatus==='Expired'?'Unpaid · Reservation released':order.paymentStatus}</strong>
    {order.paidUtc && <small>Paid {new Date(order.paidUtc).toLocaleString()}</small>}
    {pending && (admin?<p>Waiting for verified payment before fulfillment.</p>:<>
      <p>Complete your payment with a Stripe test card. No real money moves.</p>
      <div><button disabled={busy} className="button primary" onClick={()=>void act('checkout')}>Continue to Stripe</button>
        <button disabled={busy} className="button subtle" onClick={()=>void act('refresh')}>Check payment</button>
        <button disabled={busy} className="button subtle" onClick={()=>void act('cancel')}>Cancel unpaid order</button></div>
    </>)}
    {order.refunds?.map((r,i)=><p key={i}>Test refund · ${r.amount.toFixed(2)} · {r.state} · {new Date(r.createdUtc).toLocaleString()}</p>)}
    {error&&<p role="alert">{error}</p>}
  </div>
}
