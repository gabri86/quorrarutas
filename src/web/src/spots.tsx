import { useEffect, useRef, useState } from 'preact/hooks'
import { api, type GeocodeResult, type Place, type Point, type Spot, type Suggestion } from './api'
import { pointOf, spotAt, whereAmI } from './geo'
import { MapView } from './map'
import { Icon, Problem, Sheet, useAction } from './ui'

// randomUUID does not exist when the page is opened without HTTPS, by the server's address.
const newToken = () => Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2, '0')).join('')

interface PickerProps {
  title: string
  near: Point | null
  onPick: (spots: Spot[]) => Promise<void>
  onClose: () => void
  /** Many stops can be added one after another, or pasted as a list. */
  many?: boolean
  /** Offers the saved places. */
  saved?: boolean
}

export function SpotPicker({ title, near, onPick, onClose, many, saved = true }: PickerProps) {
  const [text, setText] = useState('')
  const [found, setFound] = useState<Suggestion[] | null>(null)
  const [places, setPlaces] = useState<Place[]>([])
  const [pasting, setPasting] = useState(false)
  const [added, setAdded] = useState<string[]>([])
  const { busy, error, run, setError } = useAction()
  // Google bills a search and its choice together when they share this token.
  const session = useRef(newToken())
  const input = useRef<HTMLInputElement>(null)

  useEffect(() => { if (saved) api.places().then(setPlaces, () => {}) }, [saved])
  useEffect(() => { if (!pasting) input.current?.focus() }, [pasting])

  const query = text.trim()
  useEffect(() => {
    setFound(null)
    if (query.length < 3) return
    let current = true
    const wait = setTimeout(() => api.search(query, session.current, near).then(
      result => { if (current) { setFound(result); setError('') } },
      e => { if (current) setError(e.message) }), 350)
    return () => { current = false; clearTimeout(wait) }
  }, [query])

  const pick = (get: () => Promise<Spot>) => run(async () => {
    const spot = await get()
    await onPick([spot])
    session.current = newToken()
    setText('')
    if (many) { setAdded(list => [...list, spot.name]); input.current?.focus() }
  })

  if (pasting) return <PasteList near={near} onPick={onPick} onClose={onClose} onBack={() => setPasting(false)} />

  const wanted = query.toLocaleLowerCase()
  const matching = places.filter(p => p.spot.name.toLocaleLowerCase().includes(wanted))
  return (
    <Sheet title={title} onClose={onClose}>
      <input ref={input} class="field" type="search" placeholder="Dirección o lugar" aria-label="Dirección o lugar" autocomplete="off"
        value={text} onInput={e => setText(e.currentTarget.value)} />
      <Problem text={error} />
      {added.length > 0 && <p class="added" role="status"><Icon name="check" /> {added.length === 1 ? `Agregada: ${added[0]}` : `${added.length} agregadas. La última: ${added[added.length - 1]}`}</p>}
      <ul class="options" aria-busy={busy}>
        {matching.map(place => (
          <li key={place.id}><button disabled={busy} onClick={() => pick(async () => place.spot)}>
            <strong>{place.spot.name}</strong><span>{place.isHome ? 'Tu casa' : place.spot.address || 'Lugar guardado'}</span>
          </button></li>
        ))}
        {!query && <li><button disabled={busy} onClick={() => pick(async () => {
          const point = await whereAmI()
          if (!point) throw new Error('No pude obtener tu ubicación. Revisá el permiso del navegador.')
          return spotAt(point, 'Donde estoy')
        })}><strong>Donde estoy ahora</strong><span>Usa la ubicación del teléfono</span></button></li>}
        {found?.map(s => (
          <li key={s.placeId}><button disabled={busy} onClick={() => pick(() => api.resolve(s.placeId, session.current, s.name))}>
            <strong>{s.name}</strong><span>{s.detail}</span>
          </button></li>
        ))}
      </ul>
      {found && found.length === 0 && <p class="hint">No encontré nada con ese texto. Probá agregando la ciudad.</p>}
      {found && found.length > 0 && <p class="attribution" translate={false}>Google Maps</p>}
      {many && <button class="plain" onClick={() => setPasting(true)}>Pegar una lista de direcciones</button>}
    </Sheet>
  )
}

function PasteList({ near, onPick, onClose, onBack }: { near: Point | null; onPick: PickerProps['onPick']; onClose: () => void; onBack: () => void }) {
  const [text, setText] = useState('')
  const [missing, setMissing] = useState<GeocodeResult[]>([])
  const { busy, error, run } = useAction()
  const lines = text.split('\n').map(l => l.trim()).filter(Boolean)
  const add = () => run(async () => {
    const results = await api.geocode(lines, near)
    const spots = results.flatMap(r => (r.spot ? [r.spot] : []))
    if (spots.length) await onPick(spots)
    const failed = results.filter(r => !r.spot)
    // What was not found stays in the box, ready to be corrected.
    setMissing(failed)
    setText(failed.map(r => r.line).join('\n'))
    if (!failed.length) onClose()
  })
  return (
    <Sheet title="Pegar una lista" onClose={onClose}>
      <label class="hint" for="list">Una dirección por renglón. También sirven nombres de lugares guardados y coordenadas.</label>
      <textarea id="list" class="field" rows={8} value={text} onInput={e => setText(e.currentTarget.value)} placeholder={'Av. Mitre 450\nLavalle 130'} />
      <Problem text={error} />
      {missing.length > 0 && <div class="problem" role="alert">Faltó agregar:<ul>{missing.map(m => <li>{m.line}: {m.error}</li>)}</ul></div>}
      <button class="primary" disabled={busy || !lines.length} onClick={add}>
        {busy ? 'Buscando…' : lines.length > 1 ? `Agregar ${lines.length} direcciones` : 'Agregar'}
      </button>
      <button class="plain" onClick={onBack}>Buscar de a una</button>
    </Sheet>
  )
}

export function SpotOnMap({ spot, near, onSave, onClose }: { spot: Spot; near: Point | null; onSave: (spot: Spot) => Promise<void>; onClose: () => void }) {
  const [point, setPoint] = useState(pointOf(spot) ?? near ?? { lat: -34.6177, lng: -68.3301 })
  const { busy, error, run } = useAction()
  return (
    <Sheet title="Corregir ubicación" onClose={onClose}>
      <p class="hint">Tocá el lugar exacto de <strong>{spot.name}</strong>, o arrastrá la marca.</p>
      <div class="map-tall"><MapView marks={[{ ...point, label: '•', kind: 'next' }]} onMove={setPoint} /></div>
      <Problem text={error} />
      <button class="primary" disabled={busy} onClick={() => run(async () => {
        await onSave({ ...spot, ...point, placeId: null, manual: true, precise: true, locatedAt: null })
        onClose()
      })}>Guardar ubicación</button>
    </Sheet>
  )
}
