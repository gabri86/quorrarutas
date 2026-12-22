import type { ComponentChildren } from 'preact'
import { useEffect, useRef, useState } from 'preact/hooks'

const paths = {
  back: 'M15 5l-7 7 7 7',
  close: 'M6 6l12 12M18 6L6 18',
  plus: 'M12 5v14M5 12h14',
  check: 'M5 13l4 4L19 7',
  navigate: 'M12 3l7 17-7-4-7 4z',
  home: 'M4 11l8-7 8 7v9h-5v-6H9v6H4z',
  here: 'M12 8a4 4 0 100 8 4 4 0 000-8zM12 2v4M12 18v4M2 12h4M18 12h4',
  grip: 'M5 9h14M5 15h14',
  more: 'M5 12h.01M12 12h.01M19 12h.01',
}
export const Icon = ({ name }: { name: keyof typeof paths }) =>
  <svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d={paths[name]} /></svg>

export function Sheet({ title, onClose, children }: { title: string; onClose: () => void; children: ComponentChildren }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => { dialog.current?.showModal() }, [])
  return (
    <dialog class="sheet" ref={dialog} aria-label={title} onCancel={e => { e.preventDefault(); onClose() }}
      onClick={e => { if (e.target === dialog.current) onClose() }}>
      <div class="sheet-body">
        <header><h2>{title}</h2><button class="round" onClick={onClose} aria-label="Cerrar"><Icon name="close" /></button></header>
        {children}
      </div>
    </dialog>
  )
}

/** Runs one action at a time and keeps what went wrong, to show it. */
export function useAction() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const running = useRef(false)
  const run = async (action: () => Promise<unknown>) => {
    if (running.current) return
    running.current = true
    setBusy(true)
    setError('')
    try { await action() } catch (e) { setError((e as Error).message) } finally { running.current = false; setBusy(false) }
  }
  return { busy, error, run, setError }
}

export const Problem = ({ text }: { text: string }) => (text ? <p class="problem" role="alert">{text}</p> : null)
