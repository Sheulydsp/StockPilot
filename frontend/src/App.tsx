import { CodeField, TwoFactor } from './TwoFactor'
import { StaffAccess, WarehouseHome } from './Staff'
import { ShippingSettings, ShippingChoice, DeliveryInfo, Dispatch, type Rates, type Shipment, type Tracking } from './Shipping'
import { CouponBox, Coupons, type Quote } from './Coupons'
import { CartButton, CartIcon } from './Wishlist'
import { CustomerProfile, CheckoutAddress, type Profile } from './CustomerProfile'
import { StockAlerts, type Shortage } from './StockAlerts'
import { Payment } from './Payment'
import { paymentAction, type PaymentDetails, type PaymentMode } from './payments'
import { CatalogFields, Categories } from './Catalog'
import { photoUrl, readCatalog, type Category, type Listing } from './catalogData'
import { History } from './History'
import { HistoryContext, defaults, type Lists } from './historyState'
import { CustomerHome, Shop, Wishlist, Inbox, type ShopItem } from './CustomerHome'
import { Overview, type Destination } from './Overview'
import { ProfitReport } from './ProfitReport'
import { OrderDocuments, SalesDocument } from './SalesDocuments'
import { NotificationBell } from './Notifications'
import { useNotifications } from './useNotifications'
import { MyRequests, CustomerReturns, type ReturnOrder } from './ReturnRequests'
import { SalesReturns } from './SalesReturns'
import { PurchaseAnalytics } from './PurchaseAnalytics'
import { PurchaseOrders } from './PurchaseOrders'
import { api } from './api'
import { Pagination, type PagedResult, type PageInfo } from './Pagination'
import { Suppliers } from './Suppliers'
import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import './App.css'

type Product = Listing & { id: number; sku: string; name: string; description: string | null; unitPrice: number; stockQuantity: number; reorderLevel: number; isLowStock: boolean; isActive: boolean }
type CartProduct = Product | ShopItem
const limit = (p:CartProduct) => 'stockQuantity' in p ? p.stockQuantity : Number.MAX_SAFE_INTEGER
type CartLine = { product: CartProduct; quantity: number }
type Section = 'factor' | 'security' | 'staff' | 'shipping' | 'coupons' | 'wishlist' | 'stockAlerts' | 'shop' | 'profile' | 'inbox' | 'home' | 'inventory' | 'checkout' | 'orders' | 'returns' | 'adminOrders' | 'purchaseOrders' | 'suppliers' | 'customers' | 'analytics' | 'audit'
type AuthSession = { email: string; roles: string[] }
type CustomerOrder = Shipment & {couponCode?:string;discount:number} & ReturnOrder & PaymentDetails & { creditNoteIds: number[]; id: number; orderNumber: string; createdUtc: string; status: string; customerEmail: string; total: number; recipientName: string; addressLine: string; city: string; postalCode: string }
type RegisteredCustomer = { email: string; emailConfirmed: boolean }
type Analytics = { from: string; to: string; orderCount: number; revenue: number; unitsSold: number; refunds: number; unitsReturned: number; bestSellers: { productName: string; quantity: number; revenue: number }[]; lowStock: { productName: string; sku: string; inStock: number; reorderLevel: number }[] }
type AccessEvent = { id:number; occurredUtc:string; actor:string; account:string; action:string; detail:string }
type AuditEvent = { id: number; entityType: string; entityLabel: string; actorEmail: string; action: string; oldValue: string; newValue: string; occurredUtc: string }
type SaleReceipt = { id: number; orderNumber: string; createdUtc: string; total: number; items: { sku: string; productName: string; quantity: number; unitPrice: number; lineTotal: number }[] }
const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })

function listUrl(path: string, page: number, search: string, sortBy: string, direction: string, includeInactive = false, size = 10) {
  const params = new URLSearchParams({ page: String(page), pageSize: String(size), search, sortBy, direction })
  if (includeInactive) params.set('includeInactive', 'true')
  return `${path}?${params.toString()}`
}

