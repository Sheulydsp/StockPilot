import { useEffect, useState } from 'react'
import { api } from './api'
import './Overview.css'

type Value = number | null
type Totals = { revenue:number; netProfit:Value; netMargin:Value; refunds:number; missingCosts:number }
type Range = { from:string; to:string }
type Count = { label:string; count:number }
type Snapshot = {
  totals:Totals; previous:Totals; orders:number; previousOrders:number; inventory:Value
  low:number; healthy:number; outOfStock:number; missing:number; pending:number; shipping:number; incoming:number
  trend:(Range & { totals:Totals })[]; statuses:Count[]
  best:{ sku:string; name:string; units:number }[]
  activity:{ id:number; entityLabel:string; action:string; occurredUtc:string }[]
}
export type Destination = 'sales'|'profit'|'costs'|'expense'|'inventory'|'checkout'|'adminOrders'|'purchaseOrders'|'audit'|'returns'|'product'|'purchase'|'stockAlerts'
const usd = new Intl.NumberFormat('en-US',{ style:'currency', currency:'USD' })
const money = (v:Value) => v === null ? '—' : usd.format(v)
const iso = (date:number) => new Date(date).toISOString().slice(0,10)
const day = 86400000
const colors = ['#6854d8','#139278','#e59932','#548ada','#ca4965']
function Change({ now, before, inverse }: {now:Value; before:Value; inverse:boolean}) {
  if(now === null) return <small>Unavailable</small>
  if(before === null) return <small>No comparison</small>
  if(before === now) return <small>No change</small>
  const up = now > before
  return <small className={up !== inverse ? 'ov-up':'ov-down'}>{up ? '↑':'↓'} {before === 0 ? 'From zero' : (Math.abs((now-before)/before)*100).toFixed(1)+'%'}</small>
}

function Distribution({title, rows, open, palette=colors}:{title:string; rows:Count[]; open:(label:string)=>void; palette?:string[]}) {
  const total = rows.reduce((s,r)=>s+r.count,0)
  const stops = rows.map((r,i)=>{
    const start = 100*rows.slice(0,i).reduce((s,x)=>s+x.count,0)/(total || 1)
    const end = start + 100*r.count/(total || 1)
    return palette[i%palette.length]+' '+start+'% '+end+'%'
  })
  return <article><h2>{title}</h2><div className="ov-dist">
    <div className="ov-ring" style={{background:total ? 'conic-gradient('+stops.join(',')+')':'#eff0f6'}}><strong>{total}</strong></div>
    <div>{rows.map((r,i)=><button key={r.label} onClick={()=>open(r.label)}><i style={{background:palette[i%palette.length]}}/>{r.label}<b>{r.count}</b></button>)}
    {!total && <small>No records</small>}</div>
  </div></article>
}

function Trend({rows, open}:{rows:Snapshot['trend'];open:(range:Range)=>void}) {
  const [focus,setFocus]=useState<number>()
  const row = rows[focus ?? rows.length-1] ?? rows[0]
  const values = rows.flatMap(r=>[r.totals.revenue,r.totals.netProfit ?? 0])
  const max = Math.max(0,...values), min = Math.min(0,...values)
  const scale = 100/(max-min || 1)
  const base = -min*scale
  return <article><h2>Revenue vs. net profit</h2>
    <div className="ov-key"><i/>Revenue {money(row.totals.revenue)} <i/>Profit {money(row.totals.netProfit)}</div>
    <div className="ov-trend" onMouseLeave={()=>setFocus(undefined)}><span style={{bottom:base+'%'}}/>
      {rows.map((r,i)=><button key={r.from} onMouseEnter={()=>setFocus(i)} onFocus={()=>setFocus(i)}
        aria-label={r.from+' to '+r.to+', revenue '+money(r.totals.revenue)+', net profit '+money(r.totals.netProfit)}
        onClick={()=>open({from:r.from,to:r.to})}>
        {[r.totals.revenue,r.totals.netProfit].map((v,j)=>v===null ? <em key={j} style={{bottom:base+'%'}}>?</em> :
          <b key={j} style={{bottom:base+Math.min(0,v)*scale+'%',height:Math.abs(v)*scale+'%'}}/>)}
      </button>)}
    </div>
    <div className="ov-axis"><span>{rows[0].from}</span><span>{rows[rows.length-1].to}</span></div>
    <small>{row.from} – {row.to} · Select a bar for details{rows.some(r=>r.totals.netProfit===null) && ' · ? Missing costs'}</small>
  </article>
}

