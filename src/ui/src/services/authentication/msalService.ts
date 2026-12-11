import { type AccountInfo, BrowserAuthError } from '@azure/msal-browser'
import { msalInstance as defaultMsalInstance, state as defaultState } from '@/services/authentication/msalConfig'
import { getAppConfigField } from '@/utils/appConfig'

/**
 * Set when someone signs out on purpose, so their next sign-in asks which account to use instead
 * of quietly reusing the one Microsoft remembers. Kept in localStorage, unlike MSAL's own cache,
 * so it holds in a new tab too.
 */
export const CHOOSE_ACCOUNT_KEY = 'ccdiary:choose-account'

export interface LoginOptions {
  /** Always show Microsoft's account picker, even when one account would sign in silently. */
  selectAccount?: boolean
}

export function msalService (
  msalInstance = defaultMsalInstance,
  state = defaultState,
  win: Window & typeof globalThis = globalThis as Window & typeof globalThis
) {
  const initializeInstance = async () => {
    try {
      await msalInstance.initialize()
    } catch (error) {
      console.log('MSAL initialization error', error)
    }
  }

  const scopes = () => [`${getAppConfigField('VITE_APPLICATION_ID_URI')}/Diary.Update`]

  const chooseAccountRequested = () => win.localStorage.getItem(CHOOSE_ACCOUNT_KEY) === 'true'

  /** The account the app acts as: the one last signed in, else the first MSAL holds. */
  const currentAccount = (): AccountInfo | null =>
    msalInstance.getActiveAccount() ?? msalInstance.getAllAccounts()[0] ?? null

  /**
   * Makes a freshly signed-in account the one the app acts as. MSAL keeps every account signed in
   * during the tab's life, and the app would otherwise go on using whichever came first, so the
   * others are dropped from this tab's cache.
   */
  const adoptAccount = async (account: AccountInfo) => {
    msalInstance.setActiveAccount(account)
    for (const other of msalInstance.getAllAccounts()) {
      if (other.homeAccountId !== account.homeAccountId) {
        await msalInstance.clearCache({ account: other })
      }
    }
    win.localStorage.removeItem(CHOOSE_ACCOUNT_KEY)
    state.isAuthenticated = true
    state.user = account
  }

  /** Signs in, returning the account now in use, or null when nobody signed in. */
  const login = async (options: LoginOptions = {}): Promise<AccountInfo | null> => {
    if (!msalInstance) {
      console.error('Login error:', new Error('MSAL not initialized. Call initializeMsal() before using MSAL API.'))
      return null
    }
    const prompt = options.selectAccount || chooseAccountRequested() ? 'select_account' : undefined
    const request = { scopes: scopes(), prompt }
    try {
      const loginResponse = await msalInstance.loginPopup(request)
      if (loginResponse?.account) {
        await adoptAccount(loginResponse.account)
      }
      return currentAccount()
    } catch (popupError) {
      const errorCode = popupError instanceof BrowserAuthError ? popupError.errorCode : null
      if (errorCode === 'popup_window_error' || errorCode === 'empty_window_error') {
        try {
          await msalInstance.loginRedirect({ ...request, state: win.location.pathname + win.location.search })
        } catch (error) {
          console.error('Login error:', error)
        }
      } else if (errorCode !== 'user_cancelled') {
        // Closing the picker is a change of mind, not a failure: whoever was signed in still is.
        console.error('Login error:', popupError)
      }
      return null
    }
  }

  const logout = async () => {
    try {
      if (!msalInstance) {
        throw new Error('MSAL not initialized. Call initializeMsal() before using MSAL API.')
      }

      // Signs out of this app only: clears its tokens and account without sending the browser to
      // Microsoft's sign-out page. (MSAL 5 removed the per-call onRedirectNavigate that did this.)
      await msalInstance.clearCache()
      state.isAuthenticated = false
      state.user = null
      win.localStorage.setItem(CHOOSE_ACCOUNT_KEY, 'true')
      console.log('Logged out')
    } catch (error) {
      console.error('Logout error:', error)
    }
  }

  const handleRedirect = async (): Promise<string | null> => {
    try {
      const result = await msalInstance.handleRedirectPromise()
      if (result?.account) {
        // Back from the full-page fallback: the account just chosen is the one to use.
        await adoptAccount(result.account)
      } else {
        const account = currentAccount()
        state.isAuthenticated = account !== null
        state.user = account
      }
      return result?.state ?? null
    } catch (error) {
      console.error('Redirect error:', error)
      return null
    }
  }

  const getToken = async (): Promise<string | null> => {
    if (!msalInstance) {
      throw new Error('MSAL not initialized. Call initializeMsal() before using MSAL API.')
    }
    const account = currentAccount()
    if (!account) {
      return null
    }
    try {
      const silentRequest = { scopes: scopes(), account }
      const silentResponse = await msalInstance.acquireTokenSilent(silentRequest)
      return silentResponse.accessToken
    } catch (error) {
      console.error('Silent token acquisition error:', error)
      return null
    }
  }

  const registerAuthorizationHeaderInterceptor = () => {
    const originalFetch = win.fetch // capture at call time, not module load time
    win.fetch = async (...args) => {
      let [resource, options] = args
      const resourceUrl = resource instanceof Request ? resource.url : resource.toString()
      if (resourceUrl.includes(getAppConfigField('VITE_API'))) {
        const accessToken = await getToken()
        if (accessToken) {
          const headers = new Headers(resource instanceof Request ? resource.headers : undefined)
          if (options?.headers) {
            new Headers(options.headers).forEach((value, key) => headers.set(key, value))
          }

          if (headers.has('Authorization')) {
            headers.set('Authorization', `Bearer ${accessToken}`)
          } else {
            headers.append('Authorization', `Bearer ${accessToken}`)
          }

          options = {
            ...options,
            headers,
          }
        }
      }
      const response = await originalFetch(resource, options)
      return response
    }
  }

  return { initializeInstance, login, logout, handleRedirect, getToken, registerAuthorizationHeaderInterceptor }
}
