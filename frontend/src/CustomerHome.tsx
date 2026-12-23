import { useWishlist } from './useWishlist'
import { Heart } from './Wishlist'
import type { PaymentDetails } from './payments'
import { photoUrl, type Listing, type Category } from './catalogData'
import { useEffect, useState } from 'react'
import { api } from './api'
import { Pagination, type PagedResult } from './Pagination'
import { OrderDocuments } from './SalesDocuments'
import type { ReturnOrder } from './ReturnRequests'
import type { useNotifications } from './useNotifications'
import './CustomerHome.css'

export type ShopItem = Listing & { id:number; sku:string; name:string; description:string|null; unitPrice:number; available:boolean }
type Order = ReturnOrder & PaymentDetails & { orderNumber:string; status:string; createdUtc:string; total:number; creditNoteIds:number[] }
type Summary = { total:number; active:number; pending:number; orders:Order[]; products:ShopItem[] }
type Alerts = ReturnType<typeof useNotifications>
type Add = (item:ShopItem)=>void
const usd = new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'})
const date = (s:string)=>new Date(s).toLocaleDateString(undefined,{year:'numeric',month:'short',day:'numeric'})
const steps = ['Placed','Processing','Shipped','Delivered']

function Cards({items,add,again=false,wishes,move=false}:{wishes?:ReturnType<typeof useWishlist>;move?:boolean;items:ShopItem[];add:Add;again?:boolean}) {
  return <div className="buyer-products">{items.map(p=><article key={p.id}>
    {wishes && <Heart item={p} wishes={wishes}/>}
    {p.photoVersion?<img className="catalog-photo" src={photoUrl(p)} loading="lazy" alt={p.name}/>:<div className="buyer-art" aria-hidden="true"><svg viewBox="0 0 64 64" width="64" height="64" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinejoin="round">
      <path d="M8 19 32 7 56 19 32 32Z" fill="white"/><path d="M8 19v27l24 12V32ZM32 32v26l24-12V19Z" fill="currentColor" fillOpacity=".12"/>
      <path d="m20 13 24 12v12l5-3V23L25 11Z" fill="currentColor"/><path d="m14 39 10 5"/>
    </svg></div>}
    {p.categoryName && <span className="category-label">{p.categoryName}</span>}
    <b>{p.name}</b><small>{p.available?'In stock':'Out of stock'}</small>
    {!again && <p>{p.description}</p>}
    <div><strong>{usd.format(p.unitPrice)}</strong>
      <button className="button subtle" disabled={!p.available || (move && wishes?.busy)} onClick={()=>move ? wishes?.change(p,true,add) : add(p)}>{move?'Move to cart':again?'Buy again':'Add to cart'}</button></div>
  </article>)}</div>
}

type ShopProps = {add:Add;revision:number}

export function Wishlist({add,revision,shop}:ShopProps & {shop:()=>void}) {
  const wishes = useWishlist(revision)
  const [selected,setPage] = useState(1)
  const totalCount = wishes.items?.length ?? 0
  const totalPages = Math.ceil(totalCount/12)
  const page = Math.min(selected,totalPages || 1)
  return <section className="buyer">
    <div className="buyer-tools">
      <button className="button subtle" onClick={shop}>Browse shop →</button>
    </div>
    {wishes.feedback}
    {wishes.items && <>
      <p>{totalCount ? 'We’ll notify you when sold-out items are back in stock.' : 'Your wishlist is empty. Tap the heart on a product in the shop to save it here.'}</p>
      <Cards items={wishes.items.slice((page-1)*12,page*12)} add={add} wishes={wishes} move/>
      <Pagination info={{page,pageSize:12,totalCount,totalPages}} onPage={setPage}/>
    </>}
  </section>
}

