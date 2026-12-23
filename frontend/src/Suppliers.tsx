import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'
import { Pagination, type PagedResult } from './Pagination'

type Supplier = { id: number; name: string; email: string | null; phone: string | null; isActive: boolean }

export function Suppliers() {
  const [result, setResult] = useState<PagedResult<Supplier> | null>(null)
  const [search, setSearch] = useState('')
  const [active, setActive] = useState('')
  const [pageSize,setPageSize]=useState(10)
  const [page, setPage] = useState(1)
  const [revision, refresh] = useState(0)
  const [editor, setEditor] = useState<Supplier | 'new' | null>(null)
  const [saving, setSaving] = useState(false)
  const [loadError, setLoadError] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    const params = new URLSearchParams({ search, pageSize:String(pageSize), page: String(page) })
    if (active) params.set('active', active)
    const timer = setTimeout(async () => {
      try {
        const data = await api<PagedResult<Supplier>>('/suppliers?' + params, { signal: controller.signal })
        if (controller.signal.aborted) return
        setLoadError('')
        if (page > Math.max(1, data.totalPages)) setPage(Math.max(1, data.totalPages))
        else setResult(data)
      } catch (e) {
        if (!controller.signal.aborted) setLoadError((e as Error).message)
      }
    }, 150)
    return () => { clearTimeout(timer); controller.abort() }
  }, [search, active, page, pageSize, revision])

  const current = editor === 'new' ? null : editor
  function edit(value: typeof editor) {
    setError('')
    setNotice('')
    setEditor(value)
  }

  async function save(path: string, body: object, action: string) {
    setSaving(true)
    setError('')
    setNotice('')
    try {
      const saved = await api<Supplier>('/suppliers' + path, {
        method: path ? 'PUT' : 'POST', body: JSON.stringify(body),
      })
      setNotice(saved.name + ' ' + action + '.')
      setEditor(null)
      if (!path) { setSearch(''); setActive(''); setPage(1) }
      refresh(n => n + 1)
    } catch (e) {
      setError((e as Error).message)
    } finally { setSaving(false) }
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const fields = new FormData(event.currentTarget)
    const field = (key: string) => String(fields.get(key) ?? '').trim()
    if (!field('name')) { setError('Enter a supplier name.'); return }
    void save(current ? '/' + current.id : '', {
      name: field('name'), email: field('email') || null, phone: field('phone') || null,
    }, current ? 'updated' : 'added')
  }

  return <>
    {loadError && <div className="alert error" role="alert">{loadError}
      <button onClick={() => refresh(n => n + 1)}>Retry</button></div>}
    {error && <div className="alert error" role="alert">{error}</div>}
    {notice && <div className="alert success" role="status">{notice}</div>}
    {editor && <form className="product-form" onSubmit={submit}>
      <div className="form-title"><h2>{current ? 'Edit supplier' : 'Add supplier'}</h2>
        <button className="button subtle" type="button" disabled={saving} onClick={() => edit(null)}>Cancel</button>
      </div>
      <label>Supplier name<input name="name" autoFocus required maxLength={120} defaultValue={current?.name} /></label>
      <div className="supplier-contacts">
        <label>Email (optional)<input name="email" type="email" maxLength={254} defaultValue={current?.email ?? ''} /></label>
        <label>Phone (optional)<input name="phone" type="tel" maxLength={40} defaultValue={current?.phone ?? ''} /></label>
      </div>
      <button className="button primary" disabled={saving}>{saving ? 'Saving…' : 'Save supplier'}</button>
    </form>}
    <section className="panel orders-panel">
      <div className="panel-header"><div><h2>Supplier directory</h2>
        <p>{result ? result.totalCount + (result.totalCount === 1 ? ' supplier' : ' suppliers') : 'Loading…'}</p></div>
        {!editor && <button className="button primary" disabled={saving} onClick={() => edit('new')}>＋ Add supplier</button>}
      </div>
      <div className="list-toolbar">
        <label className="search">⌕ <input aria-label="Search suppliers" placeholder="Search name, email or phone" maxLength={254}
          value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
        <label>Status<select value={active} onChange={e => { setActive(e.target.value); setPage(1) }}>
          <option value="">All</option><option value="true">Active</option><option value="false">Inactive</option>
        </select></label>
      </div>
      {result && (result.items.length === 0
        ? <div className="empty">{search || active ? 'No suppliers match these filters.' : 'Add your first supplier to get started.'}</div>
        : <div className="table-wrap"><table className="customer-table"><thead><tr>
          <th>SUPPLIER</th><th>EMAIL</th><th>PHONE</th><th>STATUS</th><th>ACTIONS</th>
        </tr></thead><tbody>{result.items.map(s => <tr key={s.id}>
          <td><strong>{s.name}</strong></td><td>{s.email || '—'}</td><td>{s.phone || '—'}</td>
          <td><span className={'pill ' + (s.isActive ? 'good' : 'low')}><i />{s.isActive ? 'Active' : 'Inactive'}</span></td>
          <td><div className="supplier-actions">
            <button className="button subtle" disabled={saving || !!editor} onClick={() => edit(s)}>Edit</button>
            <button className="button subtle" disabled={saving || !!editor} onClick={() => {
              if (s.isActive && !window.confirm('Deactivate ' + s.name + '? New purchase orders will be blocked.')) return
              void save('/' + s.id + '/activation', { isActive: !s.isActive }, s.isActive ? 'deactivated' : 'activated')
            }}>{s.isActive ? 'Deactivate' : 'Activate'}</button>
          </div></td>
        </tr>)}</tbody></table></div>)}
      {result && <Pagination info={result} onSize={n=>{setPageSize(n);setPage(1)}} onPage={setPage} />}
    </section>
  </>
}
