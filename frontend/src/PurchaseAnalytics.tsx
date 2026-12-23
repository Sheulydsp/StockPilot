import { useEffect, useState } from 'react'
import { api } from './api'
import { Pagination } from './Pagination'

type Values = {
  orderedUnits: number; receivedUnits: number; remainingUnits: number
  orderedValue: number; receivedValue: number; outstandingValue: number
}
type Totals = Values & { orderCount: number; openOrders: number }
type Row = Values & {
  orderNumber: string; createdUtc: string; supplierName: string; supplierId: number; status: string
}
type Report = {
  from: string; to: string; totals: Totals
  suppliers: { id: number; name: string; totals: Totals }[]
  orders: Row[]
}

const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
const date = (daysAgo: number) => new Date(Date.now() - daysAgo * 86400000).toISOString().slice(0, 10)

function csvField(value: string | number) {
  const text = String(value)
  const safe = /^\s*[=+@-]/.test(text) ? "'" + text : text
  return '"' + safe.replaceAll('"', '""') + '"'
}

function download(report: Report, orders: Row[]) {
  const header = ['Order number', 'Ordered UTC', 'Supplier ID', 'Supplier', 'Status', 'Ordered units',
    'Received units', 'Remaining units', 'Ordered USD', 'Received USD', 'Outstanding USD']
  const rows = orders.map(o => [o.orderNumber, o.createdUtc, o.supplierId, o.supplierName, o.status,
    o.orderedUnits, o.receivedUnits, o.remainingUnits, o.orderedValue.toFixed(2),
    o.receivedValue.toFixed(2), o.outstandingValue.toFixed(2)])
  const csv = [header, ...rows].map(row => row.map(csvField).join(',')).join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['\uFEFF', csv], { type: 'text/csv;charset=utf-8' }))
  link.download = 'purchases-' + report.from + '-to-' + report.to + '.csv'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000)
}

export function PurchaseAnalytics() {
  const [from, setFrom] = useState(() => date(29))
  const [to, setTo] = useState(() => date(0))
  const [range, setRange] = useState({ from, to })
  const [report, setReport] = useState<Report>()
  const [error, setError] = useState('')
  const [supplier, setSupplier] = useState('')
  const [openOnly, setOpenOnly] = useState(false)
  const [page, setPage] = useState(1)

  useEffect(() => {
    const controller = new AbortController()
    api<Report>('/analytics/purchases?' + new URLSearchParams(range), { signal: controller.signal })
      .then(data => { if (!controller.signal.aborted) setReport(data) })
      .catch(e => { if (!controller.signal.aborted) setError(e.message) })
    return () => controller.abort()
  }, [range])

  const orders = report?.orders.filter(o => (!supplier || String(o.supplierId) === supplier)
    && (!openOnly || o.remainingUnits > 0)) ?? []
  const totals = report?.totals
  const pageSize = 10
  return <>
    <form className="analytics-filters" onSubmit={event => {
      event.preventDefault()
      setError(''); setReport(undefined); setSupplier(''); setOpenOnly(false); setPage(1)
      setRange({ from, to })
    }}>
      <label>From<input type="date" required value={from} max={to} onChange={e => setFrom(e.target.value)} /></label>
      <label>To<input type="date" required value={to} min={from} onChange={e => setTo(e.target.value)} /></label>
      <button className="button primary">Apply dates</button>
      <span className="analytics-period">Order dates · {range.from} to {range.to} UTC</span>
    </form>
    {error ? <div className="alert error" role="alert">{error}</div> : !report || !totals
      ? <div className="empty" role="status">Loading purchases…</div>
      : !totals.orderCount ? <div className="panel empty">No purchase orders were placed during this period.</div>
      : <>
        <div className="metrics analytics-metrics purchase-metrics">
          <article><small>ORDERED VALUE</small><strong>{usd.format(totals.orderedValue)}</strong>
            <span>{totals.orderCount} orders · {totals.orderedUnits} units</span></article>
          <article><small>RECEIVED VALUE</small><strong>{usd.format(totals.receivedValue)}</strong>
            <span>{totals.receivedUnits} units received to date</span></article>
          <article><small>OUTSTANDING VALUE</small><strong>{usd.format(totals.outstandingValue)}</strong>
            <span>{totals.openOrders} open orders · {totals.remainingUnits} units due</span></article>
        </div>
        <section className="panel">
          <div className="panel-header"><div><h2>Purchases by supplier</h2>
            <p>Orders placed in the selected period, including deliveries received since then. Values use purchase costs.</p></div></div>
          <div className="table-wrap"><table><thead><tr>
            <th>SUPPLIER</th><th>ORDERS</th><th>ORDERED</th><th>RECEIVED</th><th>OUTSTANDING</th><th>UNITS RECEIVED</th>
          </tr></thead><tbody>{report.suppliers.map(s => <tr key={s.id}>
            <td><strong>{s.name}</strong></td><td>{s.totals.orderCount}</td>
            <td>{usd.format(s.totals.orderedValue)}</td><td>{usd.format(s.totals.receivedValue)}</td>
            <td>{usd.format(s.totals.outstandingValue)}</td>
            <td><progress className="receipt-progress" aria-label={'Units received from ' + s.name}
              value={s.totals.receivedUnits} max={s.totals.orderedUnits} /> {s.totals.receivedUnits} / {s.totals.orderedUnits}</td>
          </tr>)}</tbody></table></div>
        </section>
        <section className="panel">
          <div className="panel-header"><div><h2>Order report</h2><p>{orders.length} matching orders · CSV includes all matching pages</p></div>
            <button className="button primary" disabled={!orders.length} onClick={() => download(report, orders)}>Export CSV</button></div>
          <div className="list-toolbar">
            <label>Supplier<select value={supplier} onChange={e => { setSupplier(e.target.value); setPage(1) }}>
              <option value="">All suppliers</option>
              {report.suppliers.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select></label>
            <label><input type="checkbox" checked={openOnly} onChange={e => { setOpenOnly(e.target.checked); setPage(1) }} />Outstanding deliveries only</label>
          </div>
          {!orders.length ? <div className="empty">No orders match these filters.</div>
            : <div className="table-wrap"><table><thead><tr>
              <th>ORDER</th><th>DATE (UTC)</th><th>SUPPLIER</th><th>STATUS</th><th>UNITS DUE</th><th>ORDERED</th><th>OUTSTANDING</th>
            </tr></thead><tbody>{orders.slice((page - 1) * pageSize, page * pageSize).map(o => <tr key={o.orderNumber}>
              <td>{o.orderNumber}</td><td>{o.createdUtc.slice(0, 10)}</td><td>{o.supplierName}</td><td>{o.status}</td>
              <td>{o.remainingUnits}</td><td>{usd.format(o.orderedValue)}</td><td>{usd.format(o.outstandingValue)}</td>
            </tr>)}</tbody></table></div>}
          <Pagination info={{ page, pageSize, totalCount: orders.length, totalPages: Math.ceil(orders.length / pageSize) }} onPage={setPage} />
        </section>
      </>}
  </>
}