export function Shop({add,revision}:ShopProps) {
  const wishes = useWishlist(revision)
  const [categories,setCategories]=useState<Category[]>([])
  const [category,setCategory]=useState('')
  const [min,setMin]=useState('')
  const [max,setMax]=useState('')
  const [categoryError,setCategoryError]=useState('')
  const invalid=Number(min)<0 || Number(max)<0 || (!!max && Number(min)>Number(max))
  useEffect(()=>{
    const c=new AbortController()
    api<Category[]>('/categories',{signal:c.signal}).then(setCategories).catch(e=>{if(!c.signal.aborted)setCategoryError(e.message)})
    return ()=>c.abort()
  },[])
  const [query,setQuery]=useState('')
  const [sort,setSort]=useState('name:asc')
  const [page,setPage]=useState(1)
  const [data,setData]=useState<PagedResult<ShopItem>>()
  const [error,setError]=useState('')
  useEffect(()=>{
    const c=new AbortController()
    if(invalid)return
    const [sortBy,direction]=sort.split(':')
    const params=new URLSearchParams({page:String(page),pageSize:'12',search:query,sortBy,direction})
    if(category)params.set('categoryId',category)
    if(min)params.set('minPrice',min)
    if(max)params.set('maxPrice',max)
    const timer=setTimeout(()=>void api<PagedResult<ShopItem>>('/products?'+params,{signal:c.signal})
      .then(r=>{if(!c.signal.aborted){setData(r);setError('')}})
      .catch(e=>{if(!c.signal.aborted)setError(e.message)})
    ,query || min || max ? 200 : 0)
    return ()=>{clearTimeout(timer);c.abort()}
  },[query,sort,page,category,min,max,invalid])
  return <section className="buyer"><div className="buyer-tools">
    <input type="search" placeholder="Find a product or SKU" aria-label="Search products" value={query} onChange={e=>{setQuery(e.target.value);setPage(1)}}/>
    <select aria-label="Sort products" value={sort} onChange={e=>{setSort(e.target.value);setPage(1)}}>
      <option value="name:asc">Name A–Z</option><option value="price:asc">Lowest price</option><option value="price:desc">Highest price</option>
    </select>
  </div>
  <div className="catalog-filters">
    <label>Category<select value={category} onChange={e=>{setCategory(e.target.value);setPage(1)}}>
      <option value="">All categories</option>
      {categories.map(c=><option key={c.id} value={c.id}>{c.name}</option>)}
      <option value="0">Uncategorized</option>
    </select></label>
    <label>Min price ($)<input min="0" step="0.01" type="number" placeholder="0.00" value={min} onChange={e=>{setMin(e.target.value);setPage(1)}}/></label>
    <label>Max price ($)<input min="0" step="0.01" type="number" placeholder="Any" value={max} onChange={e=>{setMax(e.target.value);setPage(1)}}/></label>
    <button className="button subtle" onClick={()=>{setMin('');setMax('');setCategory('');setQuery('');setSort('name:asc');setPage(1)}}>Reset filters</button>
  </div>
  {wishes.feedback}
  {categoryError && <p role="alert">{categoryError}</p>}
  {invalid?<p role="alert">Enter a valid price range.</p>:error?<p role="alert">{error}</p>:!data?<p>Loading products…</p>:<>
    {data.items.length?<Cards wishes={wishes} items={data.items} add={add}/>:<p>No matching products.</p>}
    <Pagination info={data} onPage={setPage}/>
  </>}</section>
}

export function Inbox({alerts,open,full=false,all}:{all?:()=>void;alerts:Alerts;open:(id:string)=>void;full?:boolean}) {
  const feed=alerts.feed
  return <article className="buyer-box"><h2>Latest notifications{all && <button className="button subtle" onClick={all}>View all →</button>}</h2>
    {alerts.error?<p role="alert">{alerts.error}</p>:!feed?<p>Loading updates…</p>:!feed.items.length?<p>Order and return updates will appear here.</p>:
      feed.items.slice(0,full?undefined:5).map(n=>'title' in n && <button key={n.id} className="buyer-row" onClick={()=>{void alerts.read(n);open(n.orderNumber)}}>
        <span><b>{!n.isRead && <i aria-label="Unread">● </i>}{n.title}</b><small>{n.detail}</small></span><small>{date(n.createdUtc)}</small>
      </button>)}
    {full && feed && <div className="buyer-tools">
      <button className="button subtle" disabled={feed.page<=1} onClick={()=>alerts.setPage(feed.page-1)}>Newer</button>
      <button className="button subtle" disabled={!feed.hasMore} onClick={()=>alerts.setPage(feed.page+1)}>Older</button>
    </div>}
  </article>
}

