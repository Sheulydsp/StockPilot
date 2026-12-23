import { useCallback, useEffect, useRef, useState } from 'react'
import type { Alert, useNotifications } from './useNotifications'
import './Notifications.css'

const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })

export function NotificationBell({ alerts, openRequest, openStock }: {
  openStock:()=>void
  alerts: ReturnType<typeof useNotifications>; openRequest: (item: Alert) => void
}) {
  const { feed, toast, error, setPage } = alerts
  const stock=alerts.admin?feed?.stock:null
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const button = useRef<HTMLButtonElement>(null)
  const close = useCallback(() => { setOpen(false); setPage(1) }, [setPage])
  useEffect(() => {
    if (!open) return
    function outside(e: PointerEvent) { if (!root.current?.contains(e.target as Node)) close() }
    function escape(e: KeyboardEvent) { if (e.key === 'Escape') { close(); button.current?.focus() } }
    document.addEventListener('pointerdown', outside)
    document.addEventListener('keydown', escape)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('keydown', escape)
    }
  }, [open, close])

  function select(item: Alert) {
    void alerts.read(item)
    close()
    openRequest(item)
  }

  return <div className="notification-center" ref={root}>
    <button className="bell" ref={button} aria-label={'Notifications, ' + (feed?.unread ?? 0) + ' unread'}
      aria-description={stock?stock.total+' active stock alerts':undefined}
      aria-expanded={open} onClick={() => { if (open) close(); else { setOpen(true); alerts.update(); alerts.dismiss() } }}>
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M18 9a6 6 0 0 0-12 0c0 6-2 6-2 8h16c0-2-2-2-2-8M10 20a2.4 2.4 0 0 0 4 0M12 2v1" />
      </svg>
      {stock && <i className="stock-indicator" title={stock.total+' stock alerts'}/>}
      {!!feed?.unread && <em className="return-count">{feed.unread}</em>}
    </button>
    {open && <section className="bell-panel" aria-label={alerts.admin ? "Admin notifications" : "Order notifications"}>
      <header><strong>Notifications</strong>{feed && <small>{feed.unread} unread</small>}</header>
      {error && <p role="alert">{error} <button className="button subtle" onClick={alerts.update}>Retry</button></p>}
      {!feed && !error && <p>Loading notifications…</p>}
      {stock && <button className="bell-row stock-summary" onClick={()=>{close();openStock()}}>
        <strong>Stock alerts · {stock.total}</strong>
        <small>{stock.out} out of stock · {stock.total-stock.out} low stock</small>
        <small>Review reorder suggestions →</small>
      </button>}
      {!stock && feed && !feed.items.length && <p>{alerts.admin ? 'No return requests yet.' : 'Order and return updates will appear here.'}</p>}
      {feed?.items.map(item => <button key={item.id} className={'bell-row' + (item.isRead ? '' : ' unread')} onClick={() => select(item)}>
        <strong>{'title' in item ? item.title : 'Return #' + item.id + ' · ' + item.status}</strong>
        <small>{item.orderNumber || 'My wishlist'}</small>
        <small>{'detail' in item ? item.detail : usd.format(item.amount) + ' requested · ' + item.units + ' units'}</small>
        <small>{new Date(item.createdUtc).toLocaleString()}</small>
      </button>)}
      {feed && (feed.page > 1 || feed.hasMore) && <footer>
        <button className="button subtle" disabled={feed.page === 1} onClick={() => setPage(feed.page - 1)}>Newer</button>
        <button className="button subtle" disabled={!feed.hasMore} onClick={() => setPage(feed.page + 1)}>Older</button>
      </footer>}
    </section>}
    {stock && alerts.stockToast && !toast && !open && <div role="status" className="bell-toast">
      <button onClick={()=>{alerts.dismiss();openStock()}}><strong>{alerts.stockToast}</strong>
        <small>{stock.total} active · Review stock alerts →</small></button>
      <button aria-label="Dismiss stock notification" onClick={alerts.dismiss}>×</button>
    </div>}
    {toast && !open && <div role="status" className="bell-toast">
      <button onClick={() => select(toast)}><strong>{'title' in toast ? toast.title : 'New return request · ' + usd.format(toast.amount)}</strong>
        <small>{toast.orderNumber ? toast.orderNumber+' · '+(alerts.admin ? 'Review request' : 'View order') : 'View wishlist'} →</small></button>
      <button aria-label="Dismiss notification" onClick={alerts.dismiss}>×</button>
    </div>}
  </div>
}
