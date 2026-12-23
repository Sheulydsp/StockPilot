import { photoUrl, type Category, type Listing } from './catalogData'
import { useEffect, useRef, useState } from 'react'
import { api } from './api'
import './Catalog.css'

export function CatalogFields({item,categories,manage}:{item:Listing|null;categories:Category[];manage:()=>void}) {
  const [remove,setRemove]=useState(false)
  const [preview,setPreview]=useState('')
  const input=useRef<HTMLInputElement>(null)
  const file=!!preview
  useEffect(()=>()=>{if(preview)URL.revokeObjectURL(preview)},[preview])
  const url=preview || (item?.photoVersion&&!remove?photoUrl(item):'')
  return <div className="catalog-fields">
    <div><label>Category<select name="categoryId" defaultValue={item?.categoryId ?? ''}>
      <option value="">Uncategorized</option>
      {categories.map(c=><option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label><button type="button" className="button subtle" onClick={manage}>Manage categories</button></div>
    <div><label>Product photo<input name="photo" type="file" ref={input} accept="image/jpeg,image/png,image/webp"
      onChange={e=>{const f=e.target.files?.[0]
        if(f && (f.size>5242880 || !f.size || !['image/jpeg','image/png','image/webp'].includes(f.type))){
          e.target.value='';setPreview('');e.target.setCustomValidity('Select a JPEG, PNG or WebP photo up to 5 MB.');e.target.reportValidity()
        }else{
          e.target.setCustomValidity('');setPreview(f?URL.createObjectURL(f):'');setRemove(false)
        }}}/></label>
      <small>JPEG, PNG or WebP · Up to 5 MB and 20 megapixels</small>
      {remove && <input type="hidden" name="removePhoto" value="true"/>}
      {(item?.photoVersion || file) && <button type="button" className="button subtle" onClick={()=>{
        if(input.current){input.current.value='';input.current.setCustomValidity('')}
        if(!file) setRemove(!remove)
        setPreview('')
      }}>{file?'Clear selection':remove?'Undo removal':'Remove photo'}</button>}
    </div>
    {url && <img src={url} alt="Product preview"/>}
  </div>
}

export function Categories({rows,changed,close}:{rows:Category[];changed:()=>Promise<void>;close:()=>void}) {
  const ref=useRef<HTMLDialogElement>(null)
  const [edit,setEdit]=useState<Category>()
  const [name,setName]=useState('')
  const [busy,setBusy]=useState(false)
  const [error,setError]=useState('')
  useEffect(()=>{ref.current?.showModal()},[])
  function select(row?:Category){setEdit(row);setName(row?.name??'');setError('')}
  async function save(remove?:Category){
    if(busy || (remove && !window.confirm('Delete the empty category “'+remove.name+'”?'))) return
    setBusy(true);setError('')
    try {
      const row=remove??edit
      await api('/categories'+(row?'/'+row.id:''),{method:remove?'DELETE':edit?'PUT':'POST',body:remove?undefined:JSON.stringify({name:name.trim()})})
      select()
      await changed()
    }catch(e){setError((e as Error).message)}
    finally{setBusy(false)}
  }
  return <dialog className="catalog-dialog" ref={ref} aria-label="Manage categories" onClose={close}>
    <header><h2>Categories</h2><button className="button subtle" onClick={close}>Done</button></header>
    <form onSubmit={e=>{e.preventDefault();void save()}}>
      <input required aria-label="Category name" placeholder="Category name" maxLength={80} value={name} onChange={e=>setName(e.target.value)}/>
      <button className="button primary" disabled={busy||!name.trim()}>{edit?'Save name':'Add category'}</button>
      {edit && <button type="button" className="button subtle" onClick={()=>select()}>Cancel</button>}
    </form>
    {error && <p role="alert">{error}</p>}
    <p>Move products out of a category before deleting it. Counts include inactive products.</p>
    {!rows.length && <p>No categories yet.</p>}
    {rows.map(c=><div key={c.id}><b>{c.name} ({c.count})</b>
      <button className="button subtle" disabled={busy} onClick={()=>select(c)}>Rename</button>
      <button className="button subtle" disabled={busy||c.count>0} onClick={()=>void save(c)}>Delete</button></div>)}
  </dialog>
}
