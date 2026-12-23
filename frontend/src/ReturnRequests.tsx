import { SalesDocument } from './SalesDocuments'
import { useRef, useState, type FormEvent } from 'react'
import { api } from './api'
import { History } from './History'

const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
const statuses = ['Pending', 'Approved', 'Rejected', 'Received', 'Refunded', 'Cancelled']
type Line = { sku: string; productName: string; unitPrice: number; quantity: number }
type Request = {
  id: number; version: number; orderNumber: string; customerEmail: string; status: string
  createdUtc: string; reason: string; rejectionReason: string | null; amount: number; receiptId: number | null
  items: (Line & { saleLineId: number; purchased: number; received: number | null; resellable: number | null })[]
}
export type ReturnOrder = {
  id: number; returnVersion: number; requests: Request[]
  items: (Line & { id: number; available: number; lineTotal: number })[]
}

function Summary({ request: r }: { request: Request }) {
  return <>
    <div className="request-heading">
      <strong>Return #{r.id} · {usd.format(r.amount)}</strong>
      <span className="pill good">{r.status}</span>
      <small>{new Date(r.createdUtc).toLocaleDateString()}</small>
    </div>
    <p>{r.items.map(l => l.received === null ? l.productName + ' × ' + l.quantity
      : l.productName + ' · ' + l.received + ' received of ' + l.quantity + ' requested').join(' · ')}</p>
    <p>Reason · {r.reason}</p>
    {r.rejectionReason && <p><strong>Reason for rejection</strong> · {r.rejectionReason}</p>}
    {r.receiptId && <p>Refund recorded · Receipt #{r.receiptId}. See My orders for payment details.</p>}
  </>
}

function CustomerRequest({request:r,refresh}:{request:Request;refresh:()=>void}) {
  const [error,setError]=useState('')
  const [busy,setBusy]=useState(false)
  async function withdraw() {
    setBusy(true)
    try {
      await api('/return-requests/'+r.id+'/cancel',{method:'POST',body:JSON.stringify({version:r.version})})
      refresh()
    } catch(e) {setError((e as Error).message)}
    finally {setBusy(false)}
  }
  return <div className="request-summary">
    <Summary request={r}/>
    {r.status==='Approved' && <p>Contact the store to arrange the return.</p>}
    {r.status==='Received' && <p>Your items have been inspected. Refund processing is pending.</p>}
    {['Pending','Approved'].includes(r.status) && <button className="button subtle" disabled={busy} onClick={withdraw}>Withdraw request</button>}
    {error && <p role="alert">{error}</p>}
  </div>
}

export function CustomerReturns({ order, refresh, hideHistory }: { hideHistory?:boolean; order: ReturnOrder; refresh: () => Promise<void> }) {
  const [editing, setEditing] = useState(false)
  const [counts, setCounts] = useState<Record<number, string>>({})
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const eligible = order.items.filter(l => l.available > 0)
  const items = eligible.map(l => ({ saleLineId: l.id, quantity: Number(counts[l.id] || 0) })).filter(l => l.quantity > 0)
  const cents = eligible.reduce((sum, l) => sum + Math.round(l.unitPrice * 100) * Number(counts[l.id] || 0), 0)

  async function send() {
    if (busy) return
    setBusy(true); setError('')
    try {
      const path = '/orders/' + order.id + '/return-requests'
      await api(path, { method: 'POST', body: JSON.stringify({
        version: order.returnVersion, items, reason: reason.trim(),
      }) })
      await refresh()
    } catch (e) { setError((e as Error).message) }
    finally { setBusy(false) }
  }

  return <div className="customer-returns">
    {!hideHistory && order.requests.map(r=><CustomerRequest key={r.id} request={r} refresh={refresh}/>)}
    {!!eligible.length && (!editing
      ? <button type="button" className="button subtle" onClick={() => setEditing(true)}>Request return</button>
      : <form className="request-form" onSubmit={e => { e.preventDefault(); void send() }}>
        <h3>Request a return</h3>
        <p>Choose the quantities to return. The store will review your request before you send anything back.</p>
        {eligible.map(l => <label className="request-line" key={l.id}>
          <span>{l.productName} · {usd.format(l.unitPrice)} each <small>{l.available} available</small></span>
          <input type="number" min="0" max={l.available} step="1" placeholder="0" value={counts[l.id] ?? ''}
            onChange={e => setCounts({ ...counts, [l.id]: e.target.value })} />
        </label>)}
        <label>Reason for return<textarea required maxLength={300} value={reason} onChange={e => setReason(e.target.value)} /></label>
        <div className="request-actions"><strong>Requested refund · {usd.format(cents / 100)}</strong>
          <button className="button subtle" disabled={busy} type="button" onClick={() => setEditing(false)}>Cancel</button>
          <button className="button primary" disabled={busy || !items.length || !reason.trim()}>Submit request</button>
        </div>
      </form>)}
    {error && <p role="alert">{error}</p>}
  </div>
}

function Review({ request: r, done }: { request: Request; done: (result: Request) => void }) {
  const [reason, setReason] = useState('')
  const [counts, setCounts] = useState<Record<number, string>>({})
  const [arrivals, setArrivals] = useState<Record<number, string>>({})
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const dialog = useRef<HTMLDialogElement>(null)
  const [next, setNext] = useState('')
  const inspection = Object.fromEntries(r.items.map(l => {
    const received = Number(arrivals[l.saleLineId] || NaN)
    const resellable = received === 0 ? 0 : Number(counts[l.saleLineId] || NaN)
    const valid = Number.isInteger(received) && received >= 0 && received <= l.quantity
      && Number.isInteger(resellable) && resellable >= 0 && resellable <= received
    return [l.saleLineId, { received, resellable, valid }]
  }))
  const validCounts = Object.values(inspection).every(i => i.valid)
  const receivedUnits = Object.values(inspection).reduce((sum, i) => sum + i.received, 0)
  const refundCents = r.items.reduce((sum, l) => sum + Math.round(l.unitPrice * 100) * inspection[l.saleLineId].received, 0)
  const stockUnits = Object.values(inspection).reduce((sum, i) => sum + i.resellable, 0)
  const restock = r.items.reduce((n, l) => n + (l.resellable ?? 0), 0)

  function review(status: string) {
    setNext(status)
    dialog.current?.showModal()
  }
  async function confirm(e: FormEvent) {
    e.preventDefault()
    if (busy) return
    setError(''); setBusy(true)
    try {
      const result = await api<Request>('/return-requests/' + r.id, {
        method: 'PUT', body: JSON.stringify({ version: r.version, status: next,
          reason: next === 'Rejected' ? reason.trim() : undefined,
          inspection: next === 'Received' ? Object.fromEntries(r.items.map(l => {
            const { received, resellable } = inspection[l.saleLineId]
            return [l.saleLineId, { received, resellable }]
          })) : undefined }),
      })
      dialog.current?.close()
      done(result)
    } catch (e) { dialog.current?.close(); setError((e as Error).message) }
    finally { setBusy(false) }
  }
  return <article className="order-card request-form">
    <strong>{r.orderNumber} · {r.customerEmail}</strong>
    <Summary request={r} />
    {r.receiptId && <div><SalesDocument kind="credit" id={r.receiptId} /></div>}
    {r.status === 'Pending' && <div className="request-actions">
      <button disabled={busy} className="button subtle" onClick={() => review('Rejected')}>Reject</button>
      <button disabled={busy} className="button primary" onClick={() => review('Approved')}>Approve</button>
    </div>}
    {r.status === 'Approved' && <button disabled={busy} className="button primary" onClick={() => review('Received')}>Receive & inspect</button>}
    {['Received', 'Refunded'].includes(r.status) && <p>Resellable · {r.items.map(l => l.sku + ' × ' + l.resellable + ' · Damaged × ' + (l.received! - l.resellable!)).join(' · ')}</p>}
    {r.status === 'Received' && <button disabled={busy} className="button primary" onClick={() => review('Refunded')}>Record refund</button>}
    {error && <p role="alert">{error}</p>}
    <dialog ref={dialog} className={'refund-dialog' + (next === 'Received' ? ' inspection-dialog' : '')} aria-label="Review return request" onCancel={e => { if (busy) e.preventDefault() }}>
      <form onSubmit={confirm}>
        <h2>{({ Approved: 'Approve return', Rejected: 'Reject return', Received: 'Inspect returned items', Refunded: 'Review refund' } as Record<string,string>)[next]}</h2>
        <p>{r.orderNumber} · Return #{r.id}</p>
        {next === 'Received' ? <>
          <div className="inspection-example">Example · If the customer requested 2 but sent back 1, enter 1 received. Enter 1 resellable if it’s in good condition, or 0 if damaged.</div>
          {r.items.map(l => {
            const id = l.saleLineId
            const { received, resellable, valid } = inspection[id]
            return <fieldset key={id} className="inspection-item">
              <legend>{l.productName} · {l.sku}</legend>
              <p>Purchased {l.purchased} · Requested {l.quantity} · {usd.format(l.unitPrice)} each</p>
              <div className="inspection-inputs">
                <label>Received quantity
                  <input type="number" min="0" max={l.quantity} required placeholder={'0–' + l.quantity}
                    value={arrivals[id] ?? ''} onChange={e => {
                      setArrivals({ ...arrivals, [id]: e.target.value })
                      setCounts({ ...counts, [id]: '' })
                    }} />
                  <small>How many did you physically receive? Enter 0 if none arrived.</small>
                </label>
                <label>Resellable quantity
                  <input type="number" min="0" max={received || 0} required
                    disabled={!Number.isInteger(received) || received <= 0 || received > l.quantity}
                    placeholder="0" value={received === 0 ? '0' : counts[id] ?? ''}
                    onChange={e => setCounts({ ...counts, [id]: e.target.value })} />
                  <small>How many of those can you sell again? Enter 0 if all are damaged.</small>
                </label>
              </div>
              {arrivals[id] && (received < 0 || received > l.quantity || !Number.isInteger(received))
                ? <p role="alert">Enter a whole number from 0 to {l.quantity}.</p>
                : counts[id] && !valid && <p role="alert">Enter a whole number from 0 to {received}.</p>}
              <div className="inspection-result">
                <span>Damaged · {valid ? received - resellable : '—'}</span>
                <span>Not received · {valid ? l.quantity - received : '—'}</span>
              </div>
            </fieldset>
          })}
          <div aria-live="polite">
            <div className="refund-total"><strong>Refund amount</strong>
              <strong>{Number.isSafeInteger(refundCents) && r.items.every(l => inspection[l.saleLineId].received >= 0 && inspection[l.saleLineId].received <= l.quantity && Number.isInteger(inspection[l.saleLineId].received)) ? usd.format(refundCents / 100) : '—'}</strong>
            </div>
            {validCounts && (receivedUnits === 0 ? <p role="alert">At least one item must arrive before you confirm.</p>
              : <strong>Units to add back to stock · {stockUnits}</strong>)}
          </div>
        </> : <ul>{r.items.map(l => <li key={l.saleLineId}>
          <div><strong>{l.productName}</strong><small>{l.sku} · {l.received ?? l.quantity} × {usd.format(l.unitPrice)}</small></div>
          <strong>{usd.format((l.received ?? l.quantity) * l.unitPrice)}</strong>
        </li>)}</ul>}
        {next === 'Rejected' && <label>Reason shown to customer<textarea required maxLength={300} value={reason} onChange={e => setReason(e.target.value)} /></label>}
        <div className="refund-note">
          {next === 'Approved' && 'The customer can now arrange the return. Stock and revenue stay unchanged.'}
          {next === 'Rejected' && 'The customer will see your explanation in My Orders.'}
          {next === 'Received' && 'These counts are final. All received items qualify for a refund, including damaged items. Missing items require a new request. Stock changes when you record the refund.'}
          {next === 'Refunded' && 'Record ' + usd.format(r.amount) + ' and restore ' + restock + ' units to stock. Stripe test orders queue a test refund. Other payments are handled separately.'}
        </div>
        <footer><button type="button" disabled={busy} className="button subtle" onClick={() => dialog.current?.close()}>Cancel</button>
          <button className="button primary" disabled={busy || (next === 'Received' && (!validCounts || !receivedUnits)) || (next === 'Rejected' && !reason.trim())}>
            {busy ? 'Saving…' : next === 'Refunded' ? 'Confirm Refund' : next === 'Received' ? 'Confirm inspection' : 'Confirm'}
          </button></footer>
      </form>
    </dialog>
  </article>
}

export function RequestQueue({ onStockChanged, target, liveRevision, onChange }: {
  onStockChanged: () => void; target?: number | 'pending'; liveRevision: number; onChange: () => void
}) {
  const [focusId, setFocusId] = useState(typeof target === 'number' ? target : undefined)
  const [notice,setNotice]=useState('')
  return <>
    {notice && <div role="status" className="alert success receipt-notice">{notice}</div>}
    <History<Request> name={focusId?'focusedRequest':target==='pending'?'pendingQueue':'queue'}
      key={focusId ?? 'list'} path="/return-requests" revision={liveRevision}
      title="Customer requests" dateLabel="Request date" placeholder="Order, email or request ID"
      statuses={focusId?undefined:statuses}
      extra={focusId?'requestId='+focusId:undefined}
      actions={focusId && <button className="button subtle" onClick={()=>setFocusId(undefined)}>← All requests</button>}>
      {(rows,reload)=><div className="orders-list">{rows.map(r=><Review key={r.id+'-'+r.version} request={r} done={updated=>{
        setNotice('Return #'+updated.id+' · '+updated.status)
        onChange()
        if(updated.status==='Refunded') onStockChanged()
        reload()
      }}/>)}</div>}
    </History>
  </>
}

export function MyRequests({revision,open}:{revision:number;open:(number:string)=>void}) {
  return <History<Request> name="requests" path="/return-requests/mine" title="My return requests"
    revision={revision} dateLabel="Request date" placeholder="Order number or request ID" statuses={statuses}>
    {(rows,reload)=><div className="orders-list">{rows.map(r=><article className="order-card" key={r.id}>
      <button className="button subtle" onClick={()=>open(r.orderNumber)}>View order {r.orderNumber} →</button>
      <div className="customer-returns"><CustomerRequest request={r} refresh={reload}/></div>
      {r.receiptId && <SalesDocument kind="credit" id={r.receiptId}/>}
    </article>)}</div>}
  </History>
}
