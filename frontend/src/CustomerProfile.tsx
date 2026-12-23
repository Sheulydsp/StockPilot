import { useState, type FormEvent } from 'react'
import { api } from './api'
import './CustomerProfile.css'

type Address = {
  id: string; label: string; recipientName: string; addressLine: string
  city: string; postalCode: string; isDefault: boolean
}
export type Profile = {
  email: string; emailConfirmed: boolean; registeredUtc: string | null
  fullName: string | null; phone: string | null; addresses: Address[]
}

function Fields({ address, name }: { address?: Address; name: string }) {
  return <>
            <label>Recipient name<input name="recipientName" defaultValue={address?.recipientName ?? name} required minLength={2} maxLength={120} autoComplete="name" /></label>
            <label>Street address<input name="addressLine" defaultValue={address?.addressLine ?? ''} required minLength={4} maxLength={240} autoComplete="street-address" /></label>
            <div className="form-row"><label>City<input name="city" defaultValue={address?.city ?? ''} required minLength={2} maxLength={100} autoComplete="address-level2" /></label><label>Postal code<input name="postalCode" defaultValue={address?.postalCode ?? ''} required minLength={2} maxLength={20} autoComplete="postal-code" /></label></div>
  </>
}

export function CheckoutAddress({profile}: {profile?: Profile}) {
  const rows = profile?.addresses ?? []
  const [id, choose] = useState(rows[0]?.id ?? '')
  return <>
    {!!rows.length && <label>Saved address<select value={id} onChange={e=>choose(e.target.value)}>
      {rows.map(a=><option key={a.id} value={a.id}>{a.label}{a.isDefault?' (default)':''} · {a.addressLine}</option>)}
      <option value="">Use a different address</option>
    </select></label>}
    <Fields key={id} address={rows.find(a=>a.id===id)} name={profile?.fullName ?? ''}/>
  </>
}

type Props = { data: Profile; update: (value: Profile)=>void; orders: ()=>void }
export function CustomerProfile({data, update, orders}: Props) {
  const [editor, edit] = useState<Address | 'new' | null>(null)
  const address = editor && editor !== 'new' ? editor : undefined
  const [busy, setBusy] = useState(false)
  const [notice, show] = useState({area:'', text:'', error:false})
  const feedback = (area:string) => notice.area===area &&
    <p role={notice.error?'alert':'status'} className={notice.error?'problem':'success'}>{notice.text}</p>

  async function save(area:string, path:string, method:string, text:string, body?:object, reset?:HTMLFormElement) {
    setBusy(true)
    show({area,text:'Saving…',error:false})
    try {
      const result = await api<Profile | undefined>('/customer/profile'+path,{method,body:JSON.stringify(body)})
      if (result) update(result)
      if (area==='addresses') edit(null)
      reset?.reset()
      show({area,text,error:false})
    } catch(error) {
      show({area,text:error instanceof Error ? error.message : 'Please try again.',error:true})
    } finally { setBusy(false) }
  }

  function submit(area:string, event:FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const values = Object.fromEntries(new FormData(form))
    if (area==='contact') return save(area,'','PUT','Contact details saved.',{...values,phone:values.phone || null})
    if (area==='addresses') return save(area,address?'/addresses/'+address.id:'/addresses',address?'PUT':'POST',
      'Address saved.',{...values, makeDefault:!!values.makeDefault})
    const {currentPassword,newPassword,confirmPassword} = values
    if (newPassword!==confirmPassword) return show({area,text:'The new passwords do not match.',error:true})
    return save(area,'/password','POST','Password changed.',{currentPassword,newPassword},form)
  }

  return <div className="buyer customer-settings">
    <article className="buyer-box">
      <div className="settings-actions"><h2>Account details</h2><button className="button subtle" onClick={orders}>View order history →</button></div>
      <p>{data.email} · {data.emailConfirmed?'Verified':'Unverified'}</p>
      <p>Registered · {data.registeredUtc ? new Date(data.registeredUtc).toLocaleDateString(undefined,{dateStyle:'medium'}) : 'Not recorded'}</p>
      <form onSubmit={e=>submit('contact',e)}>
        <div className="form-row">
          <label>Full name<input name="fullName" required maxLength={120} autoComplete="name" defaultValue={data.fullName ?? ''}/></label>
          <label>Phone number (optional)<input type="tel" name="phone" maxLength={32} autoComplete="tel" defaultValue={data.phone ?? ''}/></label>
        </div>
        <button disabled={busy} className="button primary">Save details</button>
        {feedback('contact')}
      </form>
    </article>
    <article className="buyer-box">
      <div className="settings-actions"><h2>Delivery addresses</h2>
        {!editor && <button disabled={busy} className="button subtle" onClick={()=>{edit('new');show({area:'',text:'',error:false})}}>Add address</button>}
      </div>
      <p>Your default address fills in at checkout. Changes apply to future orders only.</p>
      {editor && <form onSubmit={e=>submit('addresses',e)}>
        <h3>{address?'Edit address':'New address'}</h3>
        <label>Address label<input name="label" required maxLength={40} placeholder="Home or work" defaultValue={address?.label}/></label>
        <Fields address={address} name={data.fullName ?? ''}/>
        {!!data.addresses.length && !address?.isDefault && <label><input type="checkbox" name="makeDefault"/> Make default</label>}
        <div className="settings-actions"><button disabled={busy} className="button primary">Save address</button>
          <button disabled={busy} type="button" className="button subtle" onClick={()=>edit(null)}>Cancel</button></div>
      </form>}
      {feedback('addresses')}
      {!editor && <div className="saved-places">{data.addresses.map(a=>{
        const path='/addresses/'+a.id
        return <section key={a.id}>
          <strong>{a.label}</strong>{a.isDefault && <span>Default</span>}
          <p>{a.recipientName}<br/>{a.addressLine}<br/>{a.postalCode} {a.city}</p>
          <div className="settings-actions">
            <button disabled={busy} className="button subtle" onClick={()=>{edit(a);show({area:'',text:'',error:false})}}>Edit</button>
            {!a.isDefault && <button disabled={busy} className="button subtle" onClick={()=>save('addresses',path+'/default','PUT','Default address updated.')}>Set default</button>}
            <button disabled={busy} className="button subtle remove-place" onClick={()=>{
              if(window.confirm('Delete '+a.label+' from your saved addresses?')) void save('addresses',path,'DELETE','Address deleted.')
            }}>Delete</button>
          </div>
        </section>
      })}</div>}
    </article>
    <article className="buyer-box">
      <h2>Change password</h2>
      <p>Use 8–100 characters with uppercase and lowercase letters and a number.</p>
      <form onSubmit={e=>submit('password',e)}>
        <input hidden readOnly autoComplete="username" value={data.email}/>
        <label>Current password<input required type="password" name="currentPassword" autoComplete="current-password"/></label>
        <div className="form-row">
          <label>New password<input required type="password" name="newPassword" minLength={8} maxLength={100} autoComplete="new-password"/></label>
          <label>Confirm new password<input required type="password" name="confirmPassword" minLength={8} maxLength={100} autoComplete="new-password"/></label>
        </div>
        <button disabled={busy} className="button primary">Change password</button>
        {feedback('password')}
      </form>
    </article>
  </div>
}
