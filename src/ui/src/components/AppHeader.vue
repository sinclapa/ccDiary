<template>
  <header class="app-header" :style="headerStyle">
    <div class="app-header__bar">
      <router-link class="logo-link ml-4" to="/">
        <span class="logo-cc">cc</span><span class="logo-diary">Diary</span>
      </router-link>

      <span v-if="envBadge" :class="['env-badge', envBadge.class]">{{ envBadge.label }}</span>

      <nav aria-label="Main" class="desktop-nav">
        <v-btn to="/" variant="text">Home</v-btn>
        <v-btn to="/diaries" variant="text">Diaries</v-btn>
        <v-btn v-if="!state.isAuthenticated" to="/register" variant="text">Join</v-btn>
        <v-btn v-if="authStore.isAdmin" to="/admin" variant="text">Admin</v-btn>
      </nav>

      <v-spacer />

      <div v-if="state.isAuthenticated" id="username" class="text-truncate mr-2 d-none d-sm-block" style="min-width: 0">{{ state.user?.name }}</div>
      <v-btn
        id="theme-toggle"
        :aria-label="isDark ? 'Switch to light theme' : 'Switch to dark theme'"
        icon
        @click="toggleTheme"
      >
        <v-icon>{{ themeIcon }}</v-icon>
      </v-btn>
      <v-menu v-if="state.isAuthenticated" location="bottom end" offset="6">
        <template #activator="{ props: menuProps }">
          <v-btn
            id="account-menu"
            v-bind="menuProps"
            :aria-label="`Account menu for ${displayName}`"
            icon
          >
            <v-avatar v-if="initials" class="account-initials" color="primary" size="34">{{ initials }}</v-avatar>
            <v-icon v-else>$mdi-account-circle</v-icon>
          </v-btn>
        </template>
        <v-card class="account-card" max-width="340" min-width="280">
          <div class="d-flex align-center ga-3 pa-4">
            <v-avatar class="account-initials" color="primary" size="44">
              <span v-if="initials">{{ initials }}</span>
              <v-icon v-else>$mdi-account-circle</v-icon>
            </v-avatar>
            <div class="account-identity">
              <div id="account-name" class="text-body-1 font-weight-medium text-truncate">{{ displayName }}</div>
              <div v-if="email" id="account-username" class="text-body-2 text-medium-emphasis text-truncate">{{ email }}</div>
              <v-chip
                v-if="roleLabel"
                id="account-role"
                class="mt-1"
                color="primary"
                size="x-small"
                variant="tonal"
              >{{ roleLabel }}</v-chip>
            </div>
          </div>
          <v-divider />
          <v-list density="comfortable">
            <v-list-item
              id="switch-account"
              prepend-icon="$mdi-account-switch"
              subtitle="Sign in as someone else"
              title="Switch account"
              @click="handleSwitchAccount"
            />
            <v-list-item
              id="logout"
              prepend-icon="$mdi-logout"
              subtitle="You stay on this page"
              title="Sign out"
              @click="handleLogout"
            />
          </v-list>
        </v-card>
      </v-menu>
      <v-btn
        v-else
        id="login"
        aria-label="Log in"
        icon
        @click="handleLogin"
      >
        <v-icon>$mdi-login</v-icon>
      </v-btn>
    </div>

    <nav aria-label="Main (mobile)" class="mobile-nav px-2 pb-1">
      <v-btn size="small" to="/" variant="text">Home</v-btn>
      <v-btn size="small" to="/diaries" variant="text">Diaries</v-btn>
      <v-btn v-if="!state.isAuthenticated" size="small" to="/register" variant="text">Join</v-btn>
      <v-btn v-if="authStore.isAdmin" size="small" to="/admin" variant="text">Admin</v-btn>
    </nav>

    <v-snackbar id="signed-out-notice" v-model="signedOutNotice" location="bottom" timeout="8000">
      You're signed out. Next time you sign in, you'll choose which account to use.
      <template #actions>
        <v-btn color="primary" variant="text" @click="signInFromNotice">Sign in</v-btn>
      </template>
    </v-snackbar>
  </header>
</template>

