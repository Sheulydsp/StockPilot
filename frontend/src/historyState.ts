import { createContext, type Dispatch, type SetStateAction } from 'react'
export const defaults = { page:1, pageSize:10, search:'', status:'', sort:'date:desc', from:'', to:'' }
type Filters = typeof defaults
export type Lists = Record<string,Filters>
export const HistoryContext = createContext<{lists:Lists;setLists:Dispatch<SetStateAction<Lists>>} | null>(null)
