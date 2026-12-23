export type Category = { id:number; name:string; count:number }
export type Listing = { id:number; categoryId?:number|null; categoryName?:string|null; photoVersion?:string|null }
export function photoUrl(p:Listing) {
  return '/api/products/'+p.id+'/photo/'+p.photoVersion
}

export async function readCatalog(form:FormData) {
  const file=form.get('photo')
  let photo:string|null=null
  if(file instanceof File && file.size) {
    if(file.size>5*1024*1024) throw new Error('Choose a photo up to 5 MB.')
    photo=await new Promise<string>((resolve,reject)=>{
      const reader=new FileReader()
      reader.onload=()=>resolve(String(reader.result).split(',')[1])
      reader.onerror=()=>reject(new Error('Could not read this photo.'))
      reader.readAsDataURL(file)
    })
  }
  return {categoryId:Number(form.get('categoryId')) || null,photo,removePhoto:form.has('removePhoto')}
}
