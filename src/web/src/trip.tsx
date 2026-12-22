import { useEffect, useRef, useState } from 'preact/hooks'
import { api, type Session, type Spot, type Stop, type Trip } from './api'
import { distance, duration, maxPerLink, navigationLink, pointOf, whereAmI } from './geo'
import { MapView, type Mark } from './map'
import { SpotOnMap, SpotPicker } from './spots'
import { Icon, Problem, Sheet, useAction } from './ui'

type Open = 'add' | 'start' | 'trip' | { stop: number } | { fix: number } | null

export function TripScreen({ id, session }: { id: number; session: Session }) {
  const [trip, setTrip] = useState<Trip | null>(null)
  const [open, setOpen] = useState<Open>(null)
  const [notice, setNotice] = useState('')
  const { busy, error, run } = useAction()
  const change = (action: () => Promise<Trip>) => run(async () => { setNotice(''); setTrip(await action()) })

  useEffect(() => { change(() => api.trip(id)) }, [id])
  if (!trip) return <main class="page"><a class="round" href="#/" aria-label="Volver"><Icon name="back" /></a><Problem text={error} />{busy && <p class="hint">Abriendo…</p>}</main>

  const pending = trip.stops.filter(s => s.status === 'Pending')
  const started = trip.stops.some(s => s.status !== 'Pending')
  const next = pending[0]
  const near = pointOf(trip.start) ?? pointOf(trip.stops[0]?.spot)
  const numbers = new Map(trip.stops.map((s, i) => [s.id, i + 1]))

  const marks: Mark[] = []
  const start = pointOf(trip.start)
  if (start) marks.push({ ...start, label: 'S', kind: 'start' })
  for (const stop of trip.stops) {
    const point = pointOf(stop.spot)
    if (point && stop.status !== 'Skipped')
      marks.push({ ...point, label: String(numbers.get(stop.id)), kind: stop.status === 'Done' ? 'done' : stop === next && trip.optimizedAt ? 'next' : 'pending' })
  }
  const line = marks.map(({ lat, lng }) => ({ lat, lng }))
  if (trip.returnToStart && start && line.length > 1) line.push(start)

  const optimize = () => run(async () => {
    setNotice('')
    const from = started ? await whereAmI() : null
    const result = await api.optimize(id, from)
    setTrip(result)
    if (result.approximate) return
    if (started && !from) setNotice('No pude obtener tu ubicación: ordené desde la última parada hecha.')
  })

  const openStop = typeof open === 'object' && open && 'stop' in open ? trip.stops.find(s => s.id === open.stop) : undefined
  const fixStop = typeof open === 'object' && open && 'fix' in open ? trip.stops.find(s => s.id === open.fix) : undefined

  return (
    <main class="trip">
      <header class="bar">
        <a class="round" href="#/" aria-label="Volver a recorridos"><Icon name="back" /></a>
        <h1>{trip.name}</h1>
        <button class="round" onClick={() => setOpen('trip')} aria-label="Opciones del recorrido"><Icon name="more" /></button>
      </header>
      <div class="trip-map"><MapView marks={marks} line={trip.optimizedAt ? line : undefined} /></div>
      <section class="trip-list">
        <Totals trip={trip} />
        <Problem text={error} />
        {notice && <p class="notice" role="status">{notice}</p>}
        {trip.approximate && <p class="notice" role="status"><strong>Orden aproximado.</strong> Llegaste al tope gratuito del mes, así que calculé en línea recta y no por las calles.</p>}

        <ol class="road">
          <li class="node start">
            <span class="dot">S</span>
            <button class="node-text" onClick={() => setOpen('start')}>
              <strong>{trip.start?.name ?? 'Elegí desde dónde salís'}</strong>
              <span>{trip.start ? 'Salida' : 'Hace falta para ordenar'}</span>
            </button>
          </li>
          <StopList trip={trip} numbers={numbers} next={trip.optimizedAt || started ? next : undefined} busy={busy}
            onOpen={stop => setOpen({ stop })} onOrder={ids => change(() => api.reorder(id, ids))} />
          {trip.returnToStart && trip.start && trip.stops.length > 0 && (
            <li class="node start">
              {trip.returnMeters !== null && <span class="leg">{distance(trip.returnMeters)}</span>}
              <span class="dot">S</span><span class="node-text"><strong>{trip.start.name}</strong><span>Vuelta</span></span>
            </li>
          )}
        </ol>

        {trip.stops.length < session.maxStops
          ? <button class="secondary" onClick={() => setOpen('add')}><Icon name="plus" /> Agregar paradas</button>
          : <p class="hint">Llegaste al máximo de {session.maxStops} paradas.</p>}

        {pending.length > 0 && (
          <div class="settings">
            <fieldset class="segmented"><legend>Buscar el recorrido con</legend>
              {([['Distance', 'Menos distancia'], ['Time', 'Menos tiempo']] as const).map(([value, label]) => (
                <label><input type="radio" name="by" checked={trip.optimizeBy === value} disabled={busy}
                  onChange={() => change(() => api.saveTrip({ ...trip, optimizeBy: value }))} /><span>{label}</span></label>
              ))}
            </fieldset>
            <label class="switch"><span>Volver al punto de salida</span>
              <input type="checkbox" role="switch" checked={trip.returnToStart} disabled={busy}
                onChange={e => { const returnToStart = e.currentTarget.checked; change(() => api.saveTrip({ ...trip, returnToStart })) }} /></label>
          </div>
        )}
      </section>

      {next && (
        <footer class="action">
          {(trip.optimizedAt || started) && (
            <div class="next">
              <p><span>Próxima parada</span><strong>{next.spot.name}</strong></p>
              <a class="primary go" href={navigationLink([next.spot])} target="_blank" rel="noreferrer"><Icon name="navigate" /> Navegar</a>
              <button class="secondary" disabled={busy} onClick={() => change(() => api.saveStop(id, next.id, { status: 'Done' }))}><Icon name="check" /> Hecha</button>
              <button class="secondary" disabled={busy} onClick={() => change(() => api.saveStop(id, next.id, { status: 'Skipped' }))}>Saltear</button>
            </div>
          )}
          {!trip.optimizedAt && (
            <button class={started ? 'secondary' : 'primary'} disabled={busy || (!trip.start && !started)} onClick={optimize}>
              {busy ? 'Un momento…' : started ? 'Reordenar lo que falta' : 'Ordenar paradas'}
            </button>
          )}
        </footer>
      )}
      {!next && trip.stops.length > 0 && <footer class="action finished"><strong>Recorrido terminado</strong>
        <button class="secondary" onClick={() => run(async () => { location.hash = `#/recorrido/${(await api.duplicate(id)).id}` })}>Repetirlo</button></footer>}

      {open === 'add' && <SpotPicker title="Agregar paradas" many near={near} onClose={() => setOpen(null)}
        onPick={async spots => setTrip(await api.addStops(id, spots))} />}
      {open === 'start' && <SpotPicker title="Punto de salida" near={near} onClose={() => setOpen(null)}
        onPick={async ([start]) => { setTrip(await api.saveTrip({ ...trip, start })); setOpen(null) }} />}
      {open === 'trip' && <TripOptions trip={trip} pending={pending} onClose={() => setOpen(null)} onTrip={setTrip} onOptimize={() => { setOpen(null); optimize() }} />}
      {openStop && <StopOptions trip={trip} stop={openStop} onTrip={setTrip} onClose={() => setOpen(null)} onFix={() => setOpen({ fix: openStop.id })} />}
      {fixStop && <SpotOnMap spot={fixStop.spot} near={near} onClose={() => setOpen(null)}
        onSave={async spot => setTrip(await api.saveStop(id, fixStop.id, { spot }))} />}
    </main>
  )
}

