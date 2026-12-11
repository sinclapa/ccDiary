import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CHOOSE_ACCOUNT_KEY, msalService } from '@/services/authentication/msalService'
import { msalInstance, state } from '@/services/authentication/msalConfig'

vi.mock('@/utils/appConfig', () => ({
  getAppConfigField: () => 'https://api.example.com/',
}))

describe('msalService', () => {
  let service: ReturnType<typeof msalService>
  let originalFetch: typeof globalThis.fetch

  beforeEach(() => {
    // Reset only the methods, not the whole object
    vi.restoreAllMocks()
    service = msalService()
    originalFetch = globalThis.fetch
    globalThis.fetch = vi.fn(() => Promise.resolve(new Response('ok')))
    state.isAuthenticated = false
    state.user = null
    localStorage.clear()
    // The active account lives in MSAL's browser cache, which the tests never initialise.
    vi.spyOn(msalInstance, 'getActiveAccount').mockReturnValue(null)
    vi.spyOn(msalInstance, 'setActiveAccount').mockImplementation(() => {})
  })

  afterEach(() => {
    globalThis.fetch = originalFetch
    vi.clearAllMocks()
  })

  it('initializeInstance: calls msalInstance.initialize', async () => {
    const spy = vi.spyOn(msalInstance, 'initialize').mockResolvedValue(undefined)
    await service.initializeInstance()
    expect(spy).toHaveBeenCalled()
  })

  it('initializeInstance: handles error', async () => {
    const spyInit = vi.spyOn(msalInstance, 'initialize').mockRejectedValue(new Error('fail'))
    const spyLog = vi.spyOn(console, 'log').mockImplementation(() => {})
    await service.initializeInstance()
    expect(spyLog).toHaveBeenCalledWith('MSAL initialization error', expect.any(Error))
    spyLog.mockRestore()
    spyInit.mockRestore()
  })

  it('login: calls loginPopup with scopes and sets authenticated state', async () => {
    const spy = vi.spyOn(msalInstance, 'loginPopup').mockResolvedValue({ account: { name: 'user' } } as any)
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ name: 'user' }] as any)
    await service.login()
    expect(spy).toHaveBeenCalledTimes(1)
    expect(spy).toHaveBeenCalledWith(expect.objectContaining({ scopes: expect.any(Array) }))
    expect(state.isAuthenticated).toBe(true)
    spy.mockRestore()
  })

  it('login: handles msalInstance missing', async () => {
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    const brokenService = msalService(null as any, state)
    await brokenService.login()
    expect(spy).toHaveBeenCalledWith('Login error:', expect.any(Error))
    spy.mockRestore()
  })

  it('login: falls back to loginRedirect when popup is blocked', async () => {
    const { BrowserAuthError } = await import('@azure/msal-browser')
    const blockedError = new BrowserAuthError('popup_window_error', 'test-correlation-id')
    vi.spyOn(msalInstance, 'loginPopup').mockRejectedValue(blockedError)
    const redirectSpy = vi.spyOn(msalInstance, 'loginRedirect').mockResolvedValue(undefined)
    await service.login()
    expect(redirectSpy).toHaveBeenCalledWith(expect.objectContaining({
      scopes: expect.any(Array),
      state: expect.any(String),
    }))
    redirectSpy.mockRestore()
  })

  it('login: handles error', async () => {
    const spyLogin = vi.spyOn(msalInstance, 'loginPopup').mockRejectedValue(new Error('fail'))
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    await service.login()
    expect(spy).toHaveBeenCalledWith('Login error:', expect.any(Error))
    spy.mockRestore()
    spyLogin.mockRestore()
  })

  it('logout: performs local-only logout and sets state', async () => {
    const clear = vi.spyOn(msalInstance, 'clearCache').mockResolvedValue(undefined)
    const redirect = vi.spyOn(msalInstance, 'logoutRedirect')
    state.isAuthenticated = true
    await service.logout()
    expect(clear).toHaveBeenCalledOnce()
    // local-only: the browser is never sent to Microsoft's sign-out page
    expect(redirect).not.toHaveBeenCalled()
    expect(state.isAuthenticated).toBe(false)
    clear.mockRestore()
    redirect.mockRestore()
  })

  it('logout: throws if msalInstance is missing', async () => {
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    const brokenService = msalService(null as any, state)
    await brokenService.logout()
    expect(spy).toHaveBeenCalledWith('Logout error:', expect.any(Error))
    spy.mockRestore()
    spy.mockRestore()
  })

  it('handleRedirect: sets state and user if accounts exist', async () => {
    vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue(null)
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ name: 'user1' }] as any)
    await service.handleRedirect()
    expect(state.isAuthenticated).toBe(true)
    expect(state.user).toEqual({ name: 'user1' })
  })

  it('handleRedirect: sets state to false if no accounts', async () => {
    vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue(null)
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([])
    await service.handleRedirect()
    expect(state.isAuthenticated).toBe(false)
    expect(state.user).toBeNull()
  })

  it('handleRedirect: returns preserved state path from redirect result', async () => {
    vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue({ state: '/diaries/123' } as any)
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ name: 'user1' }] as any)
    const result = await service.handleRedirect()
    expect(result).toBe('/diaries/123')
  })

  it('handleRedirect: returns null when no redirect result', async () => {
    vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue(null)
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([])
    const result = await service.handleRedirect()
    expect(result).toBeNull()
  })

  it('handleRedirect: handles error', async () => {
    vi.spyOn(msalInstance, 'handleRedirectPromise').mockRejectedValue(new Error('fail'))
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    await service.handleRedirect()
    expect(spy).toHaveBeenCalledWith('Redirect error:', expect.any(Error))
    spy.mockRestore()
  })

  it('getToken: returns accessToken', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'token' } as any)
    const token = await service.getToken()
    expect(token).toBe('token')
  })

  it('getToken: throws if msalInstance missing', async () => {
    const brokenService = msalService(null as any, state)
    await expect(brokenService.getToken()).rejects.toThrow('MSAL not initialized')
  })

  it('getToken: returns null when no accounts are logged in', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([])
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    const result = await service.getToken()
    expect(result).toBeNull()
    expect(spy).not.toHaveBeenCalled()
    spy.mockRestore()
  })

  it('getToken: handles acquireTokenSilent error', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockRejectedValue(new Error('fail'))
    const spy = vi.spyOn(console, 'error').mockImplementation(() => {})
    await service.getToken()
    expect(spy).toHaveBeenCalledWith('Silent token acquisition error:', expect.any(Error))
    spy.mockRestore()
  })

  it('registerAuthorizationHeaderInterceptor: injects Authorization header', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'token' } as any)
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock
    service.registerAuthorizationHeaderInterceptor()
    const resource = 'https://api.example.com/resource'
    await globalThis.fetch(resource, { headers: { 'X-Test': '1' } })
    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    const headers = new Headers(options?.headers)
    expect(headers.get('Authorization')).toBe('Bearer token')
    expect(headers.get('X-Test')).toBe('1')
  })

  it('registerAuthorizationHeaderInterceptor: does not inject header for non-API', async () => {
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock
    service.registerAuthorizationHeaderInterceptor()
    const resource = 'https://other-domain.com/resource'
    await globalThis.fetch(resource, { headers: { 'X-Test': '1' } })
    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    // URL doesn't match API, so no Authorization header should be injected
    const headers = new Headers(options?.headers)
    expect(headers.has('Authorization')).toBe(false)
  })

  it('registerAuthorizationHeaderInterceptor: adds Authorization if no headers', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'token' } as any)
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock
    service.registerAuthorizationHeaderInterceptor()
    const resource = 'https://api.example.com/resource'
    await globalThis.fetch(resource)
    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    const headers = new Headers(options?.headers)
    expect(headers.get('Authorization')).toBe('Bearer token')
  })

  it('registerAuthorizationHeaderInterceptor: skips header when no token (no accounts)', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([])
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock
    service.registerAuthorizationHeaderInterceptor()
    const resource = 'https://api.example.com/resource'
    await globalThis.fetch(resource, { headers: {} })
    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    // No token → no Authorization header injected
    const headers = new Headers(options?.headers)
    expect(headers.has('Authorization')).toBe(false)
  })

  it('registerAuthorizationHeaderInterceptor: replaces existing Authorization header', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'new-token' } as any)
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock
    service.registerAuthorizationHeaderInterceptor()
    const resource = 'https://api.example.com/resource'
    await globalThis.fetch(resource, { headers: { Authorization: 'Bearer old-token' } })
    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    const headers = new Headers(options?.headers)
    // Should have replaced the old token
    expect(headers.get('Authorization')).toBe('Bearer new-token')
  })

  it('registerAuthorizationHeaderInterceptor: preserves trace headers from Request', async () => {
    vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([{ id: 1 }] as any)
    vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'token' } as any)
    const fetchMock = vi.fn(() => Promise.resolve(new Response('ok')))
    globalThis.fetch = fetchMock

    service.registerAuthorizationHeaderInterceptor()

    const request = new Request('https://api.example.com/resource', {
      headers: {
        traceparent: '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01',
        tracestate: 'vendor=value',
        baggage: 'k=v',
      },
    })

    await globalThis.fetch(request)

    expect(fetchMock).toHaveBeenCalled()
    const options = (fetchMock.mock.calls[0] as unknown[] | undefined)?.at(1) as RequestInit | undefined
    const headers = new Headers(options?.headers)
    expect(headers.get('Authorization')).toBe('Bearer token')
    expect(headers.get('traceparent')).toBe('00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01')
    expect(headers.get('tracestate')).toBe('vendor=value')
    expect(headers.get('baggage')).toBe('k=v')
  })

  describe('choosing an account', () => {
    const jane = { homeAccountId: 'jane', name: 'Jane Doe', username: 'jane@example.com' }
    const sam = { homeAccountId: 'sam', name: 'Sam Example', username: 'sam@example.com' }

    it('signs in without the picker by default', async () => {
      const popup = vi.spyOn(msalInstance, 'loginPopup').mockResolvedValue({ account: jane } as any)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane] as any)
      await service.login()
      expect(popup.mock.calls[0]![0]!.prompt).toBeUndefined()
    })

    it('asks Microsoft for the picker when switching account', async () => {
      const popup = vi.spyOn(msalInstance, 'loginPopup').mockResolvedValue({ account: sam } as any)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([sam] as any)
      await service.login({ selectAccount: true })
      expect(popup).toHaveBeenCalledWith(expect.objectContaining({ prompt: 'select_account' }))
    })

    it('shows the picker on the first sign-in after signing out, then not again', async () => {
      vi.spyOn(msalInstance, 'clearCache').mockResolvedValue(undefined)
      vi.spyOn(console, 'log').mockImplementation(() => {})
      await service.logout()
      expect(localStorage.getItem(CHOOSE_ACCOUNT_KEY)).toBe('true')

      const popup = vi.spyOn(msalInstance, 'loginPopup').mockResolvedValue({ account: jane } as any)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane] as any)
      await service.login()
      expect(popup.mock.calls[0]![0]!.prompt).toBe('select_account')
      expect(localStorage.getItem(CHOOSE_ACCOUNT_KEY)).toBeNull()

      await service.login()
      expect(popup.mock.calls[1]![0]!.prompt).toBeUndefined()
    })

    it('makes the chosen account the active one and drops the previous account', async () => {
      vi.spyOn(msalInstance, 'loginPopup').mockResolvedValue({ account: sam } as any)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane, sam] as any)
      const clear = vi.spyOn(msalInstance, 'clearCache').mockResolvedValue(undefined)
      const setActive = vi.spyOn(msalInstance, 'setActiveAccount')
      vi.spyOn(msalInstance, 'getActiveAccount').mockReturnValue(sam as any)

      const account = await service.login({ selectAccount: true })

      expect(setActive).toHaveBeenCalledWith(sam)
      expect(clear).toHaveBeenCalledTimes(1)
      expect(clear).toHaveBeenCalledWith({ account: jane })
      expect(state.user).toEqual(sam)
      expect(state.isAuthenticated).toBe(true)
      expect(account).toEqual(sam)
    })

    it('keeps the current account when the picker is closed', async () => {
      const { BrowserAuthError } = await import('@azure/msal-browser')
      vi.spyOn(msalInstance, 'loginPopup').mockRejectedValue(new BrowserAuthError('user_cancelled', 'test-correlation-id'))
      const clear = vi.spyOn(msalInstance, 'clearCache')
      const error = vi.spyOn(console, 'error').mockImplementation(() => {})
      state.isAuthenticated = true
      state.user = jane as any

      const account = await service.login({ selectAccount: true })

      expect(account).toBeNull()
      expect(clear).not.toHaveBeenCalled()
      expect(error).not.toHaveBeenCalled()
      expect(state.user).toEqual(jane)
    })

    it('keeps asking for the picker on the full-page fallback', async () => {
      const { BrowserAuthError } = await import('@azure/msal-browser')
      vi.spyOn(msalInstance, 'loginPopup').mockRejectedValue(new BrowserAuthError('popup_window_error', 'test-correlation-id'))
      const redirect = vi.spyOn(msalInstance, 'loginRedirect').mockResolvedValue(undefined)
      await service.login({ selectAccount: true })
      expect(redirect).toHaveBeenCalledWith(expect.objectContaining({ prompt: 'select_account' }))
    })

    it('adopts the account chosen on the full-page fallback when it returns', async () => {
      vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue({ account: sam, state: '/diaries' } as any)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane, sam] as any)
      const clear = vi.spyOn(msalInstance, 'clearCache').mockResolvedValue(undefined)
      localStorage.setItem(CHOOSE_ACCOUNT_KEY, 'true')

      const path = await service.handleRedirect()

      expect(path).toBe('/diaries')
      expect(clear).toHaveBeenCalledWith({ account: jane })
      expect(state.user).toEqual(sam)
      expect(localStorage.getItem(CHOOSE_ACCOUNT_KEY)).toBeNull()
    })

    it('restores the active account on a reload', async () => {
      vi.spyOn(msalInstance, 'handleRedirectPromise').mockResolvedValue(null)
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane, sam] as any)
      vi.spyOn(msalInstance, 'getActiveAccount').mockReturnValue(sam as any)
      await service.handleRedirect()
      expect(state.user).toEqual(sam)
    })

    it('asks for tokens as the active account', async () => {
      vi.spyOn(msalInstance, 'getAllAccounts').mockReturnValue([jane, sam] as any)
      vi.spyOn(msalInstance, 'getActiveAccount').mockReturnValue(sam as any)
      const silent = vi.spyOn(msalInstance, 'acquireTokenSilent').mockResolvedValue({ accessToken: 'token' } as any)
      await service.getToken()
      expect(silent).toHaveBeenCalledWith(expect.objectContaining({ account: sam }))
    })
  })
})