<script setup lang="ts">
  import { computed, onMounted, onUnmounted, ref } from 'vue'
  import { useDisplay, useTheme } from 'vuetify'
  import { useRouter } from 'vue-router'
  import { msalService } from '@/services/authentication/msalService'
  import { state } from '@/services/authentication/msalConfig'
  import { useApiStatusStore } from '@/stores/apiStatus'
  import { useAuthStore } from '@/stores/auth'
  import { saveTheme } from '@/utils/browserTheme'
  import { getAppConfigField } from '@/utils/appConfig'

  const envBadge = computed(() => {
    const env = getAppConfigField('VITE_ENVIRONMENT').toLowerCase()
    if (env.includes('local')) return { label: env, class: 'env-badge--local' }
    if (env === 'dev') return { label: 'dev', class: 'env-badge--dev' }
    if (env === 'staging') return { label: 'staging', class: 'env-badge--staging' }
    return null
  })

  const router = useRouter()
  const theme = useTheme()
  const { mobile } = useDisplay()
  const isDark = computed(() => theme.global.name.value === 'dark')
  const themeIcon = computed(() => isDark.value ? '$mdi-weather-sunny' : '$mdi-weather-night')

  const toggleTheme = () => {
    const next = isDark.value ? 'light' : 'dark'
    // Vuetify 4 returns a promise that settles when a page transition ends; with none, the theme
    // has already changed, so there is nothing to wait for.
    void theme.change(next)
    saveTheme(next)
  }

  const headerHidden = ref(false)
  let lastScrollY = 0

  function onScroll () {
    if (window.innerWidth > 640) { headerHidden.value = false; return }
    const y = window.scrollY
    headerHidden.value = y > lastScrollY && y > 80
    lastScrollY = y
  }

  // backdrop-filter is on ::before (not the header itself) to avoid breaking
  // position:fixed in Chrome when backdrop-filter is on the fixed element directly.
  // No transform on desktop — applying transform:translateY(0) also breaks fixed positioning.
  const headerStyle = computed(() => {
    const style: Record<string, string> = {
      background: 'rgba(var(--v-theme-background), 0.75)',
    }
    if (mobile.value) {
      style.transition = 'transform 0.3s ease'
      if (headerHidden.value) {
        style.transform = 'translateY(-110%)'
      }
    }
    return style
  })

  const authStore = useAuthStore()
  const apiStatus = useApiStatusStore()
  const { initializeInstance, login, logout, handleRedirect, registerAuthorizationHeaderInterceptor } = msalService()

  // The role lookup runs while the API may still be starting. When it could not be reached,
  // retry as soon as the API answers again — otherwise a user who arrived during a cold
  // start keeps a header with no contributor or admin actions in it until they reload.
  watch(() => apiStatus.recoveryCount, async () => {
    if (authStore.appUserUnavailable && state.isAuthenticated) {
      await authStore.fetchAppUser()
    }
  })

  // A personal Microsoft account's token carries no preferred_username, so MSAL has no username
  // for it; the app's own record of the user has the address it was invited at.
  const email = computed(() => state.user?.username || authStore.appUser?.email || '')

  const displayName = computed(() => state.user?.name || email.value || 'you')

  /** One or two letters for the account button: first and last word of the name. */
  const initials = computed(() => {
    const words = (state.user?.name ?? '').trim().split(/\s+/).filter(Boolean)
    if (words.length === 0) return ''
    const first = words[0]!.charAt(0)
    const last = words.length > 1 ? words.at(-1)!.charAt(0) : ''
    return (first + last).toUpperCase()
  })

  const roleLabel = computed(() => {
    if (authStore.isAdmin) return 'Admin'
    if (authStore.isContributor) return 'Contributor'
    return ''
  })

  const signedOutNotice = ref(false)

  const handleLogin = async () => {
    await login()
    if (state.isAuthenticated) {
      await authStore.fetchAppUser()
      if (router.currentRoute.value.path === '/register') {
        await router.replace('/')
      }
    }
  }

  // Another account may hold a different role, or none, so its role is looked up afresh and the
  // admin pages are left if it is not an admin. Cancelling the picker, or choosing the account
  // already in use, changes nothing.
  const handleSwitchAccount = async () => {
    const previous = state.user?.homeAccountId
    const account = await login({ selectAccount: true })
    if (!account || account.homeAccountId === previous) return
    authStore.clearAppUser()
    await authStore.fetchAppUser()
    if (router.currentRoute.value.path.startsWith('/admin') && !authStore.isAdmin) {
      await router.replace('/')
    }
  }

  const handleLogout = async () => {
    authStore.setSignedOut()
    if (router.currentRoute.value.path.startsWith('/admin')) {
      await router.replace('/')
    }
    await logout()
    signedOutNotice.value = !state.isAuthenticated
  }

  const signInFromNotice = async () => {
    signedOutNotice.value = false
    await handleLogin()
  }

  const initialize = async () => {
    try {
      await initializeInstance()
    } catch (error) {
      console.log('Initialization error', error)
    }
  }

  onMounted(async () => {
    window.addEventListener('scroll', onScroll, { passive: true })
    await initialize()
    const redirectPath = await handleRedirect()
    const destination = redirectPath === '/register' ? '/' : redirectPath
    if (destination) await router.replace(destination)
    registerAuthorizationHeaderInterceptor()
    if (state.isAuthenticated) {
      await authStore.fetchAppUser()
    } else {
      authStore.setSignedOut()
    }
  })

  onUnmounted(() => {
    window.removeEventListener('scroll', onScroll)
  })