export function Overview({administrator,revision,go}:{administrator:boolean;revision:number;go:(target:Destination, range:Range, search?:string)=>void}) {
  const [preset,setPreset]=useState('30')
  const [tick,refresh]=useState(0)
  const [custom,setCustom]=useState(()=>({from:iso(Date.now()-29*day),to:iso(Date.now())}))
  const [today,setToday]=useState(()=>iso(Date.now()))
  const from=preset==='custom'?custom.from:preset==='month'?today.slice(0,8)+'01':iso(Date.parse(today)-(Number(preset)-1)*day)
  const to=preset==='custom'?custom.to:today
  const [result,setResult]=useState<{key:string;data:Snapshot}>()
  const [error,setError]=useState('')
  const key=from+'/'+to
  useEffect(()=>{
    const timer=setInterval(()=>{setToday(iso(Date.now()));refresh(n=>n+1)},60000)
    return ()=>clearInterval(timer)
  },[])
  useEffect(()=>{
    if(!from || !to || from>to) return
    const c=new AbortController()
    api<Snapshot>('/analytics/overview?'+new URLSearchParams({from,to}),{signal:c.signal})
      .then(data=>{if(!c.signal.aborted){setResult({key,data});setError('')}})
      .catch(e=>{if(!c.signal.aborted)setError(e.message)})
    return ()=>c.abort()
  },[from,to,key,revision,tick])
  const d=result?.key===key?result.data:undefined
  const open=(target:Destination,search?:string)=>go(target,{from,to},search)
  const cards:[string,Value,Value,Destination][] = d ? [
    ['Net revenue',d.totals.revenue,d.previous.revenue,'sales'],['Net profit',d.totals.netProfit,d.previous.netProfit,'profit'],
    ['Net margin',d.totals.netMargin,d.previous.netMargin,'profit'],['Orders',d.orders,d.previousOrders,'sales'],
    ['Inventory value',d.inventory,null,'costs'],['Refunds',d.totals.refunds,d.previous.refunds,'sales']
  ]:[]
  const alerts:[string,number,Destination][] = d ? [
    ['Out of stock',d.outOfStock,'stockAlerts'],['Low stock',d.low,'stockAlerts'],['Pending returns',d.pending,'returns'],
    ['Awaiting shipment',d.shipping,'adminOrders'],['Incoming orders',d.incoming,'purchaseOrders'],['Products missing costs',d.missing,'costs']
  ]:[]
  return <section className="ov">
    <div className="ov-tools"><div><b>{from} – {to} UTC</b><small>Compared with the preceding equal period</small></div>
      <select aria-label="Overview period" value={preset} onChange={e=>setPreset(e.target.value)}>
        <option value="1">Today</option><option value="7">Last 7 days</option><option value="30">Last 30 days</option>
        <option value="month">This month</option><option value="custom">Custom range</option>
      </select>
      {preset==='custom' && (['from','to'] as const).map(k=><label key={k}>{k}<input type="date" value={custom[k]} onChange={e=>setCustom({...custom,[k]:e.target.value})}/></label>)}
    </div>
    {!from || !to || from>to ? <p>Choose a valid date range.</p> : error ? <button role="alert" onClick={()=>refresh(n=>n+1)}>{error} · Retry</button> : !d ? <p>Loading overview…</p> : <>
      <div className="ov-grid">{cards.map(([label,v,prev,target])=><button key={label} onClick={()=>open(target)}>
        {label}<strong>{v===null?'—':label==='Net margin'?v.toFixed(2)+'%':label==='Orders'?v:money(v)}</strong>
        {target==='costs'?<small>{v===null?'View unit costs →':'Current · at unit cost'}</small>:<Change now={v} before={prev} inverse={label==='Refunds'}/>}
      </button>)}</div>
      <article><h2>Action required <small>Current</small></h2>
        <div className="ov-actions">{alerts.map(([label,n,target])=><button key={label} onClick={()=>open(target,target==='stockAlerts'?(label==='Low stock'?'low':'out'):undefined)}><b className={n?'needed':''}>{n}</b>{label} ↗</button>)}</div>
        {!!d.totals.missingCosts && <button className="ov-note" onClick={()=>open('profit')}>Missing sale costs in this period · {d.totals.missingCosts} — Complete profit report →</button>}
      </article>
      <div className="ov-pairs">
        <Trend key={key} rows={d.trend} open={range=>go('profit',range)}/>
        <Distribution title="Order status · includes cancellations" rows={d.statuses} open={s=>s==='Walk-in'?open('sales'):open('adminOrders',s)}/>
        <article><h2>Top selling products <small>Net units</small></h2>
          {!d.best.length && <small>No sales in this period</small>}
          {d.best.map(r=><button className="ov-line" key={r.sku} onClick={()=>open('inventory',r.sku)}>{r.name}<b>{r.units}</b>
            <span style={{width:100*r.units/d.best[0].units+'%'}}/></button>)}
        </article>
        <Distribution title="Stock status · current" palette={['#139278','#e59932','#ca4965']} rows={[
          {label:'Above reorder level',count:d.healthy},{label:'Low stock',count:d.low},{label:'Out of stock',count:d.outOfStock}
        ]} open={label=>label==='Above reorder level'?open('inventory'):open('stockAlerts',label==='Low stock'?'low':'out')}/>
        <article><h2>Recent activity <small>Latest changes</small></h2>
          {!d.activity.length && <small>No recent activity</small>}
          {d.activity.map(a=><button className="ov-line" key={a.id} onClick={()=>open('audit')}>{a.action} · {a.entityLabel}<small>{new Date(a.occurredUtc).toLocaleString()}</small></button>)}
        </article>
        <article><h2>Quick actions</h2>{([['Add product','product'],['New sale','checkout'],['New purchase order','purchase'],['Add expense','expense']] as const)
          .filter(([,target])=>administrator || target!=='expense').map(([label,target])=><button className="ov-line" key={target} onClick={()=>open(target)}>＋ {label}<b>→</b></button>)}</article>
      </div>
    </>}
  </section>
}
