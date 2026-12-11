/**
 * router/index.ts
 *
 * Automatic routes for `./src/pages/*.vue`
 */

// Composables
import { createRouter, createWebHistory } from 'vue-router'
import { setupLayouts } from 'virtual:generated-layouts'
import { handleHotUpdate, routes } from 'vue-router/auto-routes'
import { useAuthStore } from '@/stores/auth'
import { state as msalState } from '@/services/authentication/msalConfig'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: setupLayouts(routes),
})

// In dev, adding or removing a page updates the routes without a full reload.
if (import.meta.hot) {
  handleHotUpdate(router)
}

router.beforeEach(to => {
  if (to.path.startsWith('/admin')) {
    // Before the role is known (a link opened in a new tab) the admin page waits for it itself.
    const authStore = useAuthStore()
    if (authStore.roleResolved && !authStore.isAdmin) return '/'
  }
  if (to.path === '/register' && msalState.isAuthenticated) {
    return '/'
  }
})

// Workaround for https://github.com/vitejs/vite/issues/11804
router.onError((err, to) => {
  if (err?.message?.includes?.('Failed to fetch dynamically imported module')) {
    if (localStorage.getItem('vuetify:dynamic-reload')) {
      console.error('Dynamic import error, reloading page did not fix it', err)
    } else {
      console.log('Reloading page to fix dynamic import error')
      localStorage.setItem('vuetify:dynamic-reload', 'true')
      location.assign(to.fullPath)
    }
  } else {
    console.error(err)
  }
})

router.isReady().then(
  () => localStorage.removeItem('vuetify:dynamic-reload'),
  // a failed first navigation rejects here too, and router.onError above has already handled it
  () => {},
)

export default router
