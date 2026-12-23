import { useCallback, useEffect, useRef, useState } from 'react'
import { HubConnectionBuilder } from '@microsoft/signalr'
import { api } from './api'

export type Alert = {
  id: number; orderNumber: string; createdUtc: string; isRead: boolean
} & ({ title: string; detail: string } | { status: string; units: number; amount: number })
type Feed = { stock?:{total:number;out:number}|null; pending?: number; unread: number; items: Alert[]; page: number; hasMore: boolean }

export function useNotifications(account: string | undefined, admin: boolean) {
  const role = admin ? 'admin' : 'customer'
  const path = '/' + role + '/notifications'
  const [feed, setFeed] = useState<Feed>()
  const stockBefore=useRef<Feed['stock']>(undefined)
  const [stockToast,setStockToast]=useState('')
  const [toast, setToast] = useState<Alert>()
  const [error, setError] = useState('')
  const [overviewRevision, setOverviewRevision] = useState(0)
  const [revision, setRevision] = useState(0)
  const [page, setPage] = useState(1)
  const [tick, refresh] = useState(0)
  const latest = useRef<number | undefined>(undefined)
  const update = useCallback(() => refresh(n => n + 1), [])

  useEffect(() => {
    latest.current = undefined
    stockBefore.current=undefined
    if (!account) return
    let stopped = false
    const hub = new HubConnectionBuilder().withUrl('/api/' + role + '/notification-hub').withAutomaticReconnect().build()
    const changed = () => {
      if (!stopped) { update(); setRevision(n => n + 1) }
    }
    hub.on(admin ? 'ReturnsChanged' : 'NotificationsChanged', changed)
    const overview = () => { if (!stopped) { setOverviewRevision(n => n + 1); update() } }
    if (admin) hub.on('OverviewChanged', overview)
    hub.onreconnected(() => { changed(); overview() })
    const connect = () => {
      if (!stopped && hub.state === 'Disconnected') void hub.start().then(changed).catch(() => {})
    }
    const start = window.setTimeout(connect, 0)
    const fallback = window.setInterval(() => { connect(); if(admin) overview(); else update() }, 30000)
    window.addEventListener('focus', update)
    return () => {
      stopped = true
      clearTimeout(start); clearInterval(fallback)
      window.removeEventListener('focus', update)
      void hub.stop()
    }
  }, [account, admin, role, update])

  useEffect(() => {
    if (!account) return
    const controller = new AbortController()
    const load = (n: number) => api<Feed>(path + '?page=' + n, { signal: controller.signal })
    void Promise.all([load(page), page > 1 ? load(1) : undefined]).then(([data, first]) => {
      if (controller.signal.aborted) return
      const newest = (first ?? data).items[0]
      if (latest.current !== undefined && newest && newest.id > latest.current && !newest.isRead && ('title' in newest || newest.status === 'Pending'))
        setToast(newest)
      if (admin) {
        const prev=stockBefore.current
        const stock=data.stock
        if (!stock) setStockToast('')
        else if (prev!==undefined && (stock.total>(prev?.total??0) || stock.out>(prev?.out??0)))
          setStockToast(stock.out>(prev?.out??0)?'A product is out of stock':'New low-stock alert')
        stockBefore.current=stock
      }
      latest.current = newest?.id ?? 0
      setFeed(data); setError('')
    }).catch(() => { if (!controller.signal.aborted) setError('Could not refresh notifications.') })
    return () => controller.abort()
  }, [account, admin, path, tick, page])

  useEffect(() => {
    if (!toast) return
    const timer = setTimeout(() => setToast(undefined), 8000)
    return () => clearTimeout(timer)
  }, [toast])

  useEffect(()=>{
    if(!stockToast)return
    const timer=setTimeout(()=>setStockToast(''),8000)
    return ()=>clearTimeout(timer)
  },[stockToast])

  async function read(item: Alert) {
    setToast(undefined)
    if (item.isRead) return
    try { await api(path + '/' + item.id + '/read', { method: 'PUT' }); update() }
    catch { setError('Could not mark this notification as read.') }
  }

  function reset() {
    setStockToast(''); setFeed(undefined); setToast(undefined); setPage(1); setError('')
  }

  return { admin, stockToast, overviewRevision, reset, feed, toast, error, revision, update, read, setPage, dismiss: () => {setToast(undefined);setStockToast('')} }
}
