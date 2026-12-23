import { SalesDocument } from './SalesDocuments'
import { RequestQueue } from './ReturnRequests'
import { useRef, useState, type FormEvent } from 'react'
import { api } from './api'
import { History } from './History'

type SaleLine = {
  id: number; sku: string; productName: string; quantity: number; returnedQuantity: number; available: number; unitPrice: number
}
type Receipt = {
  id: number; amount: number; createdUtc: string; reason: string; actorEmail: string
  items: { saleLineId: number; quantity: number }[]
}
type Sale = {
  id: number; orderNumber: string; createdUtc: string; customerEmail: string | null
  total: number; version: number; items: SaleLine[]; returns: Receipt[]
}
const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })

function ReturnForm({ sale, saved, reload }: { sale: Sale; saved: (s: Sale) => void; reload: () => void }) {
  const [quantities, setQuantities] = useState<Record<number, string>>({})
  const [reason, setReason] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const dialog = useRef<HTMLDialogElement>(null)
  const selected = sale.items.map(line => {
    const quantity = Number(quantities[line.id] || 0)
    return { line, quantity, cents: Math.round(line.unitPrice * 100) * quantity }
  }).filter(item => item.quantity > 0)
  const items = selected.map(({ line, quantity }) => ({ saleLineId: line.id, quantity }))
  const total = usd.format(selected.reduce((sum, item) => sum + item.cents, 0) / 100)
  const complete = sale.items.every(l => !l.available)

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!saving && items.length && reason.trim()) dialog.current?.showModal()
  }

  async function confirmRefund() {
    if (saving || !dialog.current?.open) return
    dialog.current.close()
    setError('')
    setSaving(true)
    try {
      const updated = await api<Sale>('/returns/' + sale.id, {
        method: 'POST', body: JSON.stringify({ items, reason: reason.trim(), version: sale.version }),
      })
      saved(updated)
    } catch (e) {
      setError((e as Error).message)
      setSaving(false)
    }
  }

  return <form className="delivery-receipt return-form" onSubmit={submit}>
    <p>{sale.customerEmail ?? 'Walk-in sale'} · Original total {usd.format(sale.total)}</p>
    {!sale.customerEmail && <SalesDocument kind="receipt" id={sale.id} />}
    <div className="table-wrap"><table><thead><tr>
      <th>PRODUCT</th><th>SALE PRICE</th><th>SOLD</th><th>RETURNED</th><th>AVAILABLE</th><th>RETURN NOW</th>
    </tr></thead><tbody>{sale.items.map(l => {
      const remaining = l.available
      return <tr key={l.id}><td>{l.productName} · {l.sku}</td><td>{usd.format(l.unitPrice)}</td>
        <td>{l.quantity}</td><td>{l.returnedQuantity}</td><td>{remaining}</td>
        <td>{remaining ? <input aria-label={'Return ' + l.sku} type="number" min="0" max={remaining} step="1"
          disabled={saving} placeholder="0" value={quantities[l.id] ?? ''}
          onChange={e => setQuantities({ ...quantities, [l.id]: e.target.value })} /> : l.quantity === l.returnedQuantity ? 'Complete' : 'Reserved'}</td>
      </tr>
    })}</tbody></table></div>
    {sale.items.some(l => l.available + l.returnedQuantity < l.quantity) &&
      <p>Units reserved by open customer requests can only be processed under Customer requests.</p>}
    {!complete && <>
      <div className="po-footer">
        <label>Reason for return<input type="text" required maxLength={300} disabled={saving}
          placeholder="Why was the item returned?" value={reason} onChange={e => setReason(e.target.value)} /></label>
        <button className="button subtle" type="button" disabled={saving}
          onClick={() => setQuantities(Object.fromEntries(sale.items.map(l => [l.id, String(l.available)])))}>
          Return all remaining
        </button>
        <button className="button primary" disabled={saving || !items.length || !reason.trim()}>
          {saving ? 'Recording…' : 'Record refund · ' + total}
        </button>
      </div>
      <dialog ref={dialog} className="refund-dialog" aria-label="Review refund">
        <header>
          <span className="refund-icon" aria-hidden="true">↩</span>
          <div><h2>Review refund</h2><small>{sale.orderNumber}</small></div>
          <button type="button" aria-label="Close refund review" onClick={() => dialog.current?.close()}>×</button>
        </header>
        <ul>{selected.map(({ line, quantity, cents }) => <li key={line.id}>
          <div><strong>{line.productName}</strong><small>{line.sku} · {quantity} × {usd.format(line.unitPrice)}</small></div>
          <strong>{usd.format(cents / 100)}</strong>
        </li>)}</ul>
        <div className="refund-total"><strong>Refund total</strong><strong>{total}</strong></div>
        <div className="refund-reason"><strong>Reason</strong> {reason.trim()}</div>
        <div className="refund-note">Confirming restores these items to stock and records the refund. Stripe test orders queue a test refund. Other payments are handled separately.</div>
        <footer>
          <button type="button" className="button subtle" onClick={() => dialog.current?.close()}>Cancel</button>
          <button type="button" className="button primary" onClick={confirmRefund}>Confirm Refund</button>
        </footer>
      </dialog>
      <p>Only return items suitable for resale. Stock increases immediately. Stripe test orders queue a test refund. Other payments are handled separately.</p>
    </>}
    {error && <div role="alert" className="alert error">{error}
      <button type="button" onClick={reload}>Refresh</button></div>}
    {sale.returns.length > 0 && <section className="refund-history"><h3>Refund history</h3>
      {sale.returns.map(r => <article key={r.id}>
        <strong>#{r.id} · {usd.format(r.amount)}</strong> · {new Date(r.createdUtc).toLocaleString()} · {r.actorEmail}
        <p>{r.reason}</p>
        <SalesDocument kind="credit" id={r.id} />
        {r.items.map(i => <span key={i.saleLineId}>{sale.items.find(l => l.id === i.saleLineId)?.sku} × {i.quantity} </span>)}
      </article>)}
    </section>}
  </form>
}

