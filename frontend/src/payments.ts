import {api} from './api'

export type PaymentDetails = {id:number;paymentStatus?:string|null;paidUtc?:string|null;refunds?:{amount:number;state:string;createdUtc:string}[]}
export type PaymentMode = {stripeTest:boolean;unavailable:boolean}

export async function paymentAction(id:number,action:'refresh'|'checkout'|'cancel',signal?:AbortSignal){
  const result=await api<{url?:string;orderNumber:string;paymentStatus:string}>('/payments/'+id+'/'+action,{method:'POST',signal})
  if(action==='checkout' && result.url){
    const url=new URL(result.url)
    if(url.origin!=='https://checkout.stripe.com') throw new Error('Unexpected checkout address.')
    window.location.assign(url.href)
  }
  return result
}