function Totals({ trip }: { trip: Trip }) {
  const pending = trip.stops.filter(s => s.status === 'Pending')
  const done = trip.stops.length - pending.length
  if (!trip.stops.length) return <p class="hint">Agregá las paradas en cualquier orden. Después las ordeno para que manejes lo menos posible.</p>
  if (!trip.optimizedAt || !pending.length)
    return <p class="totals"><strong>{trip.stops.length === 1 ? '1 parada' : `${trip.stops.length} paradas`}</strong>{done > 0 ? <span>{done} ya resueltas</span> : <span>sin ordenar</span>}</p>
  const sum = (of: 'legMeters' | 'legSeconds', back: number | null) => pending.reduce((total, s) => total + (s[of] ?? 0), back ?? 0)
  return <p class="totals">
    <strong>{distance(sum('legMeters', trip.returnMeters))}</strong>
    <span>{duration(sum('legSeconds', trip.returnSeconds))} al volante{done > 0 ? ', lo que falta' : ''}</span>
  </p>
}

interface ListProps { trip: Trip; numbers: Map<number, number>; next?: Stop; busy: boolean; onOpen: (id: number) => void; onOrder: (ids: number[]) => void }

function StopList({ trip, numbers, next, busy, onOpen, onOrder }: ListProps) {
  const [dragged, setDragged] = useState<{ id: number; order: number[] } | null>(null)
  const rows = useRef(new Map<number, HTMLLIElement>())
  const pending = trip.stops.filter(s => s.status === 'Pending')
  const byId = new Map(trip.stops.map(s => [s.id, s]))
  const shown = [...trip.stops.filter(s => s.status !== 'Pending'), ...(dragged ? dragged.order.map(id => byId.get(id)!) : pending)]
  const ids = pending.map(s => s.id)

  const shift = (id: number, by: number) => {
    const from = ids.indexOf(id), to = from + by
    if (busy || to < 0 || to >= ids.length) return
    onOrder(ids.with(from, ids[to]).with(to, id))
  }
  const drag = (y: number) => setDragged(current => {
    if (!current) return current
    const others = current.order.filter(id => id !== current.id)
    const at = others.findIndex(id => { const box = rows.current.get(id)!.getBoundingClientRect(); return y < box.top + box.height / 2 })
    return { id: current.id, order: others.toSpliced(at < 0 ? others.length : at, 0, current.id) }
  })
  const drop = () => {
    if (dragged && dragged.order.join() !== ids.join()) onOrder(dragged.order)
    setDragged(null)
  }

  return <>{shown.map(stop => (
    <li key={stop.id} ref={el => { if (el) rows.current.set(stop.id, el); else rows.current.delete(stop.id) }}
      class={['node', stop.status.toLowerCase(), stop.id === next?.id && 'next-stop', stop.id === dragged?.id && 'dragged'].filter(Boolean).join(' ')}>
      {!dragged && stop.status === 'Pending' && stop.legMeters !== null && <span class="leg">{distance(stop.legMeters)}</span>}
      <span class="dot">{stop.status === 'Done' ? <Icon name="check" /> : numbers.get(stop.id)}</span>
      <button class="node-text" onClick={() => onOpen(stop.id)}>
        <strong>{stop.spot.name}</strong>
        <span>{stop.status === 'Skipped' ? 'Salteada' : stop.status === 'Done' ? 'Hecha' : stop.spot.address}</span>
        {stop.status === 'Pending' && !stop.spot.precise && <em>Ubicación aproximada: revisala en el mapa</em>}
        {stop.pin !== 'None' && <em class="fixed">{stop.pin === 'First' ? 'Va primera' : 'Va última'}</em>}
      </button>
      {stop.status === 'Pending' && pending.length > 1 && (
        <button class="grip" aria-label={`Mover ${stop.spot.name}. Usá las flechas arriba y abajo.`} disabled={busy}
          onKeyDown={e => { if (e.key === 'ArrowUp' || e.key === 'ArrowDown') { e.preventDefault(); shift(stop.id, e.key === 'ArrowUp' ? -1 : 1) } }}
          onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); setDragged({ id: stop.id, order: ids }) }}
          onPointerMove={e => dragged && drag(e.clientY)} onPointerUp={drop} onPointerCancel={() => setDragged(null)}><Icon name="grip" /></button>
      )}
    </li>
  ))}</>
}

