import type { Shortage } from './StockAlerts'
import { History } from './History'
import { HistoryContext, defaults } from './historyState'
import { useContext, useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import { type PagedResult } from './Pagination'

type Supplier = { id: number; name: string }
type Product = { id: number; name: string; sku: string; stockQuantity: number }
type DraftLine = { product: Product; quantity: string; cost: string }
type Order = {
  id: number; orderNumber: string; supplierName: string; createdUtc: string
  createdByEmail: string; version: number; status: string; total: number
  items: { id: number; sku: string; productName: string; orderedQuantity: number
    receivedQuantity: number; remainingQuantity: number; unitCost: number; lineTotal: number }[]
}

const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
const cents = (line: DraftLine) => Number(line.quantity) * Math.round(Number(line.cost) * 100)

async function choices<T>(path: string, signal: AbortSignal) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const data = await api<PagedResult<T>>(path + '&pageSize=100&page=' + page, { signal })
    items.push(...data.items)
    if (page >= data.totalPages) return items
  }
}

function OrderForm({ onCancel, onCreated, onSuppliers, draft }: {
  draft?:Shortage
  onCancel: () => void; onCreated: (order: Order) => void; onSuppliers: () => void
}) {
  const [options, setOptions] = useState<{ suppliers: Supplier[]; products: Product[] }>()
  const [supplierId, setSupplierId] = useState(draft?.supplierId ? String(draft.supplierId):'')
  const [lines, setLines] = useState<DraftLine[]>(draft?[{product:draft,quantity:String(draft.suggested),cost:draft.unitCost?draft.unitCost.toFixed(2):''}]:[])
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const total = lines.reduce((sum, line) => sum + cents(line), 0)

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([
      choices<Supplier>('/suppliers?active=true', controller.signal),
      choices<Product>('/products?includeInactive=false', controller.signal),
    ]).then(([suppliers, products]) => setOptions({ suppliers, products }))
      .catch(e => { if (!controller.signal.aborted) setError(e.message) })
    return () => controller.abort()
  }, [])

  function change(line: DraftLine, patch: Partial<DraftLine>) {
    setLines(rows => rows.map(row => row === line ? { ...row, ...patch } : row))
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!lines.length || saving) return
    if (!Number.isSafeInteger(total)) { setError('Check the quantities and costs. The total is too large.'); return }
    setSaving(true)
    setError('')
    try {
      if(draft && lines.some(l=>l.product.id===draft.id)){
        const fresh=(await api<PagedResult<Shortage>>('/admin/stock-alerts?productId='+draft.id)).items[0]
        if(!fresh || fresh.suggested!==draft.suggested || fresh.incoming!==draft.incoming || fresh.stockQuantity!==draft.stockQuantity){
          setError('Stock or incoming quantities changed. Reopen Stock alerts to review the updated suggestion.')
          setSaving(false)
          return
        }
      }
      const items = lines.map(l => ({ productId: l.product.id, quantity: Number(l.quantity), unitCost: Number(l.cost) }))
      const order = await api<Order>('/purchase-orders', {
        method: 'POST', body: JSON.stringify({ supplierId: Number(supplierId), items }),
      })
      onCreated(order)
    } catch (e) {
      setError((e as Error).message)
      setSaving(false)
    }
  }

  return <form className="product-form po-form" onSubmit={submit}>
    <div className="form-title"><div><h2>New purchase order</h2>
      <p>{draft?'Suggested from the last 30 days. Check the supplier, quantity and price before creating this order.':'Stock changes only when you receive the delivery.'}</p></div>
      <button type="button" className="button subtle" disabled={saving} onClick={onCancel}>Cancel</button>
    </div>
    {!options && !error && <p>Loading suppliers and products…</p>}
    {options && (!options.suppliers.length
      ? <div className="empty">Add an active supplier first. <button type="button" className="button subtle" onClick={onSuppliers}>Manage suppliers</button></div>
      : !options.products.length ? <p>Add an active product in Inventory first.</p>
      : <fieldset disabled={saving}>
        <div className="supplier-contacts">
          <label>Supplier<select required value={supplierId} onChange={e => setSupplierId(e.target.value)}>
            <option value="">Choose supplier</option>
            {options.suppliers.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select></label>
          <label>Add product<select value="" onChange={e => {
            const product = options.products.find(p => p.id === Number(e.target.value))
            if (product) setLines([...lines, { product, quantity: '1', cost: '' }])
          }}>
            <option value="">Choose product by name or SKU</option>
            {options.products.map(p => <option key={p.id} value={p.id} disabled={lines.some(l => l.product.id === p.id)}>
              {p.name} · {p.sku}
            </option>)}
          </select></label>
        </div>
        {lines.map(line => <div key={line.product.id} className="po-line">
          <div><strong>{line.product.name}</strong><small>{line.product.sku} · {line.product.stockQuantity} in stock</small></div>
          <label>Quantity<input required type="number" min="1" max="2147483647" step="1" value={line.quantity}
            onChange={e => change(line, { quantity: e.target.value })} /></label>
          <label>Unit cost ($)<input required type="number" min="0.01" step="0.01" placeholder="0.00" value={line.cost}
            onChange={e => change(line, { cost: e.target.value })} /></label>
          <strong>{money.format(cents(line) / 100)}</strong>
          <button type="button" className="button subtle" aria-label={'Remove ' + line.product.name}
            onClick={() => setLines(lines.filter(row => row !== line))}>Remove</button>
        </div>)}
        <div className="po-footer"><strong>Order total · {money.format(total / 100)}</strong>
          <button className="button primary" disabled={!lines.length}>{saving ? 'Creating…' : 'Create purchase order'}</button>
        </div>
      </fieldset>)}
    {error && <div className="alert error" role="alert">{error}</div>}
  </form>
}

