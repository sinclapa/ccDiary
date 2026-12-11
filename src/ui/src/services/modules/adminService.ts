import type { AccessRequest } from '@/services/models/accessRequest'
import type { AppUser, AppUserRole } from '@/services/models/appUser'
import { apiFetch, apiUrl } from '@/services/modules/apiClient'

export async function getAllRequests (): Promise<AccessRequest[]> {
  const api = apiUrl('v1/Admin/Requests')
  const response = await apiFetch(api)
  if (!response.ok) return []
  return response.json() as Promise<AccessRequest[]>
}

export async function approveRequest (requestId: string): Promise<{ ok: boolean; redeemUrl: string | null }> {
  const api = apiUrl(`v1/Admin/Approve/${requestId}`)
  const response = await apiFetch(api, { method: 'PUT' })
  if (!response.ok) return { ok: false, redeemUrl: null }
  const data = await response.json() as { redeemUrl?: string | null }
  return { ok: true, redeemUrl: data.redeemUrl ?? null }
}

export async function declineRequest (requestId: string): Promise<boolean> {
  const api = apiUrl(`v1/Admin/Decline/${requestId}`)
  const response = await apiFetch(api, { method: 'PUT' })
  return response.ok
}

export async function deleteRequest (requestId: string): Promise<boolean> {
  const api = apiUrl(`v1/Admin/Delete/${requestId}`)
  const response = await apiFetch(api, { method: 'DELETE' })
  return response.ok
}

export async function resendInvitation (requestId: string): Promise<{ ok: boolean; redeemUrl: string | null }> {
  const api = apiUrl(`v1/Admin/ResendInvitation/${requestId}`)
  const response = await apiFetch(api, { method: 'POST' })
  if (!response.ok) return { ok: false, redeemUrl: null }
  const data = await response.json() as { redeemUrl?: string | null }
  return { ok: true, redeemUrl: data.redeemUrl ?? null }
}

/** The outcome of a change to a user; message is the API's reason when it refused. */
export interface UserChangeResult {
  ok: boolean
  message: string | null
}

async function userChangeResult (response: Response): Promise<UserChangeResult> {
  if (response.ok) return { ok: true, message: null }
  try {
    const data = await response.json() as { message?: string }
    return { ok: false, message: data.message ?? null }
  } catch {
    return { ok: false, message: null }
  }
}

export async function getUsers (): Promise<AppUser[]> {
  const response = await apiFetch(apiUrl('v1/Admin/Users'))
  if (!response.ok) return []
  return response.json() as Promise<AppUser[]>
}

export async function setUserRole (userId: string, role: AppUserRole): Promise<UserChangeResult> {
  const response = await apiFetch(apiUrl(`v1/Admin/SetRole/${userId}`), {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ role }),
  })
  return userChangeResult(response)
}

/** What became of a removed user's Entra account (the API's GuestRemoval). */
export type EntraAccountOutcome = 'removed' | 'not-found' | 'not-guest' | 'not-configured' | 'failed'

export interface RemoveUserResult extends UserChangeResult {
  /** Null when the removal was refused, or the API did not say. */
  entraAccount: EntraAccountOutcome | null
}

export async function removeUser (userId: string): Promise<RemoveUserResult> {
  const response = await apiFetch(apiUrl(`v1/Admin/RemoveUser/${userId}`), { method: 'DELETE' })
  if (!response.ok) return { ...await userChangeResult(response), entraAccount: null }
  try {
    const data = await response.json() as { entraAccount?: EntraAccountOutcome }
    return { ok: true, message: null, entraAccount: data.entraAccount ?? null }
  } catch {
    return { ok: true, message: null, entraAccount: null }
  }
}
