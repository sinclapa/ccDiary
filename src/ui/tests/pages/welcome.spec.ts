import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import type { AccountInfo } from '@azure/msal-browser'
import vuetify from '@/../tests/plugins/vuetify-test-plugin'
import Component from '@/pages/welcome.vue'
import { state } from '@/services/authentication/msalConfig'
import { useAuthStore } from '@/stores/auth'
import type { AppUser } from '@/services/models/appUser'

const login = vi.fn()
vi.mock('@/services/authentication/msalService', () => ({
  msalService: () => ({ login }),
}))

const account = (id: string, username = 'jane@example.com') =>
  ({ homeAccountId: id, username, name: 'Jane Writer' }) as AccountInfo
const contributor = { userId: 'u1', displayName: 'Jane Writer', email: 'jane@example.com', role: 'diary-contributor', entraObjectId: 'o1' } as AppUser

describe('welcome.vue', () => {
  let wrapper: VueWrapper
  let fetchAppUser: ReturnType<typeof vi.fn>

  const mountPage = async () => {
    wrapper = mount(Component, { global: { plugins: [vuetify], stubs: { RouterLink: true } } })
    await flushPromises()
  }

  const signInAs = (user: AccountInfo, appUser: AppUser | null) => {
    fetchAppUser.mockImplementation(async () => {
      useAuthStore().appUser = appUser
    })
    state.isAuthenticated = true
    state.user = user
  }

  beforeEach(() => {
    setActivePinia(createPinia())
    login.mockReset().mockResolvedValue(null)
    state.isAuthenticated = false
    state.user = null
    fetchAppUser = vi.fn().mockResolvedValue(undefined)
    useAuthStore().fetchAppUser = fetchAppUser as unknown as () => Promise<void>
  })

  afterEach(() => {
    wrapper?.unmount()
    state.isAuthenticated = false
    state.user = null
  })

  it('puts one obvious sign-in button in front of a signed-out invitee', async () => {
    await mountPage()
    expect(wrapper.text()).toContain('Accept your invitation')
    expect(wrapper.text()).toContain('Choose Accept to continue.')
    expect(wrapper.find('#welcome-sign-in').text()).toContain('Sign in')
    expect(fetchAppUser).not.toHaveBeenCalled()
  })

  it('signs in when the button is pressed', async () => {
    await mountPage()
    await wrapper.find('#welcome-sign-in').trigger('click')
    await flushPromises()
    expect(login).toHaveBeenCalledWith({ selectAccount: false })
  })

  it('says they are in once the sign-in grants a role', async () => {
    await mountPage()
    signInAs(account('a1'), contributor)
    await flushPromises()
    expect(fetchAppUser).toHaveBeenCalled()
    expect(wrapper.find('#welcome-done').exists()).toBe(true)
    expect(wrapper.text()).toContain('Welcome to ccDiary, Jane Writer.')
  })

  it('looks the role up for someone already signed in when the page opens', async () => {
    signInAs(account('a1'), contributor)
    await mountPage()
    expect(wrapper.find('#welcome-done').exists()).toBe(true)
  })

  it('explains, and offers another account, when the signed-in account has no access', async () => {
    signInAs(account('a2', 'other@example.com'), null)
    await mountPage()
    expect(wrapper.find('#welcome-no-access').exists()).toBe(true)
    expect(wrapper.text()).toContain('other@example.com')

    await wrapper.find('#welcome-switch-account').trigger('click')
    await flushPromises()
    expect(login).toHaveBeenCalledWith({ selectAccount: true })
  })

  it('falls back to the name, then a generic label, when the account has no username', async () => {
    signInAs({ homeAccountId: 'a3', username: '', name: 'Sam' } as AccountInfo, null)
    await mountPage()
    expect(wrapper.text()).toContain('signed in as Sam')

    state.user = { homeAccountId: 'a4', username: '' } as AccountInfo
    await flushPromises()
    expect(wrapper.text()).toContain('signed in as this account')
  })
})
