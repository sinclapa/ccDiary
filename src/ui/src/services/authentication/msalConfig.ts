import { getAppConfigField } from '@/utils/appConfig'
import { type AccountInfo, type Configuration, PublicClientApplication, type RedirectRequest } from '@azure/msal-browser'
import { reactive } from 'vue'

export const msalConfig: Configuration = {
  auth: {
    clientId: getAppConfigField('VITE_CLIENT_ID'),
    authority: 'https://login.microsoftonline.com/' + getAppConfigField('VITE_TENANT_ID'),
    redirectUri: globalThis.location.origin,
    postLogoutRedirectUri: globalThis.location.origin,
  },
  cache: {
    cacheLocation: 'sessionStorage',
  },
  system: {
    // MSAL 5 expects popups and silent iframes to land on a "redirect bridge" page that posts
    // the response back. The app's redirect URI is the site root, as registered in Entra for every
    // environment and PR preview, so this keeps v3's behaviour: the opener polls the popup's URL.
    // Moving to a bridge page means registering a new redirect URI everywhere first.
    enableLegacyPolling: true,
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
