// Spec 0012: templates, preview and import. The file is sent as it is; the server alone reads it.
import { apiDownload, apiSendFile } from './client'
import type { ImportReport } from './types'

export type ImportKind = 'customers' | 'quotes' | 'expenses'

export const IMPORT_MAX_BYTES = 5 * 1024 * 1024

const WORKBOOK = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

export const previewImport = (kind: ImportKind, file: ArrayBuffer) =>
  apiSendFile<ImportReport>(`/api/import/${kind}/preview`, file, WORKBOOK)

export const saveImport = (kind: ImportKind, file: ArrayBuffer) =>
  apiSendFile<ImportReport>(`/api/import/${kind}`, file, WORKBOOK)

export async function downloadTemplate(kind: ImportKind, fileName: string): Promise<void> {
  const url = URL.createObjectURL(await apiDownload(`/api/import/${kind}/template`))
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  link.click()
  URL.revokeObjectURL(url)
}
