import { useRef, useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import './ProfitReport.css'

type Value = number | null
type Totals = {
  sales: number; refunds: number; revenue: number; cogs: Value; damageLoss: Value
  grossProfit: Value; expenses: number; netProfit: Value; grossMargin: Value; netMargin: Value; missingCosts: number
}
type Cost = { id: number; sku: string; name: string; unitCost: Value }
type Line = Cost & { date: string; orderNumber: string; netUnits: number; damaged: number; missingCost: boolean }
type Report = {
  from: string; to: string; totals: Totals; months: { month: string; totals: Totals }[]
  products: Cost[]; lines: Line[]; expenses: { id: number; date: string; description: string; amount: number }[]
}
const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
const money = (n: Value) => n === null ? '—' : usd.format(n)
const margin = (n: Value) => n === null ? 'Margin unavailable' : n.toFixed(2) + '% margin'
const path = '/analytics/profit'
const today = () => new Date().toISOString().slice(0, 10)
function initialRange() {
  const now = new Date()
  const from = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() - 5, 1))
  return { from: from.toISOString().slice(0, 10), to: today() }
}

function exportReport(report: Report) {
  const row = (month: string, t: Totals) => [month, t.sales, t.refunds, t.revenue, t.cogs, t.grossProfit,
    t.grossMargin, t.damageLoss, t.expenses, t.netProfit, t.netMargin, t.missingCosts]
    .map(n => n === null ? 'Unavailable' : n).join(',')
  const csv = ['Month (UTC),Sales USD,Refunds USD,Net revenue USD,COGS USD,Gross profit USD,Gross margin %,Damage USD,Expenses USD,Net profit USD,Net margin %,Missing cost lines',
    ...report.months.map(m => row(m.month, m.totals)), row('Total ' + report.from + ' to ' + report.to, report.totals)]
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob([csv.join('\r\n')], { type: 'text/csv;charset=utf-8' }))
  link.download = 'stockpilot-profit-' + report.from + '-to-' + report.to + '.csv'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000)
}

function Summary({ data }: { data: Report }) {
  const t = data.totals
  const scale = data.months.reduce((n, m) => Math.max(n, m.totals.revenue, Math.abs(m.totals.netProfit ?? 0)), 1)
  const negative = data.months.some(m => (m.totals.netProfit ?? 0) < 0)
  function bar(value: Value, revenue = false) {
    const width = Math.abs(value ?? 0) / scale * (negative ? 50 : 100)
    return <div className="pl-track" aria-hidden="true">
      <i className={revenue ? 'revenue' : (value ?? 0) < 0 ? 'loss' : 'gain'}
        style={{ width: width + '%', left: ((negative ? 50 : 0) - ((value ?? 0) < 0 ? width : 0)) + '%' }} />
    </div>
  }
  return <>
    <div className="metrics">
      <article><small>NET REVENUE</small><strong>{money(t.revenue)}</strong><span>{money(t.refunds)} refunded</span></article>
      <article><small>COST OF GOODS SOLD</small><strong>{money(t.cogs)}</strong><span>Cost of units kept</span></article>
      <article><small>GROSS PROFIT</small><strong>{money(t.grossProfit)}</strong><span>{margin(t.grossMargin)}</span></article>
      <article><small>NET PROFIT</small><strong className={(t.netProfit ?? 0) < 0 ? 'negative' : ''}>{money(t.netProfit)}</strong><span>{margin(t.netMargin)}</span></article>
    </div>
    <div className="pl-columns">
      <section className="panel">
        <div className="panel-header"><div><h2>Monthly performance</h2><p>Net revenue and net profit in USD</p></div></div>
        <div className={'pl-chart' + (negative ? ' signed' : '')}>
          <div className="pl-month"><b>Month</b><div /><b>Revenue</b><b>Profit</b></div>
          {data.months.map(m => <div className="pl-month" key={m.month}>
            <time>{m.month}</time><div className="pl-bars">{bar(m.totals.revenue, true)}{bar(m.totals.netProfit)}</div>
            <strong className="revenue">{money(m.totals.revenue)}</strong>
            <strong className={(m.totals.netProfit ?? 0) < 0 ? 'negative' : 'positive'}>{money(m.totals.netProfit)}</strong>
          </div>)}
        </div>
      </section>
      <section className="panel">
        <div className="panel-header"><div><h2>Income statement</h2><p>{data.from} to {data.to} · UTC</p></div></div>
        <dl className="pl-statement">
          {([['Gross sales', t.sales], ['Less refunds', t.refunds], ['Net revenue', t.revenue],
            ['Less cost of goods sold', t.cogs], ['Gross profit', t.grossProfit], ['Less damaged returns', t.damageLoss],
            ['Less operating expenses', t.expenses], ['Net profit', t.netProfit]] as [string, Value][]).map(([label, value]) =>
            <div key={label} className={label.startsWith('Less') ? '' : 'subtotal'}><dt>{label}</dt><dd>{money(value)}</dd></div>)}
        </dl>
      </section>
    </div>
    <p className="pl-note">Returns adjust the original sale month. Net profit includes recorded costs and expenses only. A dash means a figure is unavailable.</p>
  </>
}

