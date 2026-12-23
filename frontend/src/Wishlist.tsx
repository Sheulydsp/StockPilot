import type { useWishlist } from './useWishlist'
import type { ShopItem } from './CustomerHome'

export function Heart({item,wishes}:{item:ShopItem;wishes:ReturnType<typeof useWishlist>}) {
  const saved = !!wishes.items?.some(p=>p.id===item.id)
  const label = (saved?'Remove from wishlist':'Save to wishlist')+' · '+item.name
  return <button className="wish-heart" title={label} aria-label={label} aria-pressed={saved}
    disabled={wishes.busy || !wishes.items} onClick={()=>wishes.change(item,saved)}>
    <svg width="21" height="21" viewBox="0 0 24 24" aria-hidden="true" fill={saved?'currentColor':'none'} stroke="currentColor" strokeWidth="1.8" strokeLinejoin="round">
      <path d="M12 21 3.5 12.5C-2 6.5 6 0 12 6.3 18 0 26 6.5 20.5 12.5Z"/>
    </svg>
  </button>
}

export function CartIcon() {
  return <svg width="21" height="21" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
    <path d="M2 3h3l3 13h11l3-10H6M9 10h9"/><circle cx="9" cy="20" r="1.2"/><circle cx="18" cy="20" r="1.2"/>
  </svg>
}

export function CartButton({cart,count}:{cart:()=>void;count:number}) {
  return <button className="button primary cart-link" aria-label={'View cart ('+count+')'} title="View cart" onClick={cart}>
    <CartIcon/><span>{count}</span>
  </button>
}
