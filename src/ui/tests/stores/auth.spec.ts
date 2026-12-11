import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useAuthStore } from '@/stores/auth'
import { getMe } from '@/services/modules/userService'

vi.mock('@/services/modules/userService')

describe('useAuthStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('has null appUser by default', () => {
    const store = useAuthStore()
    expect(store.appUser).toBeNull()
  })

  it('fetchAppUser keeps the known user when the API cannot be reached', async () => {
    const user = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin' as const, entraObjectId: 'oid' }
    const store = useAuthStore()
    store.appUser = user

    vi.mocked(getMe).mockRejectedValue(new Error('unavailable'))
    await store.fetchAppUser()

    // Overwriting this with null silently stripped the user of their role.
    expect(store.appUser).toEqual(user)
    expect(store.appUserUnavailable).toBe(true)
    expect(store.isAdmin).toBe(true)
  })

  it('fetchAppUser clears the unavailable flag once the lookup succeeds', async () => {
    const user = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin' as const, entraObjectId: 'oid' }
    const store = useAuthStore()
    store.appUserUnavailable = true

    vi.mocked(getMe).mockResolvedValue(user)
    await store.fetchAppUser()

    expect(store.appUserUnavailable).toBe(false)
  })

  it('fetchAppUser sets appUser from getMe', async () => {
    const user = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin' as const, entraObjectId: 'oid' }
    vi.mocked(getMe).mockResolvedValue(user)

    const store = useAuthStore()
    await store.fetchAppUser()

    expect(store.appUser).toEqual(user)
  })

  it('knows the role only once it has been looked up', async () => {
    vi.mocked(getMe).mockResolvedValue(null)
    const store = useAuthStore()
    expect(store.roleResolved).toBe(false)

    await store.fetchAppUser()

    expect(store.roleResolved).toBe(true)
  })

  it('does not count a lookup the API could not answer as knowing the role', async () => {
    vi.mocked(getMe).mockRejectedValue(new Error('unavailable'))
    const store = useAuthStore()

    await store.fetchAppUser()

    expect(store.roleResolved).toBe(false)
  })

  it('clearAppUser forgets the role while another account is looked up', async () => {
    vi.mocked(getMe).mockResolvedValue(null)
    const store = useAuthStore()
    await store.fetchAppUser()

    store.clearAppUser()

    expect(store.roleResolved).toBe(false)
  })

  it('setSignedOut means there is no role, and that this is known', () => {
    const store = useAuthStore()
    store.appUser = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin', entraObjectId: 'oid' }
    store.appUserUnavailable = true

    store.setSignedOut()

    expect(store.appUser).toBeNull()
    expect(store.appUserUnavailable).toBe(false)
    expect(store.roleResolved).toBe(true)
    expect(store.isAdmin).toBe(false)
  })

  it('clearAppUser sets appUser to null', async () => {
    const user = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin' as const, entraObjectId: 'oid' }
    vi.mocked(getMe).mockResolvedValue(user)

    const store = useAuthStore()
    await store.fetchAppUser()
    store.clearAppUser()

    expect(store.appUser).toBeNull()
  })

  it('isAdmin is true when role is diary-admin', async () => {
    const user = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin' as const, entraObjectId: 'oid' }
    vi.mocked(getMe).mockResolvedValue(user)

    const store = useAuthStore()
    await store.fetchAppUser()

    expect(store.isAdmin).toBe(true)
    expect(store.isContributor).toBe(true)
  })

  it('isAdmin is false and isContributor is true for diary-contributor', async () => {
    const user = { userId: 'u2', displayName: 'User', email: 'u@b.com', role: 'diary-contributor' as const, entraObjectId: 'oid2' }
    vi.mocked(getMe).mockResolvedValue(user)

    const store = useAuthStore()
    await store.fetchAppUser()

    expect(store.isAdmin).toBe(false)
    expect(store.isContributor).toBe(true)
  })

  it('isAdmin and isContributor are false when appUser is null', () => {
    const store = useAuthStore()

    expect(store.isAdmin).toBe(false)
    expect(store.isContributor).toBe(false)
  })
})
