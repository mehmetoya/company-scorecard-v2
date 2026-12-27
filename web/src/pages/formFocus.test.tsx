import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

type User = ReturnType<typeof renderApp>['user']

const button = (name: string) => screen.findByRole('button', { name })

async function newQuote(user: User) {
  await screen.findByRole('option', { name: 'Vega Lojistik' })
  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Odak denemesi')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '1000')
  fireEvent.change(screen.getByLabelText('Geçerlilik tarihi'), { target: { value: '2027-01-31' } })
}

async function directJob(user: User) {
  await user.click(await screen.findByRole('radio', { name: 'Teklifsiz' }))
  await screen.findByRole('option', { name: 'Doruk Gıda' })
  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Odak denemesi')
  await user.type(screen.getByLabelText('Sözleşme tutarı (₺, KDV hariç)'), '1000')
}

async function newExpense(user: User) {
  await screen.findByRole('option', { name: 'Pazarlama' })
  fireEvent.change(screen.getByLabelText('Tarih'), { target: { value: '2026-12-15' } })
  await user.selectOptions(screen.getByLabelText('Kategori'), 'Pazarlama')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '1000')
}

const cases: {
  name: string
  path: string
  /** Opens the form if needed and fills it so that it is valid. */
  fill: (user: User) => Promise<unknown>
  submit: string
  /** The button's text while the save is under way. */
  saving: string
  /** A text field: the one Enter is pressed in, and whose value has to survive a refusal. */
  field: () => HTMLElement
  value: string
  failed: string
  endpoint: string
  method: 'post' | 'put'
}[] = [
  {
    name: 'a new quote',
    path: '/teklifler/yeni',
    fill: newQuote,
    submit: 'Taslak olarak kaydet',
    saving: 'Kaydediliyor…',
    field: () => screen.getByLabelText('Başlık'),
    value: 'Odak denemesi',
    failed: 'Teklif kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/quotes',
    method: 'post',
  },
  {
    name: 'editing a draft',
    path: '/teklifler/q-4/duzenle',
    fill: () => screen.findByRole('option', { name: 'Vega Lojistik' }),
    submit: 'Taslağı kaydet',
    saving: 'Kaydediliyor…',
    field: () => screen.getByLabelText('Başlık'),
    value: 'Saha Veri Toplama',
    failed: 'Teklif kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/quotes/:id',
    method: 'put',
  },
  {
    name: 'a revision',
    path: '/teklifler/q-2/revizyon',
    fill: () => button('Revizyonu kaydet'),
    submit: 'Revizyonu kaydet',
    saving: 'Revizyonu kaydet',
    field: () => screen.getByLabelText('Tutar (₺, KDV hariç)'),
    value: '1.250.000',
    failed: 'Teklif kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/quotes/:id/revisions',
    method: 'post',
  },
  {
    name: 'a job',
    path: '/isler/yeni',
    fill: directJob,
    submit: 'İşi kaydet',
    saving: 'Kaydediliyor…',
    field: () => screen.getByLabelText('Başlık'),
    value: 'Odak denemesi',
    failed: 'İş kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/jobs',
    method: 'post',
  },
  {
    name: 'a revenue plan',
    path: '/isler/j-4/plan',
    fill: () => button('Planı kaydet'),
    submit: 'Planı kaydet',
    saving: 'Kaydediliyor…',
    field: () =>
      within(screen.getByRole('group', { name: '3. satır' })).getByLabelText('Tutar (₺)'),
    value: '33.333,34',
    failed: 'Plan kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/jobs/:id/plan',
    method: 'put',
  },
  {
    name: 'an expense',
    path: '/giderler/yeni',
    fill: newExpense,
    submit: 'Gideri kaydet',
    saving: 'Kaydediliyor…',
    field: () => screen.getByLabelText('Tutar (₺, KDV hariç)'),
    value: '1000',
    failed: 'Gider kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/expenses',
    method: 'post',
  },
  {
    name: 'a customer card on the customers page',
    path: '/musteriler',
    fill: async (user) => user.type(await screen.findByLabelText('Unvan'), 'Meridyen Tarım'),
    submit: 'Müşteriyi kaydet',
    saving: 'Müşteriyi kaydet',
    field: () => screen.getByLabelText('Unvan'),
    value: 'Meridyen Tarım',
    failed: 'Müşteri kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/customers',
    method: 'post',
  },
  {
    name: 'a customer card inside the quote form',
    path: '/teklifler/yeni',
    fill: async (user) => {
      await user.click(await screen.findByRole('button', { name: 'Yeni müşteri ekle' }))
      await user.type(screen.getByLabelText('Unvan'), 'Meridyen Tarım')
    },
    submit: 'Müşteriyi kaydet',
    saving: 'Müşteriyi kaydet',
    field: () => screen.getByLabelText('Unvan'),
    value: 'Meridyen Tarım',
    failed: 'Müşteri kaydedilemedi. Biraz sonra tekrar deneyin.',
    endpoint: '*/api/customers',
    method: 'post',
  },
]