function Delivery({ order, onReceived, reload }: {
  order: Order; onReceived: (updated: Order, units: number) => void; reload: () => void
}) {
  const [editing, setEditing] = useState(false)
  const [quantities, setQuantities] = useState<Record<number, string>>({})
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const pending = order.items.filter(line => line.remainingQuantity > 0)
  const items = pending.map(line => ({ lineId: line.id, quantity: Number(quantities[line.id] || 0) }))
    .filter(item => item.quantity > 0)
  const units = items.reduce((sum, item) => sum + item.quantity, 0)

  async function receive(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!editing || saving || !units) return
    setSaving(true)
    setError('')
    try {
      const updated = await api<Order>('/purchase-orders/' + order.id + '/receipts', {
        method: 'POST', body: JSON.stringify({ version: order.version, items }),
      })
      onReceived(updated, units)
    } catch (e) {
      setError((e as Error).message)
      setSaving(false)
    }
  }

  return <form onSubmit={receive} className="delivery-receipt">
    {editing && <p>Enter only the units delivered today. Leave other quantities blank.</p>}
    <div className="table-wrap"><table><thead><tr>
      <th>PRODUCT</th><th>ORDERED</th><th>RECEIVED</th><th>REMAINING</th>
      {editing ? <th>RECEIVE NOW</th> : <><th>UNIT COST</th><th>TOTAL</th></>}
    </tr></thead>
      <tbody>{order.items.map(line => <tr key={line.id}>
        <td>{line.productName} · {line.sku}</td><td>{line.orderedQuantity}</td>
        <td>{line.receivedQuantity}</td><td>{line.remainingQuantity}</td>
        {editing ? <td>{line.remainingQuantity > 0
          ? <input aria-label={'Receive ' + line.sku} type="number" min="0" step="1"
              max={line.remainingQuantity} placeholder="0" disabled={saving} value={quantities[line.id] ?? ''}
              onChange={e => setQuantities({ ...quantities, [line.id]: e.target.value })} />
          : 'Complete'}</td>
          : <><td>{money.format(line.unitCost)}</td><td>{money.format(line.lineTotal)}</td></>}
      </tr>)}</tbody>
    </table></div>
    {error && <div className="alert error receipt-notice" role="alert">{error}
      <button type="button" className="button subtle" onClick={() => { setError(''); reload() }}>Refresh orders</button>
    </div>}
    {pending.length > 0 && <div className="po-footer">
      {editing ? <>
        <button type="button" disabled={saving} className="button subtle"
          onClick={() => { setEditing(false); setQuantities({}); setError('') }}>Cancel</button>
        <button type="button" disabled={saving} className="button subtle"
          onClick={() => setQuantities(Object.fromEntries(pending.map(l => [l.id, String(l.remainingQuantity)])))}>Fill remaining</button>
        <button className="button primary" disabled={saving || !units}>
          {saving ? 'Recording…' : 'Confirm receipt · ' + units + (units === 1 ? ' unit' : ' units')}
        </button>
      </> : <button type="button" className="button primary" onClick={() => setEditing(true)}>Receive stock</button>}
    </div>}
  </form>
}

export function PurchaseOrders({ onSuppliers, onStockChanged, startCreating = false, draft, clearDraft }: {
  draft?:Shortage; clearDraft:()=>void
  startCreating?: boolean
  onSuppliers: () => void; onStockChanged: () => void
}) {
  const [receipt, setReceipt] = useState<{ id: number; units: number }>()
  const [revision, reload] = useState(0)
  const [creating, setCreating] = useState(startCreating)
  const [created, setCreated] = useState<Order>()
  const {setLists}=useContext(HistoryContext)!
  return <>
    {creating && <OrderForm draft={draft} onSuppliers={onSuppliers} onCancel={() => {clearDraft();setCreating(false)}}
      onCreated={order => { clearDraft();setCreated(order); setLists(old=>({...old,purchases:defaults})); reload(n=>n+1); setCreating(false) }} />}
    {created && <div className="alert success" role="status">{created.orderNumber} created for {created.supplierName} · {money.format(created.total)}
      <button aria-label="Dismiss" onClick={() => setCreated(undefined)}>×</button></div>}
    <History<Order> name="purchases" path="/purchase-orders" revision={revision} title="Purchase history"
      dateLabel="Order date" placeholder="Order number or supplier" statuses={['Ordered','Partially received','Received']}
      actions={!creating && <button className="button primary" onClick={()=>{setCreating(true);setCreated(undefined)}}>＋ New purchase order</button>}>
      {rows=><div className="orders-list">{rows.map(o => <details key={o.id} className="order-card po-card">
          <summary><strong>{o.supplierName}</strong> · {o.orderNumber} · {new Date(o.createdUtc).toLocaleDateString()}
            <span className="pill good">{o.status}</span> <strong>{money.format(o.total)}</strong></summary>
          <p>Created by {o.createdByEmail}</p>
          <Delivery key={o.version} order={o} reload={() => reload(n => n + 1)}
            onReceived={(updated, units) => {
              reload(n=>n+1)
              setReceipt({ id: updated.id, units })
              onStockChanged()
            }} />
          {receipt?.id === o.id && <div className="alert success receipt-notice" role="status">
            Added {receipt.units} {receipt.units === 1 ? 'unit' : 'units'} to inventory. {o.status === 'Received' ? 'Delivery complete.' : 'More stock is outstanding.'}
            <button aria-label="Dismiss receipt" onClick={() => setReceipt(undefined)}>×</button>
          </div>}
        </details>)}</div>}
    </History>
  </>
}
