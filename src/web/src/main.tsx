import '@fontsource-variable/overpass'
import './style.css'
import { render } from 'preact'
import { useEffect, useState } from 'preact/hooks'
import { api, ApiError, whenSignedOut, type Place, type Session, type TripSummary, type Usage } from './api'
import { date, pointOf } from './geo'
import { SpotOnMap, SpotPicker } from './spots'
import { TripScreen } from './trip'
import { Icon, Problem, Sheet, useAction } from './ui'

function App() {
  const [session, setSession] = useState<Session | null | 'out'>(null)
  const [hash, setHash] = useState(location.hash)
  const [problem, setProblem] = useState('')
  const enter = () => api.session().then(s => { setSession(s); setProblem('') }, e => { if (!(e instanceof ApiError && e.status === 401)) setProblem(e.message) })
  useEffect(() => {
    whenSignedOut(() => setSession('out'))
    enter()
    const changed = () => setHash(location.hash)
    addEventListener('hashchange', changed)
    return () => removeEventListener('hashchange', changed)
  }, [])

  if (session === 'out') return <Login onEnter={enter} />
  if (!session) return problem ? <main class="page"><Problem text={problem} /><button class="secondary" onClick={enter}>Reintentar</button></main> : null
  const trip = /^#\/recorrido\/(\d+)$/.exec(hash)
  if (trip) return <TripScreen key={trip[1]} id={Number(trip[1])} session={session} />
  return <>
    {session.simulated && <p class="simulated">Modo de prueba: direcciones y distancias inventadas</p>}
    {hash === '#/lugares' ? <Places /> : hash === '#/consumo' ? <UsageScreen /> : <Trips />}
    <nav class="tabs">
      {[['#/', 'Recorridos'], ['#/lugares', 'Lugares'], ['#/consumo', 'Consumo']].map(([to, label]) =>
        <a href={to} aria-current={(hash || '#/') === to ? 'page' : undefined}>{label}</a>)}
    </nav>
  </>
}

function Login({ onEnter }: { onEnter: () => Promise<void> }) {
  const [password, setPassword] = useState('')
  const { busy, error, run } = useAction()
  return (
    <main class="login">
      <img src="/icon.svg" alt="" width="72" height="72" />
      <h1>Rutas</h1>
      <form onSubmit={e => { e.preventDefault(); run(async () => { await api.login(password); await onEnter() }) }}>
        <input type="text" name="username" value="rutas" autocomplete="username" hidden readOnly />
        <label for="password">Contraseña</label>
        <input id="password" class="field" type="password" autocomplete="current-password" value={password} onInput={e => setPassword(e.currentTarget.value)} />
        <Problem text={error} />
        <button class="primary" disabled={busy || !password}>Entrar</button>
      </form>
    </main>
  )
}

function Trips() {
  const [trips, setTrips] = useState<TripSummary[] | null>(null)
  const { busy, error, run } = useAction()
  useEffect(() => { run(async () => setTrips(await api.trips())) }, [])
  const create = () => run(async () => {
    const today = new Intl.DateTimeFormat('es-AR', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date())
    location.hash = `#/recorrido/${(await api.newTrip(today[0].toUpperCase() + today.slice(1))).id}`
  })
  return (
    <main class="page">
      <h1>Recorridos</h1>
      <button class="primary" disabled={busy} onClick={create}><Icon name="plus" /> Nuevo recorrido</button>
      <Problem text={error} />
      {trips?.length === 0 && <p class="hint">Todavía no hay ninguno. Antes de empezar te conviene guardar tu casa en <a href="#/lugares">Lugares</a>: va a ser el punto de salida de cada recorrido.</p>}
      <ul class="cards">{trips?.map(t => (
        <li key={t.id}><a href={`#/recorrido/${t.id}`}>
          <strong>{t.name}</strong>
          <span>{date(t.createdAt)} · {t.total === 0 ? 'sin paradas' : t.pending === 0 ? `terminado, ${t.total} paradas` : t.pending === t.total ? `${t.total} paradas` : `faltan ${t.pending} de ${t.total}`}</span>
        </a></li>
      ))}</ul>
    </main>
  )
}