</script>

<style scoped>
.app-header {
  position: fixed;
  top: 0;
  left: 0;
  right: 0;
  z-index: 1000;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}

/* Blur via ::before so backdrop-filter is NOT on the fixed element itself,
   avoiding the Chrome bug where backdrop-filter on position:fixed breaks stickiness. */
.app-header::before {
  content: '';
  position: absolute;
  inset: 0;
  z-index: -1;
  -webkit-backdrop-filter: blur(16px) saturate(180%);
  backdrop-filter: blur(16px) saturate(180%);
  pointer-events: none;
}

.app-header__bar {
  position: relative;
  display: flex;
  align-items: center;
  width: 100%;
  max-width: 1100px;
  height: var(--cc-header-height);
  box-sizing: border-box;
  padding-right: 8px;
  margin: 0 auto;
}

.logo-link {
  text-decoration: none;
  display: flex;
  align-items: center;
  font-size: 1.25rem;
  font-weight: 700;
  flex-shrink: 0;
}

.logo-cc {
  color: rgb(var(--v-theme-on-background));
}

.logo-diary {
  color: rgb(var(--v-theme-primary));
}

/* Desktop nav: absolutely centred in the bar so logo and controls stay at edges */
.desktop-nav {
  position: absolute;
  left: 50%;
  top: 50%;
  transform: translate(-50%, -50%);
  display: flex;
  align-items: center;
}

/* Active route item — orange text, keep default grey background tint */
.desktop-nav :deep(.v-btn--active),
.mobile-nav :deep(.v-btn--active) {
  color: rgb(var(--v-theme-primary)) !important;
}

/* Mobile nav: hidden by default, visible on mobile */
.mobile-nav {
  display: none;
}

.account-initials {
  color: #fff;
  font-size: 0.875rem;
  font-weight: 700;
}

.account-identity {
  min-width: 0;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
}

.env-badge {
  padding: 0.3rem 0.8rem;
  border-radius: 4px;
  font-size: 0.8rem;
  font-family: monospace;
  font-weight: 500;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  border: 1px solid;
  margin-left: 12px;
  flex-shrink: 0;
}

.env-badge--local   { --env-c: 6, 182, 212; }
.env-badge--dev     { --env-c: 245, 158, 11; }
.env-badge--staging { --env-c: 251, 146, 60; }

.env-badge--local,
.env-badge--dev,
.env-badge--staging {
  color: rgb(var(--env-c));
  border-color: rgba(var(--env-c), 0.35);
  background: rgba(var(--env-c), 0.12);
}

@media (max-width: 599px) {
  .desktop-nav {
    display: none;
  }

  .mobile-nav {
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 0.25rem;
    height: 40px;
  }
}
</style>