function StopOptions({ trip, stop, onTrip, onClose, onFix }: { trip: Trip; stop: Stop; onTrip: (t: Trip) => void; onClose: () => void; onFix: () => void }) {
  const [name, setName] = useState(stop.spot.name)
  const [saved, setSaved] = useState(false)
  const { busy, error, run } = useAction()
  const act = (action: () => Promise<Trip>) => run(async () => { onTrip(await action()); onClose() })
  const save = (change: Parameters<typeof api.saveStop>[2]) => act(() => api.saveStop(trip.id, stop.id, change))
  const spot: Spot = { ...stop.spot, name: name.trim() || stop.spot.name }
  return (
    <Sheet title={stop.spot.name} onClose={onClose}>
      {stop.spot.address && <p class="hint">{stop.spot.address}</p>}
      <Problem text={error} />
      <form class="inline" onSubmit={e => { e.preventDefault(); save({ spot }) }}>
        <input class="field" aria-label="Nombre de la parada" value={name} maxLength={200} onInput={e => setName(e.currentTarget.value)} />
        <button class="secondary" disabled={busy || spot.name === stop.spot.name}>Renombrar</button>
      </form>
      <div class="menu">
        {stop.status === 'Pending' ? <>
          <a href={navigationLink([stop.spot])} target="_blank" rel="noreferrer">Navegar hasta acá</a>
          <button disabled={busy} onClick={onFix}>Corregir en el mapa</button>
          <button disabled={busy} onClick={() => save({ pin: stop.pin === 'First' ? 'None' : 'First' })}>{stop.pin === 'First' ? 'Dejar de fijarla primera' : 'Que sea la primera'}</button>
          <button disabled={busy} onClick={() => save({ pin: stop.pin === 'Last' ? 'None' : 'Last' })}>{stop.pin === 'Last' ? 'Dejar de fijarla última' : 'Que sea la última'}</button>
          <button disabled={busy} onClick={() => save({ status: 'Done' })}>Marcar como hecha</button>
        </> : <button disabled={busy} onClick={() => save({ status: 'Pending' })}>Volver a ponerla pendiente</button>}
        <button disabled={busy || saved} onClick={() => run(async () => { await api.addPlace(spot, false); setSaved(true) })}>{saved ? 'Guardada en lugares' : 'Guardar en mis lugares'}</button>
        <button class="danger" disabled={busy} onClick={() => act(() => api.deleteStop(trip.id, stop.id))}>Quitar del recorrido</button>
      </div>
    </Sheet>
  )
}

