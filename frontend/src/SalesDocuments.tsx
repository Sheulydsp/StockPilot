type DocumentProps = { kind: 'invoice' | 'receipt' | 'credit'; id: number }

export function SalesDocument({ kind, id }: DocumentProps) {
  const print = kind === 'receipt'
  const route = print ? 'sales/' + id + '/receipt' : kind === 'invoice'
    ? 'orders/' + id + '/invoice' : 'returns/' + id + '/credit-note'
  const label = print ? 'Print receipt' : kind === 'invoice' ? 'Download invoice' : 'Credit note · CN-' + String(id).padStart(6, '0')
  return <a className="sales-document" href={'/api/documents/' + route + '.pdf'}
    target={print ? '_blank' : undefined} rel="noopener" download={!print}
    title={print ? 'Open the receipt PDF in a new tab to print' : 'Download PDF'}>
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d={print ? 'M6 9V3h12v6M6 17H3V9h18v8h-3M6 14h12v7H6zM17 11.5h1' : 'M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5'} />
    </svg>
    {label}
  </a>
}

export function OrderDocuments({ order }: { order: { id: number; status: string; paymentStatus?:string|null; creditNoteIds: number[] } }) {
  if (order.status === 'Cancelled' || order.paymentStatus==='Pending') return null
  return <div className="sales-documents">
    <SalesDocument kind="invoice" id={order.id} />
    {order.creditNoteIds?.map(id => <SalesDocument key={id} kind="credit" id={id} />)}
  </div>
}
