import { HistoryContext, defaults } from './historyState'
import { useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import { api } from './api'
import { Pagination, type PagedResult } from './Pagination'

type Props<T> = {
  name:string; path:string; title:string; placeholder:string; statuses?:string[]; amounts?:boolean
  revision?:number; dateLabel?:string; actions?:ReactNode; extra?:string
  children:(rows:T[],reload:()=>void)=>ReactNode
}

export function History<T>({name,path,title,placeholder,statuses,amounts,revision,dateLabel='Date',actions,extra,children}:Props<T>) {
  const {lists,setLists}=useContext(HistoryContext)!
  const q=lists[name] ?? defaults
  const [attempt,retry]=useState(0)
  const [result,setResult]=useState<{url:string;data?:PagedResult<T>;error?:string}>()
  const panel=useRef<HTMLElement>(null)
  const change=(patch:Partial<typeof defaults>)=>setLists(old=>({...old,[name]:{...(old[name]??defaults),page:1,...patch}}))
  const [sortBy,direction]=q.sort.split(':')
  const params=new URLSearchParams(extra)
  params.set('page',String(q.page));params.set('pageSize',String(q.pageSize))
  params.set('sortBy',sortBy);params.set('direction',direction)
  for(const key of ['search','status','from','to'] as const) if(q[key]) params.set(key,q[key])
  const url=path+'?'+params
  const invalid=!!(q.from && q.to && q.from>q.to)
  useEffect(()=>{
    if(invalid) return
    const c=new AbortController()
    const timer=setTimeout(()=>{
      api<PagedResult<T>>(url,{signal:c.signal}).then(data=>{
        if(c.signal.aborted) return
        if(q.page>Math.max(1,data.totalPages)){
          setLists(old=>({...old,[name]:{...q,page:Math.max(1,data.totalPages)}}))
        } else setResult({url,data})
      }).catch(e=>{if(!c.signal.aborted)setResult({url,error:e.message})})
    },q.search?250:0)
    return ()=>{clearTimeout(timer);c.abort()}
  },[url,revision,attempt,invalid,q,name,setLists])
  const data=result?.url===url?result.data:undefined
  const reload=()=>retry(n=>n+1)
  return <section ref={panel} className="panel orders-panel history-list">
    <div className="panel-header"><div><h2>{title}</h2><p>{dateLabel} · UTC</p></div>{actions}
      <button className="button subtle" onClick={reload}>↻ Refresh</button></div>
    <div className="history-tools">
      <label>Search<input type="search" maxLength={100} placeholder={placeholder} value={q.search} onChange={e=>change({search:e.target.value})}/></label>
      {statuses && <label>Status<select value={q.status} onChange={e=>change({status:e.target.value})}>
        <option value="">All statuses</option>{statuses.map(s=><option key={s}>{s}</option>)}</select></label>}
      <label>Sort<select value={q.sort} onChange={e=>change({sort:e.target.value})}>
        <option value="date:desc">Newest first</option><option value="date:asc">Oldest first</option>
        {amounts && <><option value="total:desc">Highest amount</option><option value="total:asc">Lowest amount</option>
          <option value="status:asc">Status A–Z</option></>}
      </select></label>
      <label>From<input type="date" value={q.from} onChange={e=>change({from:e.target.value})}/></label>
      <label>To<input type="date" value={q.to} onChange={e=>change({to:e.target.value})}/></label>
      <button className="button subtle" onClick={()=>change({...defaults,pageSize:q.pageSize})}>Reset</button>
    </div>
    {invalid?<div role="alert" className="empty">Choose an end date on or after the start date.</div>:
      result?.url===url && result.error?<div role="alert" className="empty">{result.error}</div>:
      !data?<div className="empty">Loading…</div>:<>
        {data.items.length?children(data.items,reload):<div className="empty">No matching records.</div>}
        <Pagination info={data} onSize={pageSize=>change({pageSize})} onPage={page=>{
          change({page});panel.current?.scrollIntoView({block:'start'})
        }}/>
      </>}
  </section>
}
