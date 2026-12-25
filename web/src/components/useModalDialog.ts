import { useEffect, useRef, type KeyboardEvent, type RefObject, type SyntheticEvent } from 'react'

/**
 * A native modal dialog: it opens when the component mounts, focus goes to `initialFocus`, and Esc
 * closes it. Spread `dialogProps` on the `<dialog>`; call `dismiss` from the Vazgeç button.
 *
 * The dialog leaves the modal state before `onClose` runs, so the caller can put focus back on the
 * button that opened it: while it is modal the rest of the page is inert and the browser ignores
 * focus() there (spec 0003, VERIFY round 1, M-1). After a successful save call `leave` first when
 * the caller moves focus itself.
 *
 * The button that saves says `aria-disabled` while busy, never `disabled`: that would drop the keyboard
 * focus on the page behind the dialog, and a refused save leaves the dialog open (B-25).
 */
export function useModalDialog(initialFocus: RefObject<HTMLElement | null>, onClose: () => void) {
  const dialog = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    const element = dialog.current
    if (!element) return
    // jsdom has no showModal; the open attribute shows the same dialog there.
    if (!element.open) {
      if (typeof element.showModal === 'function') element.showModal()
      else element.setAttribute('open', '')
    }
    initialFocus.current?.focus()
    return () => close(element)
  }, [initialFocus])

  const leave = () => {
    if (dialog.current) close(dialog.current)
  }

  const dismiss = () => {
    leave()
    onClose()
  }

  const dialogProps = {
    ref: dialog,
    onCancel: (event: SyntheticEvent) => {
      event.preventDefault()
      dismiss()
    },
    onKeyDown: (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        dismiss()
      }
    },
  }

  return { dialogProps, dismiss, leave }
}

function close(element: HTMLDialogElement) {
  if (!element.open) return
  if (typeof element.close === 'function') element.close()
  else element.removeAttribute('open')
}
