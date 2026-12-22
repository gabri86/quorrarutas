import type { Point, Spot } from './api'

export const pointOf = (spot: Spot | null | undefined): Point | null =>
  spot && spot.lat !== null && spot.lng !== null ? { lat: spot.lat, lng: spot.lng } : null

/** Null if the phone does not know, or permission was denied. */
export const whereAmI = (): Promise<Point | null> => new Promise(resolve => {
  if (!navigator.geolocation) return resolve(null)
  navigator.geolocation.getCurrentPosition(
    p => resolve({ lat: p.coords.latitude, lng: p.coords.longitude }),
    () => resolve(null),
    { enableHighAccuracy: true, timeout: 10_000, maximumAge: 30_000 })
})

export const spotAt = (point: Point, name: string): Spot =>
  ({ name, address: '', placeId: null, ...point, manual: true, precise: true, locatedAt: null })

const target = (spot: Spot) => (pointOf(spot) ? `${spot.lat},${spot.lng}` : spot.address || spot.name)

/** Google Maps opens with one destination and up to three stops before it, the most it takes on a phone. */
export const maxPerLink = 4
export function navigationLink(spots: Spot[]): string {
  const last = spots[spots.length - 1]
  const before = spots.slice(0, -1)
  const query = new URLSearchParams({ api: '1', travelmode: 'driving', destination: target(last) })
  if (last.placeId) query.set('destination_place_id', last.placeId)
  if (before.length) {
    query.set('waypoints', before.map(target).join('|'))
    if (before.every(s => s.placeId)) query.set('waypoint_place_ids', before.map(s => s.placeId).join('|'))
  } else query.set('dir_action', 'navigate')
  return `https://www.google.com/maps/dir/?${query}`
}

const km = new Intl.NumberFormat('es-AR', { maximumFractionDigits: 1 })
export const distance = (meters: number) => (meters < 950 ? `${Math.round(meters / 10) * 10} m` : `${km.format(meters / 1000)} km`)
export const duration = (seconds: number) => {
  const minutes = Math.max(1, Math.round(seconds / 60))
  return minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)} h ${String(minutes % 60).padStart(2, '0')} min`
}
export const date = (iso: string) => new Intl.DateTimeFormat('es-AR', { weekday: 'short', day: 'numeric', month: 'short' }).format(new Date(iso))
