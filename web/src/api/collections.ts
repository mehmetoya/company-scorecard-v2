// Spec 0006: collecting revenue lines and the list of every job's lines.
import type { QueryClient } from '@tanstack/react-query'
import { ApiError, apiGet, apiSend } from './client'
import { jobKeys } from './jobs'
import type { CollectionInput, CollectionList, CollectionView, JobDetail } from './types'

export const getCollections = (view: CollectionView) =>
  apiGet<CollectionList>(`/api/collections?view=${view}`)

export const collectLine = (jobId: string, lineId: string, input: CollectionInput) =>
  apiSend<JobDetail>('POST', `/api/jobs/${jobId}/lines/${lineId}/collect`, input)

export const undoCollection = (jobId: string, lineId: string, version: number) =>
  apiSend<JobDetail>('POST', `/api/jobs/${jobId}/lines/${lineId}/undo-collection`, { version })

/** Under the jobs key: whatever changes a job refreshes the list too. */
export const collectionKey = (view: CollectionView) => ['jobs', 'collections', view] as const

/** Refused because the job changed or the line is gone: what the page shows is old, so it is read again. */
export function rereadIfStale(queryClient: QueryClient, error: unknown) {
  if (error instanceof ApiError && (error.status === 409 || error.status === 404))
    void queryClient.invalidateQueries({ queryKey: jobKeys.all })
}

/** A changed job as the server returned it; the lists and the scorecard are read again. */
export function storeJob(queryClient: QueryClient, job: JobDetail) {
  queryClient.setQueryData(jobKeys.detail(job.id), job)
  void queryClient.invalidateQueries({ queryKey: jobKeys.all })
  void queryClient.invalidateQueries({ queryKey: ['scorecard'] })
}
