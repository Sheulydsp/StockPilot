import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import './Staff.css'

type Staff = {id:string;email:string;role:string;enabled:boolean;pending:boolean}
const path='/admin/staff'
function Roles(){
  return <><option value="WarehouseStaff">Warehouse Staff</option><option value="Manager">Manager</option></>
}

export function StaffAccess(){
  const [rows,setRows]=useState<Staff[]>()
  const [error,setError]=useState('')
  const [notice,setNotice]=useState('')
  const [busy,setBusy]=useState(false)
  const [version,reload]=useState(0)
  useEffect(()=>{
    const c=new AbortController()
    api<Staff[]>(path,{signal:c.signal}).then(setRows).catch(e=>{if(!c.signal.aborted)setError(e.message)})
    return ()=>c.abort()
  },[version])

  async function save(url:string,body:object,success:string,method='PUT',form?:HTMLFormElement){
    setError('');setNotice('');setBusy(true)
    try{
      await api(path+url,{method,body:JSON.stringify(body)})
      form?.reset()
      setNotice(success)
      reload(n=>n+1)
    }catch(e){setError(e instanceof Error?e.message:'Could not update staff access.')}
    finally{setBusy(false)}
  }
  function invite(e:FormEvent<HTMLFormElement>){
    e.preventDefault()
    const form=e.currentTarget
    void save('',Object.fromEntries(new FormData(form)),'Invitation queued. The staff member can use the email link to set a password.','POST',form)
  }
  function update(row:Staff,role:string,enabled:boolean){
    const label=role==='Manager'?'Manager':'Warehouse Staff'
    if(!window.confirm(enabled?'Grant '+label+' access to '+row.email+'?':'Disable access for '+row.email+'?'))return
    void save('/'+row.id,{role,enabled},enabled && row.pending?'Access updated and a new invitation queued.':'Access updated. Existing sessions must sign in again.')
  }
  return <div className="buyer deals staff-access">
    <article className="buyer-box">
      <h2>Invite a team member</h2>
      <p>Use a separate work email. Customers keep their shopping accounts.</p>
      <form onSubmit={invite}>
        <label>Work email<input required type="email" name="email" placeholder="name@example.com" maxLength={254}/></label>
        <label>Staff role<select name="role"><Roles/></select></label>
        <button className="button primary" disabled={busy}>Send invitation</button>
      </form>
      <p><b>Warehouse Staff</b> manage products, suppliers, purchase orders and dispatch.</p>
      <p><b>Managers</b> also handle sales, customers, cancellations, refunds, coupons, read-only financial reports and operational audit history.</p>
    </article>
    <article className="buyer-box">
      <div className="buyer-tools"><h2>Staff accounts</h2>
        <button className="button subtle" disabled={busy} onClick={()=>{setError('');reload(n=>n+1)}}>Refresh</button></div>
      {notice && <p role="status" className="alert success">{notice}</p>}
      {error && <p role="alert" className="alert error">{error}</p>}
      {!rows ? !error && <p>Loading staff…</p> : !rows.length ? <p>No staff invitations yet.</p> :
        rows.map(row=><div className="deal-row" key={row.id}>
          <div><b>{row.email}</b><small>{!row.enabled?'Disabled':row.pending?'Invitation pending':'Active'}</small></div>
          <select aria-label={'Role for '+row.email} value={row.role} disabled={busy || !row.enabled}
            onChange={e=>update(row,e.target.value,row.enabled)}><Roles/></select>
          {row.pending && row.enabled && <button disabled={busy} className="button subtle"
            onClick={()=>save('/'+row.id+'/invite',{},'New invitation queued. The previous link has expired.','POST')}>Resend invitation</button>}
          <button className="button subtle" disabled={busy} onClick={()=>update(row,row.role,!row.enabled)}>{row.enabled?'Disable':'Enable'}</button>
        </div>)}
    </article>
  </div>
}

type Destination='inventory'|'stockAlerts'|'adminOrders'|'purchaseOrders'|'suppliers'
type Summary={productCount:number;totalUnits:number;lowStockCount:number}
export function WarehouseHome({go}:{go:(page:Destination)=>void}){
  const [summary,setSummary]=useState<Summary>()
  const [error,setError]=useState('')
  const [version,reload]=useState(0)
  useEffect(()=>{
    const c=new AbortController()
    api<Summary>('/products/summary',{signal:c.signal}).then(setSummary)
      .catch(e=>{if(!c.signal.aborted)setError(e.message)})
    return ()=>c.abort()
  },[version])
  return <div className="buyer warehouse-home">
    <div className="buyer-tools"><h2>Stock levels</h2>
      <button className="button subtle" onClick={()=>{setError('');reload(n=>n+1)}}>Refresh</button></div>
    {error && <p role="alert">{error}</p>}
    <div className="buyer-stats">
      <button onClick={()=>go('inventory')}>Products<strong>{summary?.productCount??'…'}</strong></button>
      <button onClick={()=>go('inventory')}>Units in stock<strong>{summary?.totalUnits??'…'}</strong></button>
      <button onClick={()=>go('stockAlerts')}>Low stock<strong>{summary?.lowStockCount??'…'}</strong></button>
    </div>
    <div className="buyer-pair">
      <article className="buyer-box"><h2>Receive stock</h2><p>Review purchase orders, record deliveries and update supplier details.</p>
        <div className="buyer-tools"><button className="button primary" onClick={()=>go('purchaseOrders')}>Purchase orders →</button>
          <button className="button subtle" onClick={()=>go('suppliers')}>Suppliers</button></div></article>
      <article className="buyer-box"><h2>Dispatch orders</h2><p>Process orders, enter tracking numbers and confirm deliveries.</p>
        <div className="buyer-tools"><button className="button primary" onClick={()=>go('adminOrders')}>Open orders →</button>
          </div></article>
    </div>
  </div>
}
