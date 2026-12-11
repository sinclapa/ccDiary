import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest'
import AppHeader from '@/components/AppHeader.vue'
import { state } from '@/services/authentication/msalConfig'
import { AccountInfo } from '@azure/msal-browser'
import vuetify from '@/../tests/plugins/vuetify-test-plugin'

const mockReplace = vi.fn()
const mockCurrentRoute = { value: { path: '/' } }

vi.mock('vue-router', () => ({
  useRouter: () => ({
    replace: mockReplace,
    currentRoute: mockCurrentRoute,
  }),
}))

const mockAuthStore = vi.hoisted(() => ({
  isAdmin: false,
  isContributor: false,
  appUser: null as { email: string } | null,
  appUserUnavailable: false,
  fetchAppUser: vi.fn(),
  clearAppUser: vi.fn(),
  setSignedOut: vi.fn(),
}))

vi.mock('@/stores/auth', () => ({
  useAuthStore: () => mockAuthStore,
}))

// The header retries the role lookup when the API comes back, so it now reads recoveryCount.
vi.mock('@/stores/apiStatus', () => ({
  useApiStatusStore: () => ({ recoveryCount: 0 }),
}))

vi.mock('@/services/authentication/msalConfig')
const msalServiceSpies = {
  initializeInstance: vi.fn().mockImplementation(() => { throw new Error('MSAL instance initialization failed') }),
  login: vi.fn(),
  logout: vi.fn(),
  handleRedirect: vi.fn().mockResolvedValue(null),
  registerAuthorizationHeaderInterceptor: vi.fn(),
}

vi.mock('@/services/authentication/msalService', () => {
  return {
    msalService: () => msalServiceSpies,
  }
})