type Save = (route: string, body?: object, method?: string) => Promise<boolean>
function CostEditor({ item, scope, save, busy }: { item: Cost; scope: string; save: Save; busy: boolean }) {
  const [value, setValue] = useState(item.unitCost?.toFixed(2) ?? '')
  return <form className="cost-editor" onSubmit={e => {
    e.preventDefault()
    void save('/costs/' + scope + '/' + item.id, { unitCost: Number(value), previousCost: item.unitCost }, 'PUT')
  }}>
    <input aria-label={'Unit cost for ' + item.sku} required type="number" step="0.01" min="0" placeholder="Unknown"
      value={value} onChange={e => setValue(e.target.value)} />
    <button className="button subtle" disabled={busy || !value || Number(value) === item.unitCost}>Save</button>
  </form>
}

function Costs({ data, save, busy, products, administrator }: { administrator:boolean; products:boolean; data: Report; save: Save; busy: boolean }) {
  const [scope, setScope] = useState<'lines' | 'products'>(products ? 'products' : 'lines')
  const [search, setSearch] = useState('')
  const [missing, setMissing] = useState(products ? data.products.some(p=>p.unitCost===null) : data.totals.missingCosts > 0)
  const rows = (scope === 'lines' ? data.lines : data.products).filter(item => {
    const term = item.name + ' ' + item.sku + ('orderNumber' in item ? ' ' + item.orderNumber : '')
    return term.toLowerCase().includes(search.trim().toLowerCase()) &&
      (!missing || ('missingCost' in item ? item.missingCost : item.unitCost === null))
  })
  return <section className="panel">
    <div className="panel-header"><div><h2>Unit costs</h2>
      <p>{scope === 'lines' ? 'Unit costs at the time of each sale.'
        : 'Defaults apply to future sales. Receiving a delivery replaces the default with its unit cost.'}</p></div></div>
    <div className="list-toolbar">
      <label>Apply to<select value={scope} onChange={e => {
        setScope(e.target.value as 'lines' | 'products'); setMissing(false); setSearch('')
      }}><option value="lines">Sales in period</option><option value="products">Future sales</option></select></label>
      <label className="search"><input aria-label="Search costs" value={search} onChange={e => setSearch(e.target.value)} placeholder="Product, SKU or order" /></label>
      <label><input type="checkbox" checked={missing} onChange={e => setMissing(e.target.checked)} />Missing only</label>
    </div>
    <div className="table-wrap pl-scroll"><table><thead><tr>
      <th>PRODUCT</th><th>SKU</th><th>ORDER / DATE</th><th>NET UNITS</th><th>DAMAGED</th><th>UNIT COST (USD)</th>
    </tr></thead><tbody>{rows.map(item => {
      const line = 'orderNumber' in item ? item as Line : undefined
      return <tr key={scope + item.id}>
        <td>{item.name}</td><td>{item.sku}</td><td>{line ? line.orderNumber + ' · ' + line.date : 'Future sales'}</td>
        <td>{line?.netUnits ?? '—'}</td><td>{line?.damaged ?? '—'}</td>
        <td>{administrator ? <CostEditor key={String(item.unitCost)} item={item} scope={scope} save={save} busy={busy} /> : money(item.unitCost)}</td></tr>
    })}</tbody></table></div>
    {!rows.length && <div className="empty">No matching costs.</div>}
  </section>
}