/** Opens and fills the form; its save is then answered only when the test releases it. */
async function pendingSave(c: (typeof cases)[number]) {
  signedInAs('Owner')
  const { user } = renderApp(c.path)
  await c.fill(user)

  let release = () => {}
  const held = new Promise<void>((resolve) => {
    release = resolve
  })
  const calls = { sent: 0 }
  server.use(
    http[c.method](c.endpoint, async () => {
      calls.sent += 1
      await held
      return HttpResponse.json({ status: 500, traceId: 'iz-1' }, { status: 500 })
    }),
  )
  const submit = screen.getByRole('button', { name: c.submit })
  const form = submit.closest('form')
  if (!form) throw new Error('the button is in no form')
  return { user, submit, form: within(form), calls, release: () => release() }
}

// B-47: a browser takes the focus from a button that becomes disabled (jsdom does not), so the button
// of a save that is under way stays enabled, says so with aria-disabled, and does nothing.
test.each(cases)('B-47: $name — a refused save leaves the focus on its button', async (c) => {
  const { user, submit, form, calls, release } = await pendingSave(c)

  await user.click(submit)
  expect(submit).toBeEnabled()
  expect(submit).toHaveAttribute('aria-disabled', 'true')
  expect(submit).toHaveFocus()
  expect(submit).toHaveTextContent(c.saving)
  await waitFor(() => expect(calls.sent).toBe(1))
  await user.click(submit)
  release()

  expect(await form.findByRole('alert')).toHaveTextContent(c.failed)
  expect(submit).toHaveFocus()
  expect(submit).not.toHaveAttribute('aria-disabled')
  expect(c.field()).toHaveValue(c.value)
  expect(calls.sent).toBe(1)

  await user.click(submit)
  await waitFor(() => expect(calls.sent).toBe(2))
  await waitFor(() => expect(submit).not.toHaveAttribute('aria-disabled'))
})

test.each(cases)('B-47: $name — Enter in a field sends nothing while saving', async (c) => {
  const { user, submit, form, calls, release } = await pendingSave(c)

  await user.click(submit)
  await waitFor(() => expect(calls.sent).toBe(1))
  await user.type(c.field(), '{Enter}')
  release()

  expect(await form.findByRole('alert')).toHaveTextContent(c.failed)
  expect(calls.sent).toBe(1)
})

// Preserved behavior: the field messages of a 400, on the forms no other test covers.
test.each([
  { name: 'a revision', key: 'amount', label: 'Tutar (₺, KDV hariç)' },
  { name: 'a job', key: 'title', label: 'Başlık' },
  { name: 'an expense', key: 'amount', label: 'Tutar (₺, KDV hariç)' },
  { name: 'a customer card on the customers page', key: 'title', label: 'Unvan' },
])('B-47: $name — a 400 marks the field and keeps what was typed', async ({ name, key, label }) => {
  const c = cases.find((each) => each.name === name)
  if (!c) throw new Error('no case')
  signedInAs('Owner')
  const { user } = renderApp(c.path)
  await c.fill(user)
  server.use(
    http[c.method](c.endpoint, () =>
      HttpResponse.json(
        { status: 400, errors: { [key]: ['Sunucu kabul etmedi.'] }, traceId: 'iz-1' },
        { status: 400 },
      ),
    ),
  )
  await user.click(screen.getByRole('button', { name: c.submit }))

  await waitFor(() =>
    expect(screen.getByLabelText(label)).toHaveAccessibleDescription('Sunucu kabul etmedi.'),
  )
  expect(c.field()).toHaveValue(c.value)
})

// Preserved behavior: an invalid field stops the request before it is sent.
test.each([
  { name: 'a customer card on the customers page', label: 'E-posta', typed: 'yanlis' },
  { name: 'a revenue plan', label: 'Tutar (₺)', typed: 'on lira' },
])('B-47: $name — an invalid field sends nothing', async ({ name, label, typed }) => {
  const c = cases.find((each) => each.name === name)
  if (!c) throw new Error('no case')
  signedInAs('Owner')
  const { user } = renderApp(c.path)
  await c.fill(user)
  let sent = 0
  server.use(
    http[c.method](c.endpoint, () => {
      sent += 1
      return HttpResponse.json({ status: 500, traceId: 'iz-1' }, { status: 500 })
    }),
  )
  const field = screen.getAllByLabelText(label)[0]
  if (!field) throw new Error('no field')
  await user.clear(field)
  await user.type(field, typed)
  await user.click(screen.getByRole('button', { name: c.submit }))

  expect(field).toHaveAttribute('aria-invalid', 'true')
  expect(sent).toBe(0)
})