export function SalesReturns({ onStockChanged, target, revision, onChange }: {
  onStockChanged: () => void; target?: number | 'pending'; revision: number; onChange: () => void
}) {
  const [queue, setQueue] = useState(target !== undefined)
  return <section className="analytics-view">
    <div className="report-switch" role="group" aria-label="Return workflow">
      <button aria-pressed={!queue} onClick={() => setQueue(false)}>Direct returns</button>
      <button aria-pressed={queue} onClick={() => setQueue(true)}>Customer requests</button>
    </div>
    {queue ? <RequestQueue target={target} liveRevision={revision} onChange={onChange} onStockChanged={onStockChanged} /> : <DirectReturns onStockChanged={onStockChanged} />}
  </section>
}

function DirectReturns({ onStockChanged }: { onStockChanged: () => void }) {
  const [history,setHistory]=useState(false)
  const [notice,setNotice]=useState('')
  const [revision,refresh]=useState(0)
  function saved(sale:Sale) {
    refresh(n=>n+1)
    setNotice(usd.format(sale.returns[0].amount) + ' refund recorded for ' + sale.orderNumber + '. Stock restored.')
    onStockChanged()
  }
  return <>
    {notice && <div role="status" className="alert success receipt-notice">{notice}
      <button onClick={() => setNotice('')} aria-label="Dismiss">×</button></div>}
    <History<Sale> name={history?'refunds':'direct'} path="/returns" title="Sales returns" revision={revision}
      dateLabel={history?'Latest refund date':'Sale date'} extra={'returnedOnly='+history} placeholder="Order, email, product or SKU"
      actions={<label><input type="checkbox" checked={history} onChange={e=>setHistory(e.target.checked)}/> With returns only</label>}>
      {rows=><div className="orders-list">{rows.map(s => <details key={s.id} className="order-card po-card return-card">
        <summary><strong>{s.orderNumber}</strong> · {new Date(s.createdUtc).toLocaleDateString()} · {s.customerEmail ?? 'Walk-in'}
          <span className="pill good">{s.items.some(l => l.available + l.returnedQuantity < l.quantity) ? 'Request open' : !s.returns.length ? 'Eligible' :
            s.items.every(l => l.quantity === l.returnedQuantity) ? 'Fully returned' : 'Partially returned'}</span>
          <strong>{usd.format(s.total)}</strong>
        </summary>
        <ReturnForm key={s.version} sale={s} saved={saved} reload={() => refresh(n => n + 1)} />
      </details>)}</div>}
    </History>
  </>
}
