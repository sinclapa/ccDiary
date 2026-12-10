import { getAppConfigField } from '@/utils/appConfig'
import { type AccountInfo, type Configuration, PublicClientApplication, type RedirectRequest } from '@azure/msal-browser'
import { reactive } from 'vue'

export const msalConfig: Configuration = {
  auth: {
    clientId: getAppConfigField('VITE_CLIENT_ID'),
    authority: 'https://login.microsoftonline.com/' + getAppConfigField('VITE_TENANT_ID'),
    // MSAL 5's redirect bridge (redirect.html, src/redirect.ts) receives every sign-in response:
    // popup, silent renewal and the redirect fallback. Entra must list this URI for each origin
    // the site is served from; buildInfrastructure.ps1, setuplocal.ps1 and the PR preview step
    // register it beside the site root.
    redirectUri: `${globalThis.location.origin}/redirect.html`,
    postLogoutRedirectUri: globalThis.location.origin,
  },
  cache: {
    cacheLocation: 'sessionStorage',
  },
}

export const graphScopes: RedirectRequest = {
  scopes: ['openid', 'profile'],
}

export const state = reactive({
  isAuthenticated: false,
  user: null as AccountInfo | null,
})

export const msalInstance = new PublicClientApplication(msalConfig)
