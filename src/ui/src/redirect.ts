/**
 * Entry for redirect.html, MSAL's redirect bridge. Entra sends every sign-in response here:
 * - a popup sign-in or a silent token renewal (iframe) has the response posted back to the
 *   window that started it, which then closes the popup or removes the iframe;
 * - the redirect sign-in (used when popups are blocked) has it stored and the browser sent back
 *   to the page it left, where handleRedirectPromise picks it up.
 */
import { broadcastResponseToMainFrame } from '@azure/msal-browser/redirect-bridge'

export const bridged = broadcastResponseToMainFrame().catch((error: unknown) => {
  // Opened without a sign-in response, e.g. by hand: there is nothing to pass on.
  console.error('Sign-in redirect error:', error)
})