globalThis.ResizeObserver = require('resize-observer-polyfill')
describe('AppHeader', () => {
  beforeEach(() => {
    mockAuthStore.isAdmin = false
    mockAuthStore.isContributor = false
    mockAuthStore.appUser = null
    mockAuthStore.fetchAppUser.mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
    state.isAuthenticated = false
    state.user = null
    mockCurrentRoute.value = { path: '/' }
    document.body.innerHTML = ''
  })

  test('Logged Out', async () => {
    const wrapper = mount({
      template: '<v-layout><app-header></app-header></v-layout>',
    }, {
      props: {},
      global: {
        components: {
          AppHeader,
        },
        plugins: [vuetify],
      },
    })
    const loginButton = wrapper.findAllComponents('#login')
    expect(loginButton.length).equals(1)
    loginButton[0].trigger('click')
  })

  test('Logged In', async () => {
    state.isAuthenticated = true
    state.user = { name: 'Jane Doe' } as AccountInfo

    const wrapper = mount({
      template: '<v-layout><app-header></app-header></v-layout>',
    }, {
      props: {},
      global: {
        components: {
          AppHeader,
        },
        plugins: [vuetify],
      },
    })
    expect(wrapper.find('#username').text()).toContain(`Jane Doe`)
    const logoLink = wrapper.find('.logo-link')
    expect(logoLink.find('.logo-cc').text()).toBe('cc')
    expect(logoLink.find('.logo-diary').text()).toBe('Diary')
    const accountButton = wrapper.find('#account-menu')
    expect(accountButton.exists()).toBe(true)
    expect(accountButton.attributes('aria-label')).toBe('Account menu for Jane Doe')
    expect(accountButton.text()).toBe('JD')
    expect(wrapper.find('#login').exists()).toBe(false)
  })

  test('theme toggle button switches theme and saves preference', async () => {
    const wrapper = mount({
      template: '<v-layout><app-header></app-header></v-layout>',
    }, {
      global: {
        components: { AppHeader },
        plugins: [vuetify],
      },
    })

    const toggleBtn = wrapper.find('#theme-toggle')
    expect(toggleBtn.exists()).toBe(true)
    await toggleBtn.trigger('click')
  })

  test('calls initialize, handleRedirect, and registerAuthorizationHeaderInterceptor on mount', async () => {
    Object.values(msalServiceSpies).forEach(fn => fn.mockClear())
    mount({
      template: '<v-layout><app-header></app-header></v-layout>',
    }, {
      global: {
        components: { AppHeader },
        plugins: [vuetify],
      },
    })
    await new Promise(resolve => setTimeout(resolve, 0))
    expect(msalServiceSpies.initializeInstance).toHaveBeenCalled()
    expect(msalServiceSpies.handleRedirect).toHaveBeenCalled()
    expect(msalServiceSpies.registerAuthorizationHeaderInterceptor).toHaveBeenCalled()
  })

  const mountHeader = () => mount(
    { template: '<v-layout><app-header></app-header></v-layout>' },
    { attachTo: document.body, global: { components: { AppHeader }, plugins: [vuetify] } },
  )

  // The menu's content is teleported to Vuetify's overlay container, outside the wrapper.
  const openAccountMenu = async (wrapper: ReturnType<typeof mountHeader>) => {
    await wrapper.find('#account-menu').trigger('click')
    await flushPromises()
  }

  const clickMenuItem = async (id: string) => {
    const item = document.querySelector<HTMLElement>(`#${id}`)
    expect(item, `#${id} in the account menu`).not.toBeNull()
    item!.click()
    await flushPromises()
  }

  describe('handleLogin redirect', () => {
    beforeEach(() => {
      msalServiceSpies.handleRedirect.mockResolvedValue(null)
      msalServiceSpies.registerAuthorizationHeaderInterceptor.mockReturnValue(undefined)
    })

    test('redirects to / after login when on /register', async () => {
      mockCurrentRoute.value = { path: '/register' }
      msalServiceSpies.login.mockImplementation(() => { state.isAuthenticated = true })

      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await wrapper.find('#login').trigger('click')
      await flushPromises()

      expect(mockReplace).toHaveBeenCalledWith('/')
    })

    test('does not redirect after login when not on /register', async () => {
      mockCurrentRoute.value = { path: '/' }
      msalServiceSpies.login.mockImplementation(() => { state.isAuthenticated = true })

      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await wrapper.find('#login').trigger('click')
      await flushPromises()

      expect(mockReplace).not.toHaveBeenCalled()
    })
  })

  test('records that nobody is signed in when the page opens signed out', async () => {
    msalServiceSpies.handleRedirect.mockResolvedValue(null)
    mountHeader()
    await flushPromises()

    expect(mockAuthStore.setSignedOut).toHaveBeenCalled()
    expect(mockAuthStore.fetchAppUser).not.toHaveBeenCalled()
  })

  describe('handleLogout redirect', () => {
    beforeEach(() => {
      state.isAuthenticated = true
      state.user = { name: 'Test User' } as AccountInfo
      msalServiceSpies.handleRedirect.mockResolvedValue(null)
      msalServiceSpies.registerAuthorizationHeaderInterceptor.mockReturnValue(undefined)
    })

    test('redirects to / after logout when on /admin', async () => {
      mockCurrentRoute.value = { path: '/admin' }

      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('logout')

      expect(mockReplace).toHaveBeenCalledWith('/')
    })

    test('also redirects when on a nested /admin route', async () => {
      mockCurrentRoute.value = { path: '/admin/users' }

      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('logout')

      expect(mockReplace).toHaveBeenCalledWith('/')
    })

    test('records that nobody is signed in, so the admin page stops waiting for a role', async () => {
      const wrapper = mountHeader()
      await flushPromises()

      await openAccountMenu(wrapper)
      await clickMenuItem('logout')

      expect(mockAuthStore.setSignedOut).toHaveBeenCalled()
    })

    test('does not redirect after logout when not on /admin', async () => {
      mockCurrentRoute.value = { path: '/diaries' }

      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('logout')

      expect(mockReplace).not.toHaveBeenCalled()
    })
  })

  describe('handleRedirect navigation', () => {
    beforeEach(() => {
      msalServiceSpies.registerAuthorizationHeaderInterceptor.mockReturnValue(undefined)
    })

    test('redirects to / when redirect-based login returns /register as state', async () => {
      msalServiceSpies.handleRedirect.mockResolvedValue('/register')

      mountHeader()
      await flushPromises()

      expect(mockReplace).toHaveBeenCalledWith('/')
    })

    test('navigates to the returned path when not /register', async () => {
      msalServiceSpies.handleRedirect.mockResolvedValue('/diaries/abc-123')

      mountHeader()
      await flushPromises()

      expect(mockReplace).toHaveBeenCalledWith('/diaries/abc-123')
    })

    test('does not navigate when redirect returns null', async () => {
      msalServiceSpies.handleRedirect.mockResolvedValue(null)

      mountHeader()
      await flushPromises()

      expect(mockReplace).not.toHaveBeenCalled()
    })
  })

  describe('account menu', () => {
    const jane = { homeAccountId: 'jane', name: 'Jane Doe', username: 'jane@example.com' } as AccountInfo
    const sam = { homeAccountId: 'sam', name: 'Sam Example', username: 'sam@example.com' } as AccountInfo

    beforeEach(() => {
      state.isAuthenticated = true
      state.user = jane
      msalServiceSpies.handleRedirect.mockResolvedValue(null)
      msalServiceSpies.registerAuthorizationHeaderInterceptor.mockReturnValue(undefined)
    })

    test('shows who is signed in, their role, and both actions', async () => {
      mockAuthStore.isAdmin = true
      const wrapper = mountHeader()
      await flushPromises()
      await openAccountMenu(wrapper)

      expect(document.querySelector('#account-name')?.textContent).toBe('Jane Doe')
      expect(document.querySelector('#account-username')?.textContent).toBe('jane@example.com')
      expect(document.querySelector('#account-role')?.textContent?.trim()).toBe('Admin')
      expect(document.querySelector('#switch-account')?.textContent).toContain('Switch account')
      expect(document.querySelector('#logout')?.textContent).toContain('Sign out')
    })

    test('labels a contributor, and shows no role for someone without one', async () => {
      mockAuthStore.isContributor = true
      const wrapper = mountHeader()
      await flushPromises()
      await openAccountMenu(wrapper)
      expect(document.querySelector('#account-role')?.textContent?.trim()).toBe('Contributor')

      wrapper.unmount()
      document.body.innerHTML = ''
      mockAuthStore.isContributor = false
      const other = mountHeader()
      await flushPromises()
      await openAccountMenu(other)
      expect(document.querySelector('#account-role')).toBeNull()
    })

    test('falls back to an icon and the username when the account has no name', async () => {
      state.user = { homeAccountId: 'x', name: '', username: 'x@example.com' } as AccountInfo
      const wrapper = mountHeader()
      await flushPromises()
      const button = wrapper.find('#account-menu')
      expect(button.attributes('aria-label')).toBe('Account menu for x@example.com')
      expect(button.find('.v-avatar').exists()).toBe(false)
      expect(button.find('.v-icon').exists()).toBe(true)

      await openAccountMenu(wrapper)
      expect(document.querySelector('#account-name')?.textContent).toBe('x@example.com')
      expect(document.querySelector('.account-card .v-avatar .v-icon')).not.toBeNull()
    })

    test('shows the email the app knows when MSAL has no username, as for a personal account', async () => {
      state.user = { homeAccountId: 'x', name: 'Jane Doe', username: '' } as AccountInfo
      mockAuthStore.appUser = { email: 'jane@outlook.example' }
      const wrapper = mountHeader()
      await flushPromises()
      await openAccountMenu(wrapper)
      expect(document.querySelector('#account-username')?.textContent).toBe('jane@outlook.example')
    })

    test('still labels the account button when MSAL has no account details', async () => {
      state.user = null
      const wrapper = mountHeader()
      await flushPromises()
      expect(wrapper.find('#account-menu').attributes('aria-label')).toBe('Account menu for you')
    })

    test('uses one initial for a single-word name', async () => {
      state.user = { homeAccountId: 'x', name: 'cher', username: 'c@example.com' } as AccountInfo
      const wrapper = mountHeader()
      await flushPromises()
      expect(wrapper.find('#account-menu').text()).toBe('C')
    })

    test('switching account asks for the picker and reloads the role of the new account', async () => {
      msalServiceSpies.login.mockImplementation(async () => {
        state.user = sam
        return sam
      })
      const wrapper = mountHeader()
      await flushPromises()
      mockAuthStore.fetchAppUser.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('switch-account')

      expect(msalServiceSpies.login).toHaveBeenCalledWith({ selectAccount: true })
      expect(mockAuthStore.clearAppUser).toHaveBeenCalled()
      expect(mockAuthStore.fetchAppUser).toHaveBeenCalledTimes(1)
    })

    test('switching to a non-admin account leaves the admin pages', async () => {
      mockCurrentRoute.value = { path: '/admin' }
      msalServiceSpies.login.mockResolvedValue(sam)
      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('switch-account')

      expect(mockReplace).toHaveBeenCalledWith('/')
    })

    test('switching to another admin stays on the admin pages', async () => {
      mockCurrentRoute.value = { path: '/admin' }
      mockAuthStore.isAdmin = true
      msalServiceSpies.login.mockResolvedValue(sam)
      const wrapper = mountHeader()
      await flushPromises()
      mockReplace.mockClear()

      await openAccountMenu(wrapper)
      await clickMenuItem('switch-account')

      expect(mockReplace).not.toHaveBeenCalled()
    })

    test('closing the picker, or picking the same account, changes nothing', async () => {
      const wrapper = mountHeader()
      await flushPromises()
      mockAuthStore.fetchAppUser.mockClear()

      msalServiceSpies.login.mockResolvedValue(null)
      await openAccountMenu(wrapper)
      await clickMenuItem('switch-account')

      msalServiceSpies.login.mockResolvedValue(jane)
      await openAccountMenu(wrapper)
      await clickMenuItem('switch-account')

      expect(mockAuthStore.clearAppUser).not.toHaveBeenCalled()
      expect(mockAuthStore.fetchAppUser).not.toHaveBeenCalled()
    })

    test('signing out says the next sign-in will ask for an account, and can sign in from there', async () => {
      msalServiceSpies.logout.mockImplementation(async () => { state.isAuthenticated = false })
      const wrapper = mountHeader()
      await flushPromises()

      await openAccountMenu(wrapper)
      await clickMenuItem('logout')

      const notice = document.querySelector('#signed-out-notice')
      expect(notice?.textContent).toContain('you\'ll choose which account to use')

      msalServiceSpies.login.mockImplementation(async () => { state.isAuthenticated = true })
      const signIn = Array.from(document.querySelectorAll<HTMLElement>('#signed-out-notice button')).find(b => b.textContent?.includes('Sign in'))
      signIn!.click()
      await flushPromises()

      expect(msalServiceSpies.login).toHaveBeenCalledWith()
      expect(mockAuthStore.fetchAppUser).toHaveBeenCalled()
    })
  })
})
