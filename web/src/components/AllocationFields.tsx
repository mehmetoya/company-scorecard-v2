import type { AllocationKind, Money } from '../api/types'
import {
  HORIZON_MONTHS,
  MAX_MONTHS,
  allocationKinds,
  previewPlan,
  type AllocationErrors,
  type AllocationValues,
} from '../lib/allocation'
import { formatExact, fromKurus, toKurus } from '../lib/money'
import { addMonths, currentPeriod, formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'
import { MonthSelect } from './MonthSelect'

const t = strings.allocation

/** The four templates (spec 0005, R-4): radio buttons in the job form (S-3), a list in the dialog (S-4). */
export function AllocationFields({
  variant,
  idPrefix,
  values,
  errors,
  onChange,
}: {
  variant: 'radios' | 'select'
  idPrefix: string
  values: AllocationValues
  errors: AllocationErrors
  onChange: (values: AllocationValues) => void
}) {
  const { kind } = values
  const now = currentPeriod()
  const kindError = errors.kind && (
    <span id={`${idPrefix}-kind-error`} className="field-error">
      {errors.kind}
    </span>
  )
  const installmentsId = `${idPrefix}-installments`

  return (
    <>
      {variant === 'radios' ? (
        <fieldset
          className="choice"
          aria-invalid={errors.kind ? true : undefined}
          aria-describedby={errors.kind ? `${idPrefix}-kind-error` : undefined}
        >
          <legend>{t.legend}</legend>
          {allocationKinds.map((k) => (
            <label key={k} className="choice-item">
              <input
                type="radio"
                name={`${idPrefix}-kind`}
                checked={kind === k}
                onChange={() => onChange({ ...values, kind: k })}
              />
              {t.choices[k]}
            </label>
          ))}
          {kindError}
        </fieldset>
      ) : (
        <div className="field">
          <label htmlFor={`${idPrefix}-kind`}>{t.dialogLabel}</label>
          <select
            id={`${idPrefix}-kind`}
            value={kind}
            onChange={(e) => onChange({ ...values, kind: e.target.value as AllocationKind })}
            aria-invalid={errors.kind ? true : undefined}
            aria-describedby={
              errors.kind ? `${idPrefix}-kind-error ${idPrefix}-kind-hint` : `${idPrefix}-kind-hint`
            }
          >
            {allocationKinds.map((k) => (
              <option key={k} value={k}>
                {k === 'OneTime' ? t.dialogDefault : t.names[k]}
              </option>
            ))}
          </select>
          {kindError}
          <span id={`${idPrefix}-kind-hint`} className="field-hint">
            {t.dialogHint}
          </span>
        </div>
      )}
      <div className="form-row form-row-top">
        {kind === 'Installments' && (
          <div className="field grow">
            <label htmlFor={installmentsId}>{t.installments}</label>
            <input
              id={installmentsId}
              inputMode="numeric"
              value={values.installments}
              onChange={(e) => onChange({ ...values, installments: e.target.value })}
              aria-invalid={errors.installments ? true : undefined}
              aria-describedby={errors.installments ? `${installmentsId}-error` : undefined}
            />
            {errors.installments && (
              <span id={`${installmentsId}-error`} className="field-error">
                {errors.installments}
              </span>
            )}
          </div>
        )}
        <MonthSelect
          id={`${idPrefix}-first-month`}
          label={kind === 'OneTime' ? t.onlyMonth : t.firstMonth}
          value={values.firstMonth}
          from={addMonths(now, -24)}
          to={addMonths(now, kind === 'OpenEnded' ? HORIZON_MONTHS : MAX_MONTHS)}
          error={errors.firstMonth}
          onChange={(firstMonth) => onChange({ ...values, firstMonth })}
        />
        {kind === 'Monthly' && (
          <MonthSelect
            id={`${idPrefix}-last-month`}
            label={t.lastMonth}
            value={values.lastMonth}
            from={values.firstMonth}
            to={addMonths(values.firstMonth, MAX_MONTHS - 1)}
            error={errors.lastMonth}
            onChange={(lastMonth) => onChange({ ...values, lastMonth })}
          />
        )}
      </div>
    </>
  )
}

const SHOWN_WHOLE = 4

/** The plan the choice gives (S-4). A long plan shows its first two months and its last one. */
export function PlanPreview({ values, amount }: { values: AllocationValues; amount: Money }) {
  if (values.kind === 'OpenEnded')
    return (
      <p className="chain-sub">
        {t.previewOpenEnded(formatExact(amount), formatPeriod(values.firstMonth))}
      </p>
    )
  const plan = previewPlan(values, toKurus(amount))
  if (!plan) return null
  const whole = plan.length <= SHOWN_WHOLE
  const hidden = plan.length - 3
  return (
    <div role="group" aria-label={t.previewLabel}>
      <dl className="kv">
        {(whole ? plan : plan.slice(0, 2)).map((line) => (
          <PreviewRow key={line.period} {...line} />
        ))}
        {!whole && (
          <div className="kv-row">
            <dt>{t.previewMore(hidden)}</dt>
            <dd />
          </div>
        )}
        {!whole && plan.slice(-1).map((line) => <PreviewRow key={line.period} {...line} />)}
        <div className="kv-row kv-total">
          <dt>{t.previewTotal}</dt>
          <dd>{formatExact(amount)}</dd>
        </div>
      </dl>
    </div>
  )
}

function PreviewRow({ period, kurus }: { period: string; kurus: bigint }) {
  return (
    <div className="kv-row">
      <dt>{formatPeriod(period)}</dt>
      <dd>{formatExact(fromKurus(kurus))}</dd>
    </div>
  )
}