function App() {
  const [products, setProducts] = useState<Product[]>([])
  const [productPageInfo, setProductPageInfo] = useState<PageInfo>({ page: 1, pageSize: 10, totalCount: 0, totalPages: 0 })
  const [productSort, setProductSort] = useState('name')
  const [productDirection, setProductDirection] = useState('asc')
  const [cart, setCart] = useState<CartLine[]>([])
  const [couponCode,setCouponCode] = useState('')
  const [coupon,setCoupon] = useState<(Quote & {cart:CartLine[]})>()
  const quote = coupon?.cart === cart ? coupon : undefined
  const needsCoupon = !!couponCode.trim() && !quote
  function clearCoupon() { setCouponCode(''); setCoupon(undefined) }
  const [checking,setChecking] = useState(false)
  async function applyCoupon(code:string) {
    setChecking(true)
    try {
      const items = cart.map(l=>({productId:l.product.id,quantity:l.quantity}))
      const result = await api<Quote>('/coupons/preview',{method:'POST',body:JSON.stringify({code,items})})
      const subtotal = items.reduce((sum,line,i)=>sum+Math.round(cart[i].product.unitPrice*100)*line.quantity,0)
      if (Math.round((result.total+result.discount)*100)!==subtotal) throw new Error('Prices changed. Refresh the cart before applying this coupon.')
      setCoupon({...result,cart})
    } finally {setChecking(false)}
  }
  const [query, setQuery] = useState('')
  const [lastSale, setLastSale] = useState<SaleReceipt>()
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(true)
  const [paymentMode,setPaymentMode]=useState<PaymentMode>()
  const [saving, setSaving] = useState(false)
  const [categories,setCategories]=useState<Category[]>()
  const [categoryError,setCategoryError]=useState('')
  const [manageCategories,setManageCategories]=useState(false)
  const [catalogRevision,reloadCategories]=useState(0)
  const [showForm, setShowForm] = useState(false)
  const [editingProduct, setEditingProduct] = useState<Product | null>(null)
  const [includeInactiveProducts, setIncludeInactiveProducts] = useState(false)
  const [currentDate] = useState(() => new Date())
  const [activeSection, setActiveSection] = useState<Section>('home')
  const [currentUser, setCurrentUser] = useState<AuthSession | null>(null)
  const [authLoading, setAuthLoading] = useState(true)
  const [secondStep,setSecondStep]=useState<'app'|'recovery'>()
  const [authMode, setAuthMode] = useState<'login' | 'register' | 'forgot' | 'resend' | 'confirm' | 'reset'>(() => {
    const mode = new URLSearchParams(window.location.search).get('mode')
    return mode === 'confirm' || mode === 'reset' ? mode : 'login'
  })
  const [lists,setLists]=useState<Lists>({})
  const [returnTab,setReturnTab]=useState<'eligible'|'requests'>('eligible')
  const [returnHistory,setReturnHistory]=useState(false)
  const [orderRevision,refreshOrderList]=useState(0)
  const [customers, setCustomers] = useState<RegisteredCustomer[]>([])
  const [customersPageInfo, setCustomersPageInfo] = useState<PageInfo>({ page: 1, pageSize: 10, totalCount: 0, totalPages: 0 })
  const [customersSearch, setCustomersSearch] = useState('')
  const [customersSort, setCustomersSort] = useState('email')
  const [customersDirection, setCustomersDirection] = useState('asc')
  const [stockFilter,setStockFilter]=useState('')
  const [draft,setDraft]=useState<Shortage>()
  const [shortcut, setShortcut] = useState<Destination>()
  const [report, setReport] = useState<'sales' | 'purchases' | 'profit'>('sales')
  const [analytics, setAnalytics] = useState<Analytics | null>(null)
  const [analyticsLoading, setAnalyticsLoading] = useState(false)
  const [analyticsFrom, setAnalyticsFrom] = useState(() => new Date(Date.now() - 29 * 86400000).toISOString().slice(0, 10))
  const [analyticsTo, setAnalyticsTo] = useState(() => new Date().toISOString().slice(0, 10))
  const administrator = currentUser?.roles.includes('Admin') ?? false
  const management = administrator || !!currentUser?.roles.includes('Manager')
  const warehouse = !management && !!currentUser?.roles.includes('WarehouseStaff')
  const isStaff = management || warehouse
  const [profile, setProfile] = useState<Profile>()
  const [profileError, setProfileError] = useState('')
  const [attempt, retryProfile] = useState(0)
  useEffect(() => {
    if (!currentUser || isStaff) return
    const controller = new AbortController()
    const { signal } = controller
    api<Profile>('/customer/profile', { signal }).then(value => {
      if (!signal.aborted) { setProfile(value); setProfileError('') }
    }).catch(error => { if (!signal.aborted) setProfileError(error.message) })
    return () => controller.abort()
  }, [currentUser, isStaff, attempt])

  useEffect(()=>{
    if (!isStaff || activeSection!=='inventory') return
    const c=new AbortController()
    api<Category[]>('/categories',{signal:c.signal}).then(rows=>{
      if(!c.signal.aborted){setCategories(rows);setCategoryError('')}
    }).catch(e=>{if(!c.signal.aborted)setCategoryError(e.message)})
    return ()=>c.abort()
  },[isStaff,activeSection,catalogRevision])
  useEffect(()=>{
    if(!currentUser || isStaff) return
    const c=new AbortController()
    const signal=c.signal
    api<PaymentMode>('/payments/mode',{signal}).then(mode=>{if(!signal.aborted)setPaymentMode(mode)})
      .catch(()=>{if(!signal.aborted)setError('Could not check payment mode. Refresh to retry.')})
    const id=Number(new URLSearchParams(window.location.search).get('payment'))
    if(Number.isSafeInteger(id)&&id>0){
      void paymentAction(id,'refresh',signal).then(result=>{
        if(signal.aborted)return
        window.history.replaceState({},'',window.location.pathname)
        setLists(old=>({...old,orders:{...defaults,search:result.orderNumber}}))
        setReturnHistory(false);setActiveSection('orders')
        setMessage(result.paymentStatus==='Paid'?'Stripe test payment confirmed.':result.paymentStatus==='Expired'?'Reservation released.':'Payment is not complete. Continue or cancel below.')
      }).catch(()=>{if(!signal.aborted)setError('Could not verify payment. Check My orders before placing another order.')})
    }
    return ()=>c.abort()
  },[currentUser,isStaff])
  const alerts = useNotifications(warehouse ? undefined : currentUser?.email, management)
  const pending = alerts.feed?.pending
  const [returnTarget, setReturnTarget] = useState<'pending' | number | undefined>()
  const [returnVisit, setReturnVisit] = useState(0)
  function showRequests(target?: 'pending' | number) {
    if (target!==undefined) setLists(old=>({...old,pendingQueue:{...defaults,status:'Pending'},focusedRequest:defaults}))
    setReturnTarget(target)
    setReturnVisit(n => n + 1)
    navigateTo('returns')
  }

  const productRequest=useRef<AbortController | null>(null)
  const customerRequest=useRef<AbortController | null>(null)
  const productTimer=useRef<number | undefined>(undefined)
  const customerTimer=useRef<number | undefined>(undefined)
  useEffect(()=>()=>{
    clearTimeout(productTimer.current)
    clearTimeout(customerTimer.current)
    productRequest.current?.abort()
    customerRequest.current?.abort()
  },[])

  const refresh = useCallback(async (page = productPageInfo.page, search = query, sortBy = productSort, direction = productDirection,
    includeInactive = activeSection === 'inventory' && includeInactiveProducts, size = productPageInfo.pageSize) => {
    clearTimeout(productTimer.current)
    productRequest.current?.abort()
    const controller=new AbortController()
    productRequest.current=controller
    try {
      const result = await api<PagedResult<Product>>(listUrl('/products', page, search, sortBy, direction, includeInactive, size), {signal:controller.signal})
      if(controller.signal.aborted) return
      setProducts(result.items); setProductPageInfo(result); setError('')
    }
    catch (caught) { if(!controller.signal.aborted) setError(caught instanceof Error ? caught.message : 'Could not load inventory.') }
    finally { if(!controller.signal.aborted) setLoading(false) }
  }, [productPageInfo.page, productPageInfo.pageSize, query, productSort, productDirection, activeSection, includeInactiveProducts])
  const refreshCustomers = useCallback(async (page = customersPageInfo.page, search = customersSearch, sortBy = customersSort, direction = customersDirection, size = customersPageInfo.pageSize) => {
    clearTimeout(customerTimer.current)
    customerRequest.current?.abort()
    const controller=new AbortController()
    customerRequest.current=controller
    try {
      const result = await api<PagedResult<RegisteredCustomer>>(listUrl('/admin/customers', page, search, sortBy, direction, false, size), {signal:controller.signal})
      if(controller.signal.aborted) return
      setCustomers(result.items); setCustomersPageInfo(result)
    }
    catch (caught) { if(!controller.signal.aborted) setError(caught instanceof Error ? caught.message : 'Could not load customers.') }
  }, [customersPageInfo.page, customersPageInfo.pageSize, customersSearch, customersSort, customersDirection])
  const refreshAnalytics = useCallback(async (from = analyticsFrom, to = analyticsTo) => {
    if (from > to) { setError('The start date must be on or before the end date.'); return }
    setAnalyticsLoading(true); setError('')
    try {
      const params = new URLSearchParams({ from, to })
      setAnalytics(await api<Analytics>(`/analytics?${params.toString()}`))
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not load analytics.') }
    finally { setAnalyticsLoading(false) }
  }, [analyticsFrom, analyticsTo])
  useEffect(() => {
    const controller = new AbortController()
    api<AuthSession>('/auth/me', { signal: controller.signal })
      .then(async (session) => {
        setCurrentUser(session)
        setAuthLoading(false)
        try {
          if (session.roles.some(role=>['Admin','Manager','WarehouseStaff'].includes(role))) {
            const productPage = await api<PagedResult<Product>>(listUrl('/products', 1, '', 'name', 'asc'))
            if (controller.signal.aborted) return
            setProducts(productPage.items); setProductPageInfo(productPage)
            setLoading(false)
            if (!session.roles.some(role=>role==='Admin' || role==='Manager')) return
            const customerPage = await api<PagedResult<RegisteredCustomer>>(listUrl('/admin/customers', 1, '', 'email', 'asc'))
            setCustomers(customerPage.items); setCustomersPageInfo(customerPage)
          }
        } catch (caught) {
          if (!controller.signal.aborted) {
            setError(caught instanceof Error ? caught.message : 'Could not load workspace data.')
            setLoading(false)
          }
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) { setProfile(undefined); setCurrentUser(null); setProducts([]); setLoading(false) }
      })
      .finally(() => { if (!controller.signal.aborted) setAuthLoading(false) })
    return () => controller.abort()
  }, [])

  const visible = products
  const cartTotal = cart.reduce((sum, line) => sum + line.product.unitPrice * line.quantity, 0)
  const [rates,setRates]=useState<Rates>()
  const [ratesError,setRatesError]=useState('')
  const [rateAttempt,reloadRates]=useState(0)
  const [delivery,setDelivery]=useState('Standard')
  const shopping = !!currentUser && !isStaff && activeSection==='checkout' && cart.length>0
  useEffect(()=>{
    if(!shopping)return
    const c=new AbortController()
    api<Rates>('/shipping',{signal:c.signal}).then(result=>{
      if(!c.signal.aborted){setRates(result);setRatesError('');if(result.express===null)setDelivery('Standard')}
    }).catch(e=>{if(!c.signal.aborted){setRates(undefined);setRatesError(e.message)}})
    return ()=>c.abort()
  },[shopping,rateAttempt])
  const merchandise = quote?.total ?? Math.round(cartTotal*100)/100
  const standard = rates && rates.freeFrom!==null && merchandise>=rates.freeFrom ? 0 : rates?.standard ?? 0
  const shippingFee = delivery==='Express' ? rates?.express ?? 0 : standard
  const payable = isStaff ? cartTotal : merchandise + shippingFee

  const greeting = currentDate.getHours() < 12 ? 'Good morning' : currentDate.getHours() < 18 ? 'Good afternoon' : 'Good evening'
  const today = new Intl.DateTimeFormat('en-US', { weekday: 'long', month: 'long', day: 'numeric' }).format(currentDate)

  function openOverview(target: Destination, range: {from:string; to:string}, search = '') {
    if (target === 'stockAlerts') return navigateTo('stockAlerts',search)
    if (target === 'returns') return showRequests('pending')
    if (target === 'sales' || target === 'profit' || target === 'costs' || target === 'expense') {
      navigateTo('analytics')
      setAnalyticsFrom(range.from); setAnalyticsTo(range.to)
      setReport(target === 'sales' ? 'sales' : 'profit')
      void refreshAnalytics(range.from, range.to)
    } else if (target === 'product' || target === 'inventory') {
      navigateTo('inventory', search, true)
      setEditingProduct(null); setShowForm(target === 'product')
    } else {
      navigateTo(target === 'purchase' ? 'purchaseOrders' : target)
      if (target === 'adminOrders') setLists(old=>({...old,adminOrders:{...defaults,status:search}}))
      if (target === 'checkout') { setQuery(''); void refresh(1, '') }
    }
    setShortcut(target)
  }

  function navigateTo(section: Section, orderSearch = '', dashboard = false) {
    if (['staff','shipping','security'].includes(section) && !administrator) return
    if (warehouse && !['factor','home','inventory','stockAlerts','adminOrders','suppliers','purchaseOrders'].includes(section)) return
    if (section === 'inventory' && !isStaff) return
    if (!isStaff) { alerts.setPage(1); setMessage(''); setError('') }
    if (section === 'orders') {
      const pendingOnly = orderSearch === 'Pending returns'
      setReturnHistory(orderSearch === 'Returns' || pendingOnly)
      if (pendingOnly) {
        setReturnTab('requests')
        setLists(old=>({...old,requests:{...defaults,status:'Pending'}}))
      } else if (orderSearch && orderSearch !== 'Returns') {
        const status = orderSearch === 'Active' ? 'Active' : ''
        setLists(old=>({...old,orders:{...defaults,status,search:status || orderSearch==='All'?'':orderSearch}}))
      }
    }
    setDraft(undefined)
    if(section==='stockAlerts') setStockFilter(orderSearch)
    setShortcut(undefined)
    setActiveSection(section)
    if (section === 'inventory' && dashboard) {
      setQuery(orderSearch); setProductSort('stock'); setProductDirection('asc'); setIncludeInactiveProducts(false)
      void refresh(1, orderSearch, 'stock', 'asc', false)
    } else if (section === 'inventory') {
      setIncludeInactiveProducts(true)
      void refresh(1, query, productSort, productDirection, true)
    } else if (activeSection === 'inventory') {
      setIncludeInactiveProducts(false)
      void refresh(1, query, productSort, productDirection, false)
    }
    if (section !== 'home' && section !== 'inventory') { setShowForm(false); setEditingProduct(null) }
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }

  async function authenticate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setSaving(true); setError('')
    try {
      if (authMode === 'forgot') {
        const result = await api<{ detail: string }>('/auth/forgot-password', { method: 'POST', body: JSON.stringify({ email: form.get('email') }) })
        setMessage(result.detail); setAuthMode('login'); return
      }
      if (authMode === 'resend') {
        const result = await api<{ detail: string }>('/auth/resend-confirmation', { method: 'POST', body: JSON.stringify({ email: form.get('email') }) })
        setMessage(result.detail); setAuthMode('login'); return
      }
      if (authMode === 'confirm') {
        const result = await api<{ detail: string }>('/auth/confirm-email', { method: 'POST', body: JSON.stringify({ email: form.get('email'), token: form.get('token') }) })
        setMessage(result.detail); setAuthMode('login'); window.history.replaceState({}, '', window.location.pathname); return
      }
      if (authMode === 'reset') {
        const result = await api<{ detail: string }>('/auth/reset-password', { method: 'POST', body: JSON.stringify({ email: form.get('email'), token: form.get('token'), newPassword: form.get('password') }) })
        setMessage(result.detail); setAuthMode('login'); window.history.replaceState({}, '', window.location.pathname); return
      }
      if (authMode === 'register') {
        const result = await api<{ detail: string }>('/auth/register', { method: 'POST', body: JSON.stringify({ email: form.get('email'), password: form.get('password') }) })
        setMessage(result.detail); setAuthMode('login'); return
      }
      const session = secondStep
        ? await api<AuthSession>('/auth/two-factor/verify',{method:'POST',body:JSON.stringify({code:form.get('code'),recovery:secondStep==='recovery'})})
        : await api<AuthSession | {requiresTwoFactor:true}>('/auth/login', { method:'POST', body:JSON.stringify({email:form.get('email'),password:form.get('password')}) })
      if ('requiresTwoFactor' in session) {setMessage('');setSecondStep('app');return}
      setSecondStep(undefined)
      setCurrentUser(session); setActiveSection('home'); setMessage('Signed in successfully.')
      if (session.roles.some(role=>role==='Admin' || role==='Manager')) await Promise.all([refresh(), refreshCustomers()])
      else if (session.roles.includes('WarehouseStaff')) await refresh()

    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not sign in.') }
    finally { setSaving(false) }
  }

  async function logout() {
    try { await api<void>('/auth/logout', { method: 'POST' }) }
    catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not sign out.') }
    clearTimeout(productTimer.current)
    clearTimeout(customerTimer.current)
    productRequest.current?.abort()
    customerRequest.current?.abort()
    setCategories(undefined); setManageCategories(false); setCategoryError('')
    setPaymentMode(undefined)
    setDraft(undefined); alerts.reset()
    setLists({}); setReturnHistory(false); setReturnTab('eligible'); setMessage(''); setError('')
    setLastSale(undefined)
    setProfile(undefined); setCurrentUser(null); setProducts([]); setDelivery('Standard'); setRates(undefined); clearCoupon(); setCart([]); setActiveSection('home'); setShowForm(false)
  }

  function addToCart(product: CartProduct) {
    setCart((lines) => {
      const line = lines.find((item) => item.product.id === product.id)
      if (!line) return [...lines, { product, quantity: 1 }]
      return lines.map((item) => item.product.id === product.id ? { ...item, product, quantity: Math.min(item.quantity + 1, limit(product)) } : item)
    })
    setMessage(isStaff ? '' : product.name + ' added to your cart.')
  }

  async function checkout(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!rates || !cart.length || needsCoupon || checking || saving) return
    const form = new FormData(event.currentTarget)
    setSaving(true); setError('')
    try {
      const order = await api<CustomerOrder>('/orders', { method: 'POST', body: JSON.stringify({
        items: cart.map((line) => ({ productId: line.product.id, quantity: line.quantity })),
        shippingMethod: delivery, expectedShippingFee: shippingFee,
        couponCode: quote?.code, expectedTotal: quote?.total,
        recipientName: form.get('recipientName'), addressLine: form.get('addressLine'), city: form.get('city'), postalCode: form.get('postalCode'),
      }) })
      setMessage(order.paymentStatus==='Pending'?'Stock reserved. Opening Stripe test checkout…':`Order ${order.orderNumber} placed · ${money.format(order.total)}`)
      setDelivery('Standard'); setRates(undefined); clearCoupon(); setCart([]); setLists(old=>({...old,orders:defaults})); setReturnHistory(false); setActiveSection('orders')
      if(order.paymentStatus==='Pending'){
        try {await paymentAction(order.id,'checkout')}
        finally {setMessage('');refreshOrderList(n=>n+1)}
      }
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not complete sale.') }
    finally { setSaving(false) }
  }

  async function recordPosSale() {
    if (!cart.length) return
    setSaving(true); setError('')
    try {
      const sale = await api<SaleReceipt>('/sales', { method: 'POST', body: JSON.stringify({
        items: cart.map((line) => ({ productId: line.product.id, quantity: line.quantity })),
      }) })
      setLastSale(sale)
      setMessage(`Sale ${sale.orderNumber} recorded · ${money.format(sale.total)}`)
      setDelivery('Standard'); setRates(undefined); clearCoupon(); setCart([]); await refresh()
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not record the sale.') }
    finally { setSaving(false) }
  }

  function changeQuantity(product: CartProduct, quantity: number) {
    if (quantity < 1) { if(cart.length===1) clearCoupon(); setCart((lines) => lines.filter((line) => line.product.id !== product.id)); return }
    setCart((lines) => lines.map((line) => line.product.id === product.id
      ? { ...line, quantity: Math.min(quantity, limit(product)) }
      : line))
  }

  async function updateOrderStatus(order: CustomerOrder, status: string, tracking?:Tracking) {
    try {
      const updated = await api<CustomerOrder>(`/orders/${order.id}/status`, { method: 'PUT', body: JSON.stringify({ status, ...tracking }) })
      refreshOrderList(n=>n+1)
      setMessage(`Order ${updated.orderNumber} moved to ${updated.status}.`)
      if (updated.status === 'Cancelled') await refresh()
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not update order status.') }
  }

  async function saveProduct(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const formElement = event.currentTarget
    const form = new FormData(formElement)
    setSaving(true); setError('')
    try {
      const details = {
        catalog: await readCatalog(form),
        sku: form.get('sku'), name: form.get('name'), description: form.get('description') || null,
        unitPrice: Number(form.get('unitPrice')), reorderLevel: Number(form.get('reorderLevel')),
      }
      if (editingProduct) {
        await api<Product>(`/products/${editingProduct.id}`, { method: 'PUT', body: JSON.stringify(details) })
        setMessage(`${String(form.get('name'))} updated.`)
      } else {
        await api<Product>('/products', { method: 'POST', body: JSON.stringify({ ...details, initialStock: Number(form.get('initialStock')) }) })
        setMessage('Product added to inventory.')
      }
      reloadCategories(n=>n+1); formElement.reset(); setShowForm(false); setEditingProduct(null); await refresh()
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not save product.') }
    finally { setSaving(false) }
  }

  async function setProductActive(product: Product, isActive: boolean) {
    try {
      await api<Product>(`/products/${product.id}/activation`, { method: 'PUT', body: JSON.stringify({ isActive }) })
      setMessage(`${product.name} ${isActive ? 'activated' : 'deactivated'}.`)
      await refresh()
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not update product status.') }
  }

  async function adjustStock(product: Product, quantityChange: number) {
    try {
      const updated = await api<Product>(`/products/${product.id}/stock-adjustments`, { method: 'POST', body: JSON.stringify({ quantityChange }) })
      setProducts((items) => items.map((item) => item.id === updated.id ? updated : item))
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'Could not adjust stock.') }
  }

  if (authLoading) return <main className="auth-page"><section className="auth-card"><span className="brand-mark">S</span><p>Checking your session…</p></section></main>

  if (!currentUser && secondStep) return <main className="auth-page"><form className="auth-card" onSubmit={authenticate}>
    <p className="kicker">STOCKPILOT · STEP 2 OF 2</p>
    <h1>Verify your sign-in</h1>
    <p className="auth-description">{secondStep==='app'?'Enter the current code from your authenticator app.':'Enter one of your unused recovery codes.'}</p>
    {error && <div className="alert error" role="alert">{error}</div>}
    <CodeField recovery={secondStep==='recovery'}/>
    <button className="button primary" disabled={saving}>Verify and sign in</button>
    <p className="auth-switch"><button type="button" disabled={saving} onClick={()=>{setError('');setSecondStep(secondStep==='app'?'recovery':'app')}}>{secondStep==='app'?'Use a recovery code':'Use authenticator app'}</button></p>
    <p className="auth-switch"><button type="button" disabled={saving} onClick={async()=>{
      setSaving(true)
      try {await api('/auth/two-factor/cancel',{method:'POST'});setSecondStep(undefined);setError('')}
      catch{setError('Could not cancel sign-in. Please retry.')}
      finally{setSaving(false)}
    }}>Back to sign in</button></p>
  </form></main>
  if (!currentUser) return <main className="auth-page"><form className="auth-card" onSubmit={authenticate}>
    <a className="brand auth-brand" href="#"><span className="brand-mark">S</span>stockpilot<span className="brand-dot">.</span></a>
    <p className="kicker">INVENTORY THAT MOVES WITH YOU</p>
    <h1>{authMode === 'login' ? 'Welcome back' : authMode === 'register' ? 'Create your customer account' : authMode === 'forgot' ? 'Reset your password' : authMode === 'resend' ? 'Resend confirmation email' : authMode === 'reset' ? 'Choose a new password' : 'Confirm your email'}</h1>
    <p className="auth-description">{authMode === 'login' ? 'Sign in to continue to your workspace.' : authMode === 'register' ? 'Register to browse products and make purchases.' : authMode === 'forgot' ? 'We’ll email a password reset link if that account exists.' : authMode === 'resend' ? 'We’ll send another confirmation link if your account needs one.' : authMode === 'reset' ? 'Enter a new password for your StockPilot account.' : authMode === 'confirm' ? 'Confirm your email address to activate your account.' : ''}</p>
    {error && <div className="alert error" role="alert">{error}</div>}
    {message && <div className="alert success" role="status">{message}</div>}
    {(authMode !== 'confirm') && <label>Email address<input name="email" type="email" autoComplete="email" required defaultValue={new URLSearchParams(window.location.search).get('email') ?? ''} readOnly={authMode === 'reset'} /></label>}
    {(authMode === 'confirm' || authMode === 'reset') && <><input type="hidden" name="email" value={new URLSearchParams(window.location.search).get('email') ?? ''} /><input type="hidden" name="token" value={new URLSearchParams(window.location.search).get('token') ?? ''} /></>}
    {(authMode === 'login' || authMode === 'register' || authMode === 'reset') && <label>Password<input name="password" type="password" autoComplete={authMode === 'login' ? 'current-password' : 'new-password'} minLength={8} required /></label>}
    <button className="button primary" disabled={saving}>{saving ? 'Please wait…' : authMode === 'login' ? 'Sign in' : authMode === 'register' ? 'Create account' : authMode === 'forgot' ? 'Send reset link' : authMode === 'resend' ? 'Send confirmation link' : authMode === 'reset' ? 'Reset password' : 'Confirm email'}</button>
    {authMode === 'login' && <><p className="auth-switch">New customer? <button type="button" onClick={() => { setAuthMode('register'); setError(''); setMessage('') }}>Create an account</button></p><p className="auth-switch"><button type="button" onClick={() => { setAuthMode('forgot'); setError(''); setMessage('') }}>Forgot password?</button></p><p className="auth-switch"><button type="button" onClick={() => { setAuthMode('resend'); setError(''); setMessage('') }}>Resend confirmation email</button></p></>}
    {authMode !== 'login' && authMode !== 'confirm' && <p className="auth-switch"><button type="button" onClick={() => { setAuthMode('login'); setError(''); setMessage('') }}>Back to sign in</button></p>}
  </form></main>

  const count = cart.reduce((sum,line)=>sum+line.quantity,0)
  const customerTitle = activeSection==='factor' ? 'Two-factor authentication' : activeSection === 'wishlist' ? 'My wishlist' : activeSection === 'shop' ? 'Shop' : activeSection === 'inbox' ? 'Notifications' :
    activeSection === 'profile' ? 'My profile' : activeSection === 'checkout' ? 'Shopping cart' :
    activeSection === 'orders' ? (returnHistory ? 'Returns & refunds' : 'My orders') : 'Overview'
  const customerLinks = [
    ['home','▦','Overview'], ['shop','▤','Shop'], ['wishlist','♡','My wishlist'],
    ['orders','▧','My orders'], ['orders','↩','Returns & refunds','Returns'],
    ['inbox','◉','Notifications'], ['profile','◎','My profile']
  ] as const
  return <HistoryContext.Provider value={{lists,setLists}}><div className="shell">
    <aside className="sidebar">
      <a className="brand" href="#home" onClick={(event) => { event.preventDefault(); navigateTo('home') }}><span className="brand-mark">S</span>stockpilot<span className="brand-dot">.</span></a>
      <p className="nav-caption">WORKSPACE</p>
      {!isStaff && customerLinks.map(([section,icon,label,search])=><a key={label} title={label}
        className={'nav-link '+(customerTitle===label?'selected':'')} href={'#'+(search?'returns':section)}
        onClick={e=>{e.preventDefault();navigateTo(section,search)}}><span>{icon}</span> {label}</a>)}
      {isStaff && <>
        <a className={`nav-link ${activeSection === 'home' ? 'selected' : ''}`} href="#home" onClick={e=>{e.preventDefault();navigateTo('home')}}><span>▦</span> Overview</a>
        <a className={`nav-link ${activeSection === 'inventory' ? 'selected' : ''}`} href="#inventory" onClick={e=>{e.preventDefault();navigateTo('inventory')}}><span>▤</span> Inventory</a>
        <a className={`nav-link ${activeSection === 'stockAlerts' ? 'selected' : ''}`} title="Stock alerts" href="#stock-alerts" onClick={e=>{e.preventDefault();navigateTo('stockAlerts')}}><span>⚑</span> Stock alerts{alerts.feed?.stock?' ('+alerts.feed.stock.total+')':''}</a>
        {management && <a className={`nav-link ${activeSection === 'checkout'  ? 'selected' : ''}`} href="#checkout" onClick={e=>{e.preventDefault();navigateTo('checkout')}}><span>◫</span> Point of sale</a>}
      </>}
      {isStaff && <a className={`nav-link ${activeSection === 'adminOrders' ? 'selected' : ''}`} href="#admin-orders" onClick={(event) => { event.preventDefault(); navigateTo('adminOrders') }}><span>▣</span> Orders</a>}
      {management && <div className="return-nav">
        <a className={`nav-link ${activeSection === 'returns' ? 'selected' : ''}`} href="#returns" onClick={(event) => { event.preventDefault(); showRequests() }}><span>↩</span> Returns</a>
        {!!pending && <button className="return-count side-count" aria-label={pending + ' pending returns'} onClick={() => showRequests('pending')}>{pending}</button>}
      </div>}
      {isStaff && <a className={`nav-link ${activeSection === 'suppliers' ? 'selected' : ''}`} href="#suppliers" onClick={(event) => { event.preventDefault(); navigateTo('suppliers') }}><span>▱</span> Suppliers</a>}
      {isStaff && <a className={`nav-link ${activeSection === 'purchaseOrders' ? 'selected' : ''}`} href="#purchase-orders" onClick={(event) => { event.preventDefault(); navigateTo('purchaseOrders') }}><span>▤</span> Purchase orders</a>}
      {administrator && <a className={'nav-link '+(activeSection==='shipping'?'selected':'')} href="#shipping" onClick={e=>{e.preventDefault();navigateTo('shipping')}}><span>▰</span> Shipping rates</a>}
      {management && <a className={'nav-link '+(activeSection==='coupons'?'selected':'')} href="#coupons" onClick={e=>{e.preventDefault();navigateTo('coupons')}}><span>%</span> Coupons</a>}
      {management && <a className={`nav-link ${activeSection === 'customers' ? 'selected' : ''}`} href="#customers" onClick={(event) => { event.preventDefault(); navigateTo('customers') }}><span>♙</span> Customers</a>}
      {management && <a className={`nav-link ${activeSection === 'analytics' ? 'selected' : ''}`} href="#analytics" onClick={(event) => { event.preventDefault(); navigateTo('analytics'); setReport('sales'); void refreshAnalytics() }}><span>▥</span> Analytics</a>}
      {management && <a className={`nav-link ${activeSection === 'audit' ? 'selected' : ''}`} href="#audit" onClick={(event) => { event.preventDefault(); navigateTo('audit') }}><span>◷</span> Audit history</a>}
      {administrator && <a className={'nav-link '+(activeSection==='staff'?'selected':'')} href="#staff" onClick={e=>{e.preventDefault();navigateTo('staff')}}><span>♙</span> Staff</a>}
      {administrator && <a className={'nav-link '+(activeSection==='security'?'selected':'')} href="#security" onClick={e=>{e.preventDefault();navigateTo('security')}}><span>◈</span> Security log</a>}
      <a className={'nav-link '+(activeSection==='factor'?'selected':'')} href="#factor" title="Two-factor authentication" onClick={e=>{e.preventDefault();navigateTo('factor')}}><span>◇</span> Two-factor login</a>
      <div className="profile"><span className="avatar">{currentUser.email.slice(0, 2).toUpperCase()}</span><span className="profile-info"><b>{currentUser.email}</b><small>{administrator ? 'Administrator' : warehouse ? 'Warehouse Staff' : management ? 'Manager' : 'Customer'}</small></span><button className="signout" onClick={() => void logout()}>Sign out</button></div>
    </aside>

    <main id="home" className="main">
      <header className="topbar"><div>Workspace <span>/</span> <b>{!isStaff ? customerTitle : activeSection === 'factor' ? 'Two-factor authentication' : activeSection === 'security' ? 'Security log' : activeSection === 'staff' ? 'Staff' : activeSection === 'shipping' ? 'Shipping' : activeSection === 'coupons' ? 'Coupons' : activeSection === 'home' ? (warehouse?'Warehouse overview':'Overview') : activeSection === 'stockAlerts' ? 'Stock alerts' : activeSection === 'inventory' ? 'Inventory' : activeSection === 'checkout' ? (isStaff ? 'Point of sale' : 'Shopping cart') : activeSection === 'returns' ? 'Returns & refunds' : activeSection === 'adminOrders' ? 'Manage orders' : activeSection === 'purchaseOrders' ? 'Purchase orders' : activeSection === 'suppliers' ? 'Suppliers' : activeSection === 'customers' ? 'Customers' : activeSection === 'analytics' ? 'Analytics' : activeSection === 'audit' ? 'Audit history' : 'My orders'}</b></div>
        {!isStaff && <CartButton cart={()=>navigateTo('checkout')} count={count}/>}
        {!warehouse && <NotificationBell alerts={alerts} openStock={()=>navigateTo('stockAlerts')} openRequest={item => isStaff ? showRequests(item.id) : item.orderNumber ? navigateTo('orders', item.orderNumber) : navigateTo('wishlist')} />}<div className="health"><i /> All systems operational <span className="separator" /> {today}</div></header>
      {!isStaff ? <section className="welcome buyer-welcome"><div>
        <p className="kicker">MY ACCOUNT</p>
        <h1>{activeSection==='home' ? greeting+', '+(profile?.fullName || currentUser.email.split('@')[0])+'!' : customerTitle}</h1>
        {activeSection==='home' && <p>Track your orders, manage returns and shop again.</p>}
      </div>{activeSection==='checkout' && count>0 && <button className="button subtle" onClick={()=>navigateTo('shop')}>Continue shopping</button>}</section> :
      <section className="welcome"><div>
        <p className="kicker">{activeSection === 'factor' ? 'ACCOUNT SECURITY' : activeSection === 'security' ? 'ADMINISTRATION' : activeSection === 'staff' ? 'ADMINISTRATION' : activeSection === 'shipping' ? 'FULFILLMENT' : activeSection === 'coupons' ? 'PROMOTIONS' : activeSection === 'home' ? 'YOUR STORE AT A GLANCE' : activeSection === 'stockAlerts' ? 'REPLENISHMENT' : activeSection === 'inventory' ? 'CATALOG MANAGEMENT' : activeSection === 'orders' ? 'PURCHASE HISTORY' : activeSection === 'returns' ? 'SALES' : activeSection === 'adminOrders' ? 'ORDER MANAGEMENT' : activeSection === 'purchaseOrders' ? 'PURCHASING' : activeSection === 'suppliers' ? 'PURCHASING' : activeSection === 'customers' ? 'CUSTOMER DIRECTORY' : activeSection === 'analytics' ? 'BUSINESS PERFORMANCE' : activeSection === 'audit' ? 'ACCOUNTABILITY LOG' : 'CHECKOUT'}</p>
        <h1>{activeSection === 'factor' ? 'Two-factor authentication' : activeSection === 'security' ? 'Security log' : activeSection === 'staff' ? 'Staff' : activeSection === 'shipping' ? 'Shipping' : activeSection === 'coupons' ? 'Coupons' : activeSection === 'home' ? <>{greeting} <span>☀</span></> : activeSection === 'stockAlerts' ? 'Stock alerts' : activeSection === 'inventory' ? 'Inventory' : activeSection === 'orders' ? 'My orders' : activeSection === 'returns' ? 'Returns & refunds' : activeSection === 'adminOrders' ? 'Manage orders' : activeSection === 'purchaseOrders' ? 'Purchase orders' : activeSection === 'suppliers' ? 'Suppliers' : activeSection === 'customers' ? 'Customers' : activeSection === 'analytics' ? 'Analytics' : activeSection === 'audit' ? 'Audit history' : isStaff ? 'Point of sale' : 'Checkout'}</h1>
        <p>{activeSection === 'factor' ? 'Protect your own sign-in with a second step.' : activeSection === 'security' ? 'Review sign-ins and staff access changes.' : activeSection === 'staff' ? 'Invite team members and manage staff access.' : activeSection === 'shipping' ? 'Configure delivery options for customer orders.' : activeSection === 'coupons' ? 'Manage checkout discounts and track usage.' : activeSection === 'home' && warehouse ? 'Manage incoming stock and outgoing deliveries.' : activeSection === 'home' ? 'Here’s what’s happening in your store.' : activeSection === 'stockAlerts' ? 'Review shortages and prepare purchase orders. Alerts clear above the reorder level.' : activeSection === 'inventory' ? 'Manage products, prices, and stock levels.' : activeSection === 'orders' ? 'Review your recent orders and delivery details.' : activeSection === 'returns' ? 'Record returns for walk-in sales and shipped customer orders.' : activeSection === 'adminOrders' ? 'Review customer purchases and update fulfillment status.' : activeSection === 'purchaseOrders' ? 'Order stock from suppliers and track incoming deliveries.' : activeSection === 'suppliers' ? 'Manage supplier contacts and availability for new purchase orders.' : activeSection === 'customers' ? 'Customers registered with StockPilot.' : activeSection === 'analytics' ? 'Review sales, purchase costs and inventory alerts.' : activeSection === 'audit' ? 'Review recent stock and order changes.' : 'Review your cart and enter delivery details.'}</p>
      </div>{isStaff && activeSection === 'inventory' && <button className="button primary" onClick={() => { setEditingProduct(null); setShowForm((open) => !open) }}>＋ Add product</button>}</section>}

      {error && <div className="alert error" role="alert">{error}<button onClick={() => setError('')}>×</button></div>}
      {message && <div className="alert success" role="status">✓ {message}<button onClick={() => setMessage('')}>×</button></div>}

      {activeSection==='shipping' && administrator && <ShippingSettings/>}
      {activeSection==='coupons' && management && <Coupons/>}
      {activeSection==='factor' && <TwoFactor email={currentUser.email}/>}
      {activeSection==='staff' && administrator && <StaffAccess/>}
      {activeSection==='home' && warehouse && <WarehouseHome go={navigateTo}/>}
      {activeSection === 'home' && management && <Overview administrator={administrator} revision={alerts.overviewRevision} go={openOverview} />}
      {!isStaff && activeSection==='home' && <CustomerHome alerts={alerts} go={navigateTo} add={addToCart} count={count} total={cartTotal}/>}
      {!isStaff && activeSection==='shop' && <Shop revision={alerts.revision} add={addToCart}/>}
      {!isStaff && activeSection==='wishlist' && <Wishlist revision={alerts.revision} add={addToCart} shop={()=>navigateTo('shop')}/>}
      {!isStaff && activeSection==='inbox' && <div className="buyer"><Inbox full alerts={alerts} open={id=>id?navigateTo('orders',id):navigateTo('wishlist')}/></div>}
      {!isStaff && activeSection==='profile' && (profile
        ? <CustomerProfile data={profile} update={setProfile} orders={()=>navigateTo('orders')} />
        : profileError ? <div role="alert">{profileError} <button className="button subtle" onClick={()=>retryProfile(n=>n+1)}>Retry</button></div> : <p>Loading profile…</p>)}

      {isStaff && activeSection==='inventory' && categoryError && <div role="alert" className="alert error">{categoryError}<button onClick={()=>reloadCategories(n=>n+1)}>Retry</button></div>}
      {isStaff && activeSection==='inventory' && manageCategories && categories && <Categories rows={categories} close={()=>setManageCategories(false)}
        changed={async()=>{setCategories(await api<Category[]>('/categories'));await refresh()}}/>}
      {showForm && isStaff && activeSection === 'inventory' && categories && <form key={editingProduct?.id ?? 'new-product'} className="product-form" onSubmit={saveProduct}>
        <div className="form-title"><div><h2>{editingProduct ? 'Edit product' : 'Add a product'}</h2><p>{editingProduct ? 'Update catalog details. Stock is adjusted separately.' : 'Enter item details and starting stock.'}</p></div><button type="button" className="close" onClick={() => { setShowForm(false); setEditingProduct(null) }}>×</button></div>
        <CatalogFields item={editingProduct} categories={categories} manage={()=>setManageCategories(true)}/>
        <label>Product name<input name="name" required minLength={2} maxLength={120} placeholder="e.g. Espresso beans" defaultValue={editingProduct?.name ?? ''} /></label>
        <label>SKU<input name="sku" required minLength={2} maxLength={32} placeholder="e.g. ESP-001" defaultValue={editingProduct?.sku ?? ''} /></label>
        <label>Description<input name="description" maxLength={500} placeholder="Optional details" defaultValue={editingProduct?.description ?? ''} /></label>
        <div className="form-row"><label>Unit price<input name="unitPrice" type="number" min="0.01" step="0.01" required placeholder="0.00" defaultValue={editingProduct?.unitPrice ?? ''} /></label>{!editingProduct && <label>Starting stock<input name="initialStock" type="number" min="0" required placeholder="0" /></label>}<label>Reorder level<input name="reorderLevel" type="number" min="0" required placeholder="5" defaultValue={editingProduct?.reorderLevel ?? ''} /></label></div>
        <button className="button primary" disabled={saving}>{saving ? 'Saving…' : editingProduct ? 'Save changes' : 'Save product'}</button>
      </form>}

      {activeSection === 'orders' && !isStaff && <>
        {returnHistory && <div className="history-tabs">
          <button className="button subtle" aria-pressed={returnTab==='eligible'} onClick={()=>setReturnTab('eligible')}>Eligible for return</button>
          <button className="button subtle" aria-pressed={returnTab==='requests'} onClick={()=>setReturnTab('requests')}>My return requests</button>
        </div>}
        {returnHistory && returnTab==='requests' ? <MyRequests revision={alerts.revision} open={number=>navigateTo('orders',number)}/> :
        <History<CustomerOrder> key={returnHistory?'eligible':'orders'} name={returnHistory?'eligible':'orders'}
          path="/orders/mine" extra={returnHistory?'eligible=true':''} title={returnHistory?'Eligible for return':'Order history'}
          dateLabel="Order date" placeholder="Order number" amounts revision={alerts.revision+orderRevision}
          statuses={returnHistory?['Shipped','Delivered']:['Active','Placed','Processing','Shipped','Delivered','Cancelled']}>
          {(orders,reload)=><div className="orders-list">{orders.map((order) => <article className="order-card" key={order.id}>
          <div className="order-heading"><div><b>{order.orderNumber}</b><small>{new Intl.DateTimeFormat('en-US', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(order.createdUtc))}</small></div><span className="pill good"><i />{order.status}</span></div>
          {order.couponCode && <p>Coupon {order.couponCode} · {money.format(order.discount)} saved. Item prices include the discount.</p>}
          <div className="order-items">{order.items.map((item) => <div key={item.id}><span>{item.productName} <small>× {item.quantity}</small></span><b>{money.format(item.lineTotal)}</b></div>)}</div>
          <DeliveryInfo order={order}/>
          <div className="order-delivery"><span>Deliver to {order.recipientName} · {order.addressLine}, {order.city} {order.postalCode}</span><b>{money.format(order.total)}</b></div>
          <Payment order={order} reload={reload}/>
          <OrderDocuments order={order} />
          {(order.status === 'Placed' || order.status === 'Processing') && <p className="return-availability">Returns become available once this order ships.</p>}
          {(order.status === 'Shipped' || order.status === 'Delivered') && <CustomerReturns key={order.returnVersion} order={order} hideHistory={returnHistory} refresh={async()=>{reload(); if(returnHistory) {setLists(old=>({...old,requests:defaults}));setReturnTab('requests')}}} />}
        </article>)}</div>}
        </History>}
      </>}

      {activeSection === 'returns' && management && <SalesReturns key={returnVisit} target={returnTarget} revision={alerts.revision} onChange={alerts.update} onStockChanged={() => void refresh()} />}
      {activeSection === 'adminOrders' && isStaff && <History<CustomerOrder> name="adminOrders" path="/orders"
        title="Customer orders" placeholder="Order number or email" dateLabel="Order date" amounts revision={orderRevision}
        statuses={['Active','Placed','Processing','Shipped','Delivered','Cancelled']}>
        {(adminOrders,reload)=><div className="orders-list">{adminOrders.map((order) => <article className="order-card" key={order.id}>
          <div className="order-heading"><div><b>{order.orderNumber}</b><small>{order.customerEmail} · {new Intl.DateTimeFormat('en-US', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(order.createdUtc))}</small></div><label className="order-status">Status<select value={order.status} disabled={order.paymentStatus==='Pending' || order.status === 'Delivered' || order.status === 'Cancelled'} onChange={(event) => void updateOrderStatus(order, event.target.value)}>{(order.status==='Shipped' ? ['Shipped','Delivered'] : order.status==='Processing' ? (warehouse?['Processing']:['Processing','Cancelled']) : order.status==='Placed' ? (warehouse?['Placed','Processing']:['Placed','Processing','Cancelled']) : [order.status]).map((status) => <option key={status}>{status}</option>)}</select></label></div>
          {order.couponCode && <p>Coupon {order.couponCode} · {money.format(order.discount)} saved. Item prices include the discount.</p>}
          <div className="order-items">{order.items.map((item) => <div key={item.id}><span>{item.productName} <small>× {item.quantity}</small></span><b>{money.format(item.lineTotal)}</b></div>)}</div>
          <DeliveryInfo order={order}/>
          <div className="order-delivery"><span>{order.recipientName} · {order.addressLine}, {order.city} {order.postalCode}</span><b>{money.format(order.total)}</b></div>
          {order.status==='Processing' && <Dispatch ship={tracking=>updateOrderStatus(order,'Shipped',tracking)}/>}
          {management && <><Payment admin order={order} reload={reload}/>
          <OrderDocuments order={order} /></>}
        </article>)}</div>}
      </History>}

      {activeSection === 'stockAlerts' && isStaff && <StockAlerts key={stockFilter} initial={stockFilter}
        revision={alerts.overviewRevision} order={item=>{navigateTo('purchaseOrders');setDraft(item)}}/>}
      {activeSection === 'purchaseOrders' && isStaff && <PurchaseOrders draft={draft} clearDraft={()=>setDraft(undefined)} startCreating={!!draft || shortcut === 'purchase'} onStockChanged={() => void refresh()} onSuppliers={() => navigateTo('suppliers')} />}
      {activeSection === 'suppliers' && isStaff && <Suppliers />}
      {activeSection === 'customers' && management && <section id="customers" className="panel orders-panel">
        <div className="panel-header"><div><h2>Registered customers</h2><p>{customersPageInfo.totalCount} customer accounts</p></div><button className="button subtle" onClick={() => void refreshCustomers()}>↻ Refresh</button></div>
        <div className="list-toolbar"><label className="search">⌕ <input value={customersSearch} onChange={(event) => { const value=event.target.value; setCustomersSearch(value); clearTimeout(customerTimer.current); customerRequest.current?.abort(); customerTimer.current=window.setTimeout(()=>void refreshCustomers(1,value),250) }} placeholder="Search email" /></label><label>Sort<select value={`${customersSort}:${customersDirection}`} onChange={(event) => { const [sort, direction] = event.target.value.split(':'); setCustomersSort(sort); setCustomersDirection(direction); void refreshCustomers(1, customersSearch, sort, direction) }}><option value="email:asc">Email A–Z</option><option value="email:desc">Email Z–A</option><option value="status:asc">Unconfirmed first</option><option value="status:desc">Confirmed first</option></select></label></div>
        {customers.length === 0 ? <div className="empty">No customer accounts registered yet.</div> : <div className="table-wrap"><table className="customer-table"><thead><tr><th>EMAIL</th><th>EMAIL STATUS</th><th>ACCOUNT TYPE</th></tr></thead><tbody>{customers.map((customer) => <tr key={customer.email}><td>{customer.email}</td><td><span className={`pill ${customer.emailConfirmed ? 'good' : 'low'}`}><i />{customer.emailConfirmed ? 'Confirmed' : 'Unconfirmed'}</span></td><td>Customer</td></tr>)}</tbody></table></div>}
        <Pagination info={customersPageInfo} onSize={n=>void refreshCustomers(1,customersSearch,customersSort,customersDirection,n)} onPage={(page) => void refreshCustomers(page)} />
      </section>}

      {activeSection === 'analytics' && management && <section id="analytics" className="analytics-view">
        <div className="report-switch" role="group" aria-label="Analytics report">
          <button type="button" aria-pressed={report === 'sales'} onClick={() => setReport('sales')}>Sales</button>
          <button type="button" aria-pressed={report === 'purchases'} onClick={() => setReport('purchases')}>Purchases</button>
          <button type="button" aria-pressed={report === 'profit'} onClick={() => setReport('profit')}>Profit & loss</button>
        </div>
        {report === 'profit' ? <ProfitReport administrator={administrator} initial={shortcut ? {from:analyticsFrom,to:analyticsTo} : undefined} focus={shortcut === 'costs' || shortcut === 'expense' ? shortcut : undefined} /> : report === 'purchases' ? <PurchaseAnalytics /> : <>
        <form className="analytics-filters" onSubmit={(event) => { event.preventDefault(); void refreshAnalytics() }}><label>From<input type="date" value={analyticsFrom} onChange={(event) => setAnalyticsFrom(event.target.value)} required /></label><label>To<input type="date" value={analyticsTo} onChange={(event) => setAnalyticsTo(event.target.value)} required /></label><button type="submit" className="button primary" disabled={analyticsLoading}>{analyticsLoading ? 'Applying…' : 'Apply dates'}</button><span className="analytics-period">{analytics ? `Showing ${analytics.from} to ${analytics.to}` : 'Choose a date range and apply it.'}</span></form>
        {analytics && <><div className="metrics sales-metrics">
          <article><small>NET REVENUE</small><strong>{money.format(analytics.revenue)}</strong><span>After returns and cancellations</span></article>
          <article><small>REFUNDS</small><strong>{money.format(analytics.refunds)}</strong><span>{analytics.unitsReturned} units returned to date</span></article>
          <article><small>ORDERS</small><strong>{analytics.orderCount}</strong><span>Excludes cancelled orders</span></article>
          <article><small>NET UNITS SOLD</small><strong>{analytics.unitsSold}</strong><span>Sales in the selected period</span></article>
        </div>
          <div className="analytics-columns"><section className="panel"><div className="panel-header"><div><h2>Best sellers</h2><p>Top products by units sold</p></div></div>{analytics.bestSellers.length ? <div className="analytics-list">{analytics.bestSellers.map((item) => <div key={item.productName}><b>{item.productName}</b><span>{item.quantity} sold</span><strong>{money.format(item.revenue)}</strong></div>)}</div> : <div className="empty">No sales for this period.</div>}</section>
          <section className="panel"><div className="panel-header"><div><h2>Low stock</h2><p>Items at or below reorder level</p></div></div>{analytics.lowStock.length ? <div className="analytics-list">{analytics.lowStock.map((item) => <div key={item.sku}><b>{item.productName}<small>{item.sku}</small></b><span>{item.inStock} in stock</span><strong>Reorder at {item.reorderLevel}</strong></div>)}</div> : <div className="empty">No low stock items.</div>}</section></div></>}
        </>}
      </section>}

      {activeSection==='security' && administrator && <History<AccessEvent> name="security" path="/admin/security" title="Account activity" placeholder="Action, email or role">
        {events=><div className="audit-list">{events.map(item=><article className="audit-event" key={item.id}>
          <div className="audit-main"><b>{item.action}</b><span>{item.account}</span></div>
          <div className="audit-values">{item.detail}</div>
          <div className="audit-actor"><span>{item.actor}</span><small>{new Date(item.occurredUtc).toLocaleString()}</small></div>
        </article>)}</div>}
      </History>}
      {activeSection === 'audit' && management && <History<AuditEvent> name="audit" path="/admin/audit/history" title="Audit history" placeholder="Action, entity or user">
        {auditEvents=><div className="audit-list">{auditEvents.map((item) => <article className="audit-event" key={item.id}><div className="audit-main"><b>{item.entityLabel}</b><span>{item.action} · {item.entityType}</span></div><div className="audit-values"><span>{item.oldValue}</span><i>→</i><b>{item.newValue}</b></div><div className="audit-actor"><span>{item.actorEmail}</span><small>{new Intl.DateTimeFormat('en-US', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(item.occurredUtc))}</small></div></article>)}</div>}
      </History>}

      {!isStaff && activeSection === 'checkout' && count === 0 ?
        <section className="buyer-box empty-basket">
          <CartIcon/>
          <h2>Your cart is empty</h2>
          <p>Explore our products and add something you love.</p>
          <button className="button primary" onClick={()=>navigateTo('shop')}>Continue shopping →</button>
        </section>
        : (activeSection === 'checkout' || activeSection === 'inventory') && <div className={`workspace-grid ${activeSection === 'inventory' || !isStaff ? 'inventory-only' : ''} ${!isStaff?'buyer-cart':''}`}>
        {isStaff &&
        <section id="inventory" className="panel inventory">
          <div className="panel-header"><div><h2>Inventory</h2><p>Manage your products and stock levels.</p></div>{activeSection==='inventory' && <button className="button subtle" disabled={!categories} onClick={()=>setManageCategories(true)}>Categories</button>}<button className="button subtle" onClick={() => {void refresh();reloadCategories(n=>n+1)}}>↻ Refresh</button></div>
          <div className="list-toolbar"><label className="search">⌕ <input value={query} onChange={(event) => { const value=event.target.value; setQuery(value); clearTimeout(productTimer.current); productRequest.current?.abort(); productTimer.current=window.setTimeout(()=>void refresh(1,value),250) }} placeholder="Search products or SKU" /></label><label>Sort<select value={`${productSort}:${productDirection}`} onChange={(event) => { const [sort, direction] = event.target.value.split(':'); setProductSort(sort); setProductDirection(direction); void refresh(1, query, sort, direction) }}><option value="name:asc">Name A–Z</option><option value="name:desc">Name Z–A</option><option value="sku:asc">SKU A–Z</option><option value="price:asc">Price low to high</option><option value="price:desc">Price high to low</option><option value="stock:asc">Stock low to high</option><option value="stock:desc">Stock high to low</option></select></label>{isStaff && activeSection === 'inventory' && <label className="inactive-filter"><input type="checkbox" checked={includeInactiveProducts} onChange={(event) => { setIncludeInactiveProducts(event.target.checked); void refresh(1, query, productSort, productDirection, event.target.checked) }} /> Include inactive</label>}<span>{productPageInfo.totalCount} products</span></div>
          <div className="table-wrap"><table><thead><tr><th>PRODUCT</th><th>SKU</th><th>PRICE</th><th>IN STOCK</th><th>STOCK</th><th>CATALOG</th><th>QUICK ACTION</th></tr></thead><tbody>
            {loading ? <tr><td colSpan={7} className="empty">Loading inventory…</td></tr> : visible.length === 0 ? <tr><td colSpan={7} className="empty">No products found. Add your first product to get started.</td></tr> : visible.map((product) => <tr key={product.id}>
              <td><div className="product-cell">{product.photoVersion?<img loading="lazy" className="product-icon" src={photoUrl(product)} alt=""/>:<span className={`product-icon tone-${product.id % 4}`}>{product.name[0]?.toUpperCase()}</span>}<span><b>{product.name}</b><small>{product.categoryName??'Uncategorized'}</small><small>{product.description || 'No description'}</small></span></div></td>
              <td className="sku">{product.sku}</td><td><b>{money.format(product.unitPrice)}</b></td>
              <td><b className={product.isLowStock ? 'low-number' : ''}>{product.stockQuantity}</b><small className="muted block">Reorder at {product.reorderLevel}</small></td>
              <td><span className={`pill ${product.isLowStock ? 'low' : 'good'}`}><i />{product.isLowStock ? 'Low stock' : 'In stock'}</span></td>
              <td><span className={`pill ${product.isActive ? 'good' : 'low'}`}><i />{product.isActive ? 'Active' : 'Inactive'}</span></td>
              <td><div className="actions">{isStaff && <><button onClick={() => void adjustStock(product, -1)} disabled={product.stockQuantity <= 0} aria-label={`Remove one ${product.name}`}>−</button><button onClick={() => void adjustStock(product, 1)} aria-label={`Add one ${product.name}`}>＋</button><button className="manage" onClick={() => { setEditingProduct(product); setShowForm(true); if(activeSection!=='inventory') navigateTo('inventory'); window.scrollTo({top:0,behavior:'smooth'}) }}>Edit</button><button className="manage" onClick={() => void setProductActive(product, !product.isActive)}>{product.isActive ? 'Deactivate' : 'Activate'}</button></>}{(!isStaff || activeSection === 'checkout') && <button className="sell" onClick={() => addToCart(product)} disabled={!product.isActive || product.stockQuantity <= 0}>Add</button>}</div></td>
            </tr>)}
          </tbody></table></div>
          <div className="table-foot">Showing <b>{visible.length}</b> of <b>{productPageInfo.totalCount}</b> items <span>StockPilot inventory</span></div>
          <Pagination info={productPageInfo} onSize={n=>void refresh(1,query,productSort,productDirection,activeSection==='inventory' && includeInactiveProducts,n)} onPage={(page) => void refresh(page)} />
        </section>}

        {activeSection !== 'inventory' && <aside id="checkout" className="panel checkout">
          <div className="panel-header"><div><h2>{isStaff ? 'Current sale' : 'Shopping cart'}</h2><p>{isStaff ? 'Build an in-store sale from the product catalog.' : 'Update quantities before checkout.'}</p></div><span className="cart-count">{cart.reduce((sum, line) => sum + line.quantity, 0)}</span></div>
          {isStaff && lastSale && <div className="last-receipt">
            <div><strong>Last sale · {money.format(lastSale.total)}</strong><small>{lastSale.orderNumber}</small></div>
            <SalesDocument kind="receipt" id={lastSale.id} />
          </div>}
          <div className="cart-lines">{cart.length === 0 ? <div className="cart-empty"><span>🛍</span><b>Your cart is empty</b><small>Add products from the catalog to begin checkout.</small></div> : cart.map((line) => <div className="cart-line" key={line.product.id}><div><b>{line.product.name}</b><small>{money.format(line.product.unitPrice)} each</small></div><div className="cart-quantity"><button type="button" onClick={() => changeQuantity(line.product, line.quantity - 1)} aria-label={`Remove one ${line.product.name}`}>−</button><span>{line.quantity}</span><button type="button" onClick={() => changeQuantity(line.product, line.quantity + 1)} disabled={line.quantity >= limit(line.product)} aria-label={`Add one ${line.product.name}`}>＋</button><strong>{money.format(line.quantity * line.product.unitPrice)}</strong></div></div>)}</div>
          {!isStaff && <CouponBox quote={quote} code={couponCode} change={setCouponCode} apply={applyCoupon} remove={clearCoupon} busy={saving || checking}/>}
          {!isStaff && <ShippingChoice rates={rates} method={delivery} choose={setDelivery} standard={standard}
            refresh={()=>{setRates(undefined);setRatesError('');reloadRates(n=>n+1)}} busy={saving || checking} error={ratesError}/>}
          <div className="total"><span>Total</span><b>{isStaff || rates ? money.format(payable) : '—'}</b></div>
          {isStaff ? <div className="delivery-form"><h3>Walk-in sale</h3><p className="checkout-note">Record this in-store sale and deduct the items from inventory. Payment is not collected.</p><button type="button" className="checkout-button" disabled={saving || cart.length === 0} onClick={() => void recordPosSale()}>{saving ? 'Recording sale…' : 'Record sale'} <span>→</span></button></div> : <form className="delivery-form" onSubmit={checkout}>
            <h3>Delivery details</h3>
            {!profile && !profileError ? <p>Loading delivery details…</p> : <CheckoutAddress profile={profile} />}
            <button className="checkout-button" disabled={!rates || saving || checking || needsCoupon || (!profile && !profileError) || !paymentMode || paymentMode.unavailable || cart.length === 0}>{saving ? 'Placing order…' : !rates ? 'Waiting for shipping rates' : checking ? 'Checking coupon…' : needsCoupon ? 'Apply or clear coupon first' : (paymentMode?.stripeTest ? 'Pay with Stripe (test)' : 'Place order')+' · '+money.format(payable)} <span>→</span></button>
          </form>}
          {!isStaff && <p className="checkout-note">{!paymentMode?'Checking payment mode…':paymentMode.unavailable?'Checkout unavailable. Only Stripe test keys are accepted.':paymentMode.stripeTest?'Stripe test checkout · Use a test card only. No real money moves.':'Demo order · Payment is not collected.'}</p>}
        </aside>}
      </div>
      }
      <footer className="footer"><span>© 2026 StockPilot</span><span>Inventory that moves with your business</span></footer>
    </main>
  </div></HistoryContext.Provider>
}

export default App
