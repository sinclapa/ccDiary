export type AppUserRole = 'diary-admin' | 'diary-contributor'

export interface AppUser {
  userId: string
  displayName: string
  email: string
  role: AppUserRole
  entraObjectId: string
  /** When they first signed in, in UTC; absent on records the API did not send it for. */
  createdAt?: string
}
