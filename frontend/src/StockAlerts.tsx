import {useEffect, useState} from 'react'
import {api} from './api'
import {Pagination, type PagedResult} from './Pagination'
import './StockAlerts.css'

export type Shortage = {
  id:number; name:string; sku:string; stockQuantity:number; reorderLevel:number; sold:number
  incoming:number; daysLeft:number|null; suggested:number; supplierId:number|null; supplier:string|null; unitCost:number|null
}

export function StockAlerts({initial,revision,order}:{initial:string;revision:number;order:(item:Shortage)=>void}) {
  const [search,setSearch]=useState('')
  const [status,setStatus]=useState(initial)
  const [page,setPage]=useState(1)
  const [size,setSize]=useState(10)
  const [tick,reload]=useState(0)
  const [result,setResult]=useState<{query:string;data:PagedResult<Shortage>}>()
  const [error,setError]=useState('')
  const query=new URLSearchParams({page:String(page),pageSize:String(size),search,status}).toString()
  useEffect(()=>{
    const c=new AbortController()
    const timer=setTimeout(()=>void api<PagedResult<Shortage>>('/admin/stock-alerts?'+query,{signal:c.signal})
      .then(data=>{
        if(c.signal.aborted)return
        if(page>Math.max(1,data.totalPages)) setPage(Math.max(1,data.totalPages))
        else {setResult({query,data});setError('')}
      }).catch(e=>{if(!c.signal.aborted)setError(e.message)}),search?250:0)
    return ()=>{clearTimeout(timer);c.abort()}
  },[query,page,revision,tick,search])
  const data=result?.query===query?result.data:undefined
  return <section className="panel orders-panel shortages">
    <div className="panel-header"><div><h2>Reorder suggestions</h2><p>Lowest stock first · Last 30 days of sales</p></div>
      <button className="button subtle" onClick={()=>reload(n=>n+1)}>Refresh</button></div>
    <div className="history-tools">
      <label>Search<input type="search" maxLength={100} placeholder="Product or SKU" value={search} onChange={e=>{setPage(1);setSearch(e.target.value)}}/></label>
      <label>Stock status<select value={status} onChange={e=>{setPage(1);setStatus(e.target.value)}}>
        <option value="">All alerts</option><option value="out">Out of stock</option><option value="low">Low stock</option>
      </select></label>
    </div>
    <details className="stock-help"><summary>How are quantities calculated?</summary>
      <p>We aim to cover 30 days of net sales plus your reorder level. We subtract stock on hand and outstanding purchase quantities. Without recent sales we aim for one unit above the reorder level.</p>
      <p>Days left uses stock on hand and average daily net sales. It excludes incoming stock. Supplier and cost come from the newest order with a receipt from an active supplier. Otherwise we use the product cost if available.</p>
    </details>
    {error?<p className="empty" role="alert">{error}</p>:!data?<p className="empty">Checking stock…</p>:<>
      {!data.items.length && <div className="empty">{search||status?'No matching alerts.':'All active products are above their reorder levels.'}</div>}
      {data.items.map(p=><article key={p.id}>
        <div className="stock-name"><span className={p.stockQuantity?'stock-low':'stock-out'}>{p.stockQuantity?'Low stock':'Out of stock'}</span>
          <h3>{p.name}</h3><small>{p.sku} · Reorder level {p.reorderLevel}</small></div>
        <dl>{[['On hand',p.stockQuantity],['Sold, net',p.sold],['Days left',p.daysLeft??'—'],['Incoming',p.incoming]].map(([k,v])=>
          <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
        <div><b>{p.supplier??'Choose supplier'}</b><small>{p.unitCost?'$'+p.unitCost.toFixed(2)+' per unit':'Enter cost on order'}</small></div>
        <div>{p.suggested>0?<><strong>Order {p.suggested} {p.suggested===1?'unit':'units'}</strong>
          <button className="button primary" onClick={()=>order(p)}>New purchase order →</button></>:<b className="covered">Covered by incoming stock</b>}</div>
      </article>)}
      <Pagination info={data} onPage={setPage} onSize={n=>{setSize(n);setPage(1)}}/>
    </>}
  </section>
}