function TripOptions({ trip, pending, onClose, onTrip, onOptimize }: { trip: Trip; pending: Stop[]; onClose: () => void; onTrip: (t: Trip) => void; onOptimize: () => void }) {
  const [name, setName] = useState(trip.name)
  const [sure, setSure] = useState(false)
  const { busy, error, run } = useAction()
  const group = pending.slice(0, maxPerLink)
  return (
    <Sheet title="Opciones del recorrido" onClose={onClose}>
      <Problem text={error} />
      <form class="inline" onSubmit={e => { e.preventDefault(); run(async () => { onTrip(await api.saveTrip({ ...trip, name })); onClose() }) }}>
        <input class="field" aria-label="Nombre del recorrido" value={name} maxLength={100} onInput={e => setName(e.currentTarget.value)} />
        <button class="secondary" disabled={busy || !name.trim() || name === trip.name}>Renombrar</button>
      </form>
      <div class="menu">
        {pending.length > 0 && <button disabled={busy} onClick={onOptimize}>{trip.optimizedAt ? 'Volver a ordenar lo que falta' : 'Ordenar lo que falta'}</button>}
        {group.length > 1 && <a href={navigationLink(group.map(s => s.spot))} target="_blank" rel="noreferrer">Abrir las próximas {group.length} en Google Maps</a>}
        <button disabled={busy} onClick={() => run(async () => { location.hash = `#/recorrido/${(await api.duplicate(trip.id)).id}`; onClose() })}>Duplicar recorrido</button>
        {sure
          ? <button class="danger" disabled={busy} onClick={() => run(async () => { await api.deleteTrip(trip.id); location.hash = '#/' })}>Tocá de nuevo para borrarlo del todo</button>
          : <button class="danger" onClick={() => setSure(true)}>Borrar recorrido</button>}
      </div>
    </Sheet>
  )
}
