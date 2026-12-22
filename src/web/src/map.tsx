import { useEffect, useRef, useState } from 'preact/hooks'
import { api, type Point } from './api'

export interface Mark extends Point { label: string; kind: 'start' | 'pending' | 'next' | 'done' }

// Google charges for every map created, so there is a single one that moves from screen to screen.
let creating: Promise<google.maps.Map> | null = null
const holder = document.createElement('div')
holder.className = 'map-holder'

// The view opened last has the map; when it closes, the one behind gets it back.
const views: ((active: boolean) => void)[] = []
const handOver = () => views.forEach((setActive, i) => setActive(i === views.length - 1))

let onAuthFailure = () => {}
;(window as unknown as { gm_authFailure: () => void }).gm_authFailure = () => onAuthFailure()

function loadScript(key: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const ready = '__rutasMapReady'
    ;(window as unknown as Record<string, () => void>)[ready] = resolve
    const script = document.createElement('script')
    script.src = `https://maps.googleapis.com/maps/api/js?${new URLSearchParams({ key, callback: ready, language: 'es', loading: 'async' })}`
    script.onerror = () => { script.remove(); reject(new Error('No se pudo cargar el mapa.')) }
    document.head.append(script)
  })
}

function getMap(): Promise<google.maps.Map> {
  creating ??= (async () => {
    const { key, reason } = await api.mapKey()
    if (!key) throw new Error(reason ?? 'El mapa no está disponible.')
    if (!window.google?.maps) await loadScript(key)
    return new google.maps.Map(holder, {
      center: { lat: -34.6177, lng: -68.3301 }, zoom: 13, disableDefaultUI: true, zoomControl: true,
      gestureHandling: 'greedy', clickableIcons: false,
    })
  })().catch(error => { creating = null; throw error })
  return creating
}

const colors = {
  start: { fill: '#10241c', text: '#fff' },
  pending: { fill: '#00613c', text: '#fff' },
  next: { fill: '#ffc800', text: '#10241c' },
  done: { fill: '#8b9a93', text: '#fff' },
}

interface Props {
  marks: Mark[]
  line?: Point[]
  /** Lets the user move the only mark, by dragging it or tapping the map. */
  onMove?: (point: Point) => void
}

export function MapView({ marks, line, onMove }: Props) {
  const frame = useRef<HTMLDivElement>(null)
  const [map, setMap] = useState<google.maps.Map | null>(null)
  const [active, setActive] = useState(false)
  const [problem, setProblem] = useState('')
  const move = useRef(onMove)
  move.current = onMove
  const movable = !!onMove
  const fitted = useRef('')

  useEffect(() => {
    let alive = true
    onAuthFailure = () => setProblem('Google rechazó la clave del mapa. Revisá que permita este dominio.')
    getMap().then(ready => alive && setMap(ready), (error: Error) => alive && setProblem(error.message))
    views.push(setActive)
    handOver()
    return () => {
      alive = false
      views.splice(views.indexOf(setActive), 1)
      handOver()
    }
  }, [])

  useEffect(() => {
    if (!map || !active) return
    frame.current?.append(holder)
    fitted.current = ''
  }, [map, active])

  const shape = JSON.stringify([marks, line])
  useEffect(() => {
    if (!map || !active) return
    const drawn: { setMap(map: google.maps.Map | null): void }[] = marks.map(mark => {
      const marker = new google.maps.Marker({
        map, position: mark, draggable: movable, zIndex: mark.kind === 'next' ? 10 : mark.kind === 'done' ? 1 : 5,
        label: { text: mark.label, color: colors[mark.kind].text, fontWeight: '700', fontSize: '13px' },
        icon: { path: google.maps.SymbolPath.CIRCLE, scale: 13, fillColor: colors[mark.kind].fill, fillOpacity: 1, strokeColor: '#fff', strokeWeight: 2 },
      })
      marker.addListener('dragend', (event: google.maps.MapMouseEvent) => event.latLng && move.current?.(event.latLng.toJSON()))
      return marker
    })
    if (line && line.length > 1)
      drawn.push(new google.maps.Polyline({ map, path: line, strokeColor: '#00613c', strokeOpacity: 0.55, strokeWeight: 3, clickable: false }))
    return () => drawn.forEach(item => item.setMap(null))
  }, [map, active, shape, movable])

  useEffect(() => {
    if (!map || !active || !movable) return
    const listener = map.addListener('click', (event: google.maps.MapMouseEvent) => event.latLng && move.current?.(event.latLng.toJSON()))
    return () => listener.remove()
  }, [map, active, movable])

  // Refits only when the points change, not when one is marked as done; and never while placing one by hand.
  const points = marks.map(m => `${m.lat},${m.lng}`).sort().join(';')
  useEffect(() => {
    if (!map || !active || !points || fitted.current === points || (movable && fitted.current)) return
    fitted.current = points
    if (marks.length === 1) { map.setCenter(marks[0]); map.setZoom(movable ? 17 : 15); return }
    const bounds = new google.maps.LatLngBounds()
    marks.forEach(m => bounds.extend(m))
    map.fitBounds(bounds, 36)
  }, [map, active, points, movable])

  return <div class="map" ref={frame}>{problem && <p class="map-problem">{problem}</p>}</div>
}
