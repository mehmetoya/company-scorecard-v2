import { useEffect, useRef, type RefObject } from 'react'

/**
 * B-25: a re-read can take away the control that has the focus (the quote was sent by someone else, the
 * job is gone), and the browser then drops the focus to the body. This puts it on the panel's `place`,
 * its title or the message that replaced it; focus outside the panel is left alone.
 */
export function useKeptFocus(place: RefObject<HTMLElement | null>) {
  const last = useRef<Element | null>(null)
  useEffect(() => {
    const note = ({ target }: FocusEvent) => {
      const inPanel = target instanceof Element && place.current?.parentElement?.contains(target)
      last.current = inPanel ? target : null
    }
    document.addEventListener('focusin', note)
    return () => document.removeEventListener('focusin', note)
  }, [place])
  // After every render: what is gone is known only then.
  useEffect(() => {
    if (last.current?.isConnected === false && document.activeElement === document.body)
      place.current?.focus()
  })
}