function Expenses({ data, save, busy, administrator }: { administrator:boolean; data: Report; save: Save; busy: boolean }) {
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = e.currentTarget
    const fields = new FormData(form)
    if (await save('/expenses', { date: fields.get('date'), description: fields.get('description'), amount: Number(fields.get('amount')) })) form.reset()
  }
  return <section className="panel">
    <div className="panel-header"><div><h2>Operating expenses</h2><p>Overhead includes costs such as rent and delivery charges. Product costs are already included above.</p></div></div>
    {administrator && <form className="analytics-filters pl-expenses" onSubmit={submit}>
      <label>Date<input name="date" type="date" required min={data.from} max={data.to} defaultValue={data.to} /></label>
      <label>Description<input name="description" required pattern=".*\S.*" maxLength={160} placeholder="e.g. Store rent" /></label>
      <label>Amount (USD)<input name="amount" required type="number" min="0.01" step="0.01" placeholder="0.00" /></label>
      <button className="button primary" disabled={busy}>Add expense</button>
    </form>}
    <div className="analytics-list">{data.expenses.map(e => <div key={e.id}>
      <b>{e.description}<small>{e.date}</small></b><strong>{money(e.amount)}</strong>
      {administrator && <button className="button subtle" disabled={busy} onClick={() => {
        if (window.confirm('Void ' + e.description + ' (' + money(e.amount) + ')? It will be excluded from profit calculations.'))
          void save('/expenses/' + e.id + '/void')
      }}>Void</button>}
    </div>)}</div>
  </section>
}

export function ProfitReport({ initial, focus, administrator }: {administrator:boolean;initial?: {from:string;to:string}; focus?: 'costs'|'expense'}) {
  const [range, setRange] = useState(initial ?? initialRange)
  const [data, setData] = useState<Report>()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const jumped = useRef(false)
  useEffect(() => {
    if (!focus || !data || jumped.current) return
    jumped.current = true
    document.querySelector(focus === 'expense' ? '.pl-expenses' : '.pl-report .list-toolbar')?.scrollIntoView({block:'center'})
  }, [focus, data])
  const [revision, refresh] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    api<Report>(path + '?' + new URLSearchParams(range), { signal: controller.signal })
      .then(result => { if (!controller.signal.aborted) { setData(result); setError(''); setBusy(false) } })
      .catch(e => { if (!controller.signal.aborted) { setError(e.message); setBusy(false); setData(undefined) } })
    return () => controller.abort()
  }, [range, revision])

  const save: Save = async (route, body, method = 'POST') => {
    setBusy(true); setError('')
    try {
      await api(path + route, { method, body: JSON.stringify(body) })
      refresh(n => n + 1)
      return true
    } catch (e) { setError((e as Error).message); setBusy(false); return false }
  }
  return <div className="pl-report">
    {!administrator && <p className="pl-note">Read-only report. Administrators manage unit costs and expenses.</p>}
    <form className="analytics-filters" onSubmit={e => {
      e.preventDefault()
      const fields = new FormData(e.currentTarget)
      setData(undefined); setError('')
      setRange({ from: String(fields.get('from')), to: String(fields.get('to')) })
    }}>
      <label>From<input name="from" type="date" required defaultValue={range.from} /></label>
      <label>To<input name="to" type="date" required defaultValue={range.to} /></label>
      <button className="button primary" disabled={busy}>Apply dates</button>
      {data && <button type="button" className="button subtle" disabled={busy} onClick={() => exportReport(data)}>Export CSV</button>}
    </form>
    {error && <div role="alert" className="alert error">{error}</div>}
    {!data && !error && <div className="empty">Loading report…</div>}
    {data && <>
      {!!data.totals.missingCosts && <div className="pl-warning" role="status">
        {data.totals.missingCosts} {data.totals.missingCosts === 1 ? 'sale line needs' : 'sale lines need'} a unit cost. An administrator can supply missing costs to calculate profit.
      </div>}
      <Summary data={data} />
      <Costs administrator={administrator} products={focus === 'costs'} data={data} save={save} busy={busy} />
      <Expenses administrator={administrator} data={data} save={save} busy={busy} />
    </>}
  </div>
}