function Places() {
  const [places, setPlaces] = useState<Place[] | null>(null)
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<Place | null>(null)
  const [fixing, setFixing] = useState<Place | null>(null)
  const { error, run } = useAction()
  const load = async () => setPlaces(await api.places())
  useEffect(() => { run(load) }, [])
  const home = places?.find(p => p.isHome)
  const near = pointOf(home?.spot)
  return (
    <main class="page">
      <h1>Lugares</h1>
      <button class="primary" onClick={() => setAdding(true)}><Icon name="plus" /> Guardar un lugar</button>
      <Problem text={error} />
      {places && !home && <p class="hint">{places.length ? 'Tocá tu casa y marcala como punto de salida.' : 'Empezá por tu casa: el primer lugar que guardes va a ser el punto de salida de cada recorrido nuevo.'}</p>}
      <ul class="cards">{places?.map(p => (
        <li key={p.id}><button onClick={() => setEditing(p)}>
          <strong>{p.isHome && <Icon name="home" />}{p.spot.name}</strong><span>{p.spot.address || 'Ubicación marcada en el mapa'}</span>
        </button></li>
      ))}</ul>
      {adding && <SpotPicker title="Guardar un lugar" saved={false} near={near} onClose={() => setAdding(false)}
        onPick={async ([spot]) => { const place = await api.addPlace(spot, places?.length === 0); setAdding(false); setEditing(place); await load() }} />}
      {editing && <PlaceOptions place={editing} onClose={() => setEditing(null)} onChange={load} onFix={() => { setFixing(editing); setEditing(null) }} />}
      {fixing && <SpotOnMap spot={fixing.spot} near={near} onClose={() => setFixing(null)}
        onSave={async spot => { await api.savePlace(fixing.id, spot, fixing.isHome); await load() }} />}
    </main>
  )
}

function PlaceOptions({ place, onClose, onChange, onFix }: { place: Place; onClose: () => void; onChange: () => Promise<void>; onFix: () => void }) {
  const [name, setName] = useState(place.spot.name)
  const [isHome, setHome] = useState(place.isHome)
  const { busy, error, run } = useAction()
  const act = (action: () => Promise<unknown>) => run(async () => { await action(); await onChange(); onClose() })
  return (
    <Sheet title="Editar lugar" onClose={onClose}>
      {place.spot.address && <p class="hint">{place.spot.address}</p>}
      <form onSubmit={e => { e.preventDefault(); act(() => api.savePlace(place.id, { ...place.spot, name }, isHome)) }}>
        <label for="place-name">Nombre</label>
        <input id="place-name" class="field" value={name} maxLength={200} placeholder="Casa, Ferretería…" onInput={e => setName(e.currentTarget.value)} />
        <label class="switch"><span>Salir de acá en los recorridos nuevos</span>
          <input type="checkbox" role="switch" checked={isHome} onChange={e => setHome(e.currentTarget.checked)} /></label>
        <Problem text={error} />
        <button class="primary" disabled={busy || !name.trim()}>Guardar</button>
      </form>
      <div class="menu">
        <button disabled={busy} onClick={onFix}>Corregir en el mapa</button>
        <button class="danger" disabled={busy} onClick={() => act(() => api.deletePlace(place.id))}>Borrar lugar</button>
      </div>
    </Sheet>
  )
}

function UsageScreen() {
  const [usage, setUsage] = useState<Usage[] | null>(null)
  const { error, run } = useAction()
  const number = new Intl.NumberFormat('es-AR')
  useEffect(() => { run(async () => setUsage(await api.usage())) }, [])
  return (
    <main class="page">
      <h1>Consumo del mes</h1>
      <p class="hint">Google regala 10.000 usos por mes de cada servicio. La app se frena sola antes de llegar, para que no te cobren.</p>
      <Problem text={error} />
      <ul class="usage">{usage?.map(u => (
        <li key={u.service}><span>{u.label[0].toUpperCase() + u.label.slice(1)}</span><span>{number.format(u.count)} de {number.format(u.limit)}</span>
          <meter min={0} max={u.limit} high={u.limit * 0.8} value={u.count} aria-label={u.label} /></li>
      ))}</ul>
      <button class="secondary" onClick={() => run(async () => { await api.logout(); location.hash = '#/'; location.reload() })}>Cerrar sesión</button>
    </main>
  )
}

render(<App />, document.getElementById('app')!)