export function CustomerHome({alerts,go,add,total,count}:{alerts:Alerts;go:(section:'orders'|'checkout'|'shop'|'inbox'|'wishlist',search?:string)=>void;add:Add;total:number;count:number}) {
  const [data,setData]=useState<Summary>()
  const [error,setError]=useState('')
  const [tick,reload]=useState(0)
  useEffect(()=>{
    const refresh=()=>reload(n=>n+1)
    const timer=setInterval(refresh,60000)
    window.addEventListener('focus',refresh)
    return ()=>{clearInterval(timer);window.removeEventListener('focus',refresh)}
  },[])
  useEffect(()=>{
    const c=new AbortController()
    api<Summary>('/customer/overview',{signal:c.signal})
      .then(r=>{if(!c.signal.aborted){setData(r);setError('')}})
      .catch(e=>{if(!c.signal.aborted)setError(e.message)})
    return ()=>c.abort()
  },[alerts.revision,tick])
  if(error) return <p role="alert">{error} <button className="button subtle" onClick={()=>reload(n=>n+1)}>Retry</button></p>
  if(!data) return <p>Loading your orders…</p>
  const latest=data.orders[0]
  const open=(id:string)=>id?go('orders',id):go('wishlist')
  return <section className="buyer">
    <div className="buyer-stats">{([['Total orders',data.total,'All'],['Active orders',data.active,'Active'],['Pending returns',data.pending,'Pending returns']] as const)
      .map(([label,value,search])=><button key={label} onClick={()=>open(search)}>{label}<strong>{value}</strong></button>)}
      <button onClick={()=>go('checkout')}>Shopping cart · {count}<strong>{usd.format(total)}</strong></button>
    </div>
    <article className="buyer-box buyer-track">
      <div className="buyer-tools"><h2>{latest?'Latest order':'Your first order starts here'}</h2><button className="button primary" onClick={()=>go('shop')}>Browse shop →</button></div>
      {!latest?<p>Explore the catalog. Once you place an order you can track it here.</p>:<>
        <b>{latest.orderNumber}</b>{latest.paymentStatus && <p>Stripe test · {latest.paymentStatus}</p>}<p>{date(latest.createdUtc)} · {usd.format(latest.total)}</p>
        {latest.status==='Cancelled'?<p>This order was cancelled.</p>:<ol>{steps.map((step,i)=><li key={step} aria-current={latest.status===step?'step':undefined} className={i<=steps.indexOf(latest.status)?'done':''}>{step}</li>)}</ol>}
        <div className="buyer-tools"><button className="button subtle" onClick={()=>open(latest.orderNumber)}>{latest.paymentStatus==='Pending'?'View order & pay':'View order'}{['Shipped','Delivered'].includes(latest.status) && latest.items.some(l=>l.available>0)?' & request return':''} →</button>
        <OrderDocuments order={latest}/></div>
      </>}
    </article>
    {!!data.products.length && <section><h2>Recently purchased</h2><Cards items={data.products} add={add} again/></section>}
    <div className="buyer-pair"><article className="buyer-box"><h2>Recent orders<button className="button subtle" onClick={()=>open('All')}>View all →</button></h2>
      {!latest && <p>No orders yet.</p>}
      {data.orders.map(o=><button className="buyer-row" key={o.id} onClick={()=>open(o.orderNumber)}>
        <span>{o.orderNumber}<small>{date(o.createdUtc)} · {o.status}</small></span><b>{usd.format(o.total)}</b></button>)}
    </article><Inbox alerts={alerts} open={open} all={()=>go('inbox')}/></div>
  </section>
}
