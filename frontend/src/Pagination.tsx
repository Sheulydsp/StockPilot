import './History.css'
export type PagedResult<T> = { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number }
export type PageInfo = Pick<PagedResult<unknown>, 'page' | 'pageSize' | 'totalCount' | 'totalPages'>

export function Pagination({ info, onPage, onSize }: { info: PageInfo; onPage: (page: number) => void; onSize?:(size:number)=>void }) {
  if (!onSize && info.totalPages < 2) return null
  const first = info.totalCount ? (info.page - 1) * info.pageSize + 1 : 0
  const last = Math.min(info.page * info.pageSize, info.totalCount)
  const pages = Array.from(new Set([1, info.page-1,info.page,info.page+1,info.totalPages])).filter(n=>n>0 && n<=info.totalPages)
  return <nav className="pagination history-pages" aria-label="List pages">
    <span>Showing {first}–{last} of {info.totalCount}</span>
    {onSize && <label><select aria-label="Items per page" value={info.pageSize} onChange={e=>onSize(Number(e.target.value))}>
      {[10,25,50,100].map(size=><option key={size}>{size}</option>)}</select> per page</label>}
    {info.totalPages>1 && <div>
      <button className="button subtle" disabled={info.page<=1} onClick={()=>onPage(info.page-1)}>Previous</button>
      {pages.map((n,i)=><span key={n}>{i>0 && n-pages[i-1]>1 && ' … '}
        <button className="button subtle" aria-label={'Page '+n} aria-current={info.page===n?'page':undefined} onClick={()=>onPage(n)}>{n}</button></span>)}
      <button className="button subtle" disabled={info.page>=info.totalPages} onClick={()=>onPage(info.page+1)}>Next</button>
    </div>}
  </nav>
}
