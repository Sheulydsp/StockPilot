import { useEffect, useState } from 'react'
import { api } from './api'
import type { ShopItem } from './CustomerHome'

const root = '/customer/wishlist'

export function useWishlist(revision:number) {
  const [items,setItems] = useState<ShopItem[]>()
  const [busy,setBusy] = useState(false)
  const [error,setError] = useState('')
  const [version,refresh] = useState(0)
  useEffect(()=>{
    const c = new AbortController()
    if (busy) return
    api<ShopItem[]>(root,{signal:c.signal})
      .then(rows=>{if(!c.signal.aborted){setItems(rows);setError('')}})
      .catch(e=>{if(!c.signal.aborted)setError(e.message)})
    return ()=>c.abort()
  },[revision,version,busy])

  const [failure,setFailure] = useState('')
  async function change(item:ShopItem,remove:boolean,move?:(p:ShopItem)=>void) {
    setBusy(true)
    setFailure('')
    try {
      await api<void>(root+'/'+item.id,{method:remove?'DELETE':'PUT'})
      setItems(old=>remove ? old?.filter(p=>p.id!==item.id) : [item,...old??[]])
      move?.(item)
    } catch(e) {
      setFailure(e instanceof Error?e.message:'Could not update wishlist.')
    } finally { setBusy(false) }
  }
  return {items,change,busy,feedback:<>
    {error && <p role="alert">{error} <button className="button subtle" onClick={()=>refresh(n=>n+1)}>Retry</button></p>}
    {failure && <p role="alert">{failure}</p>}
  </>}
}
