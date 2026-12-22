export interface Spot {
  name: string
  address: string
  placeId: string | null
  lat: number | null
  lng: number | null
  manual: boolean
  precise: boolean
  locatedAt: string | null
}
export type Status = 'Pending' | 'Done' | 'Skipped'
export type Pin = 'None' | 'First' | 'Last'
export interface Stop { id: number; spot: Spot; status: Status; pin: Pin; legMeters: number | null; legSeconds: number | null }
export interface Trip {
  id: number
  name: string
  createdAt: string
  start: Spot | null
  returnToStart: boolean
  optimizeBy: 'Distance' | 'Time'
  optimizedAt: string | null
  approximate: boolean
  returnMeters: number | null
  returnSeconds: number | null
  stops: Stop[]
}
export interface TripSummary { id: number; name: string; createdAt: string; total: number; pending: number }
export interface Place { id: number; spot: Spot; isHome: boolean }
export interface Suggestion { placeId: string; name: string; detail: string }
export interface GeocodeResult { line: string; spot: Spot | null; error: string | null }
export interface Usage { service: string; label: string; count: number; limit: number }
export interface Point { lat: number; lng: number }
export interface Session { maxStops: number; simulated: boolean }

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

let onSignedOut = () => {}
export const whenSignedOut = (action: () => void) => { onSignedOut = action }

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError('No hay conexión con el servidor.', 0)
  }
  if (response.status === 401) onSignedOut()
  const text = await response.text()
  let data: unknown
  try { data = text ? JSON.parse(text) : undefined } catch { data = undefined }
  if (!response.ok) {
    const fallback = response.status === 429 ? 'Demasiados intentos. Esperá unos minutos.' : 'Algo falló. Probá de nuevo.'
    throw new ApiError((data as { error?: string } | undefined)?.error ?? fallback, response.status)
  }
  return data as T
}

export const api = {
  session: () => call<Session>('GET', '/session'),
  login: (password: string) => call<void>('POST', '/login', { password }),
  logout: () => call<void>('POST', '/logout'),
  mapKey: () => call<{ key: string | null; reason: string | null }>('POST', '/map'),
  search: (text: string, session: string, near: Point | null) => call<Suggestion[]>('POST', '/search', { text, session, ...near }),
  resolve: (placeId: string, session: string, name: string) => call<Spot>('POST', '/resolve', { placeId, session, name }),
  geocode: (lines: string[], near: Point | null) => call<GeocodeResult[]>('POST', '/geocode', { lines, ...near }),
  usage: () => call<Usage[]>('GET', '/usage'),
  trips: () => call<TripSummary[]>('GET', '/trips'),
  newTrip: (name: string) => call<Trip>('POST', '/trips', { name }),
  trip: (id: number) => call<Trip>('GET', `/trips/${id}`),
  saveTrip: ({ id, name, start, returnToStart, optimizeBy }: Trip) => call<Trip>('PUT', `/trips/${id}`, { name, start, returnToStart, optimizeBy }),
  deleteTrip: (id: number) => call<void>('DELETE', `/trips/${id}`),
  duplicate: (id: number) => call<Trip>('POST', `/trips/${id}/duplicate`),
  addStops: (id: number, spots: Spot[]) => call<Trip>('POST', `/trips/${id}/stops`, spots),
  saveStop: (id: number, stop: number, change: { spot?: Spot; status?: Status; pin?: Pin }) => call<Trip>('PUT', `/trips/${id}/stops/${stop}`, change),
  deleteStop: (id: number, stop: number) => call<Trip>('DELETE', `/trips/${id}/stops/${stop}`),
  reorder: (id: number, stops: number[]) => call<Trip>('PUT', `/trips/${id}/order`, stops),
  optimize: (id: number, from: Point | null) => call<Trip>('POST', `/trips/${id}/optimize`, from ?? {}),
  places: () => call<Place[]>('GET', '/places'),
  addPlace: (spot: Spot, isHome: boolean) => call<Place>('POST', '/places', { spot, isHome }),
  savePlace: (id: number, spot: Spot, isHome: boolean) => call<Place>('PUT', `/places/${id}`, { spot, isHome }),
  deletePlace: (id: number) => call<void>('DELETE', `/places/${id}`),
}
