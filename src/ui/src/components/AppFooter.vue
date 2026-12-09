<template>
  <footer class="app-footer py-0">
    <div class="d-flex flex-column footer-inner">
      <div class="d-flex align-center justify-center w-100 footer-row">
        <a
          class="d-inline-block mx-2 social-link brand-link"
          href="https://cookingcode.com"
          rel="noopener noreferrer"
          target="_blank"
          title="CookingCode"
        >
          <LogoBrand class="brand-logo" />
        </a>

        <a
          v-for="item in visibleItems"
          :key="item.title"
          class="d-inline-block mx-2 social-link"
          :href="item.href"
          rel="noopener noreferrer"
          target="_blank"
          :title="item.title"
        >
          <v-icon
            :icon="item.icon"
            :size="16"
          />
        </a>
      </div>

      <div class="d-flex align-center justify-center w-100 footer-row">
        <div class="text-body-medium text-disabled text-center">
          &copy; {{ (new Date()).getFullYear() }} Cooking Code. Designed by
          <a class="footer-copy-link" href="https://en.wikipedia.org/wiki/Human" rel="noopener noreferrer" target="_blank">Humans</a>
          built by
          <a class="footer-copy-link" href="https://claude.ai/login" rel="noopener noreferrer" target="_blank">Claude</a>
        </div>
      </div>

      <div class="d-flex align-center justify-center w-100 footer-row--secondary">
        <span class="text-body-small text-disabled">{{ version }}</span>
      </div>

      <div class="d-flex align-center justify-center w-100 footer-row--secondary">
        <v-btn class="text-body-small text-disabled cookie-pref-btn" size="x-small" variant="text" @click="openPreferences">
          Cookie preferences
        </v-btn>
      </div>
    </div>
  </footer>
</template>

<script setup lang="ts">
  import { getAppConfigField } from '@/utils/appConfig'
  import { useConsent } from '@/composables/useConsent'
  import LogoBrand from '@/components/LogoBrand.vue'
  import { useAuthStore } from '@/stores/auth'

  const version = __APP_VERSION__
  const apiUrl = getAppConfigField('VITE_API', { defaultValue: '' })
  const items = [
    {
      title: 'GitHub',
      icon: '$mdi-github',
      href: 'https://github.com/sinclapa/ccDiary',
    },
    {
      title: 'Swagger API',
      icon: '$swagger',
      href: apiUrl ? new URL('/swagger', apiUrl).href : '',
      adminOnly: true,
    },
    {
      title: `API ${apiUrl}`,
      icon: '$mdi-api',
      href: apiUrl ? new URL('/', apiUrl).href : '',
      adminOnly: true,
    },
  ]

  // The API's own pages are for whoever looks after the diary, not its readers.
  const authStore = useAuthStore()
  const visibleItems = computed(() => items.filter(item => !item.adminOnly || authStore.isAdmin))

  const { openPreferences } = useConsent()
</script>

<style scoped lang="sass">
  .app-footer
    border-top: 1px solid rgba(var(--v-border-color), var(--v-border-opacity))

  .footer-inner
    max-width: 1100px
    width: 100%
    margin: 0 auto

  .footer-row
    min-height: 28px

  .footer-row--secondary
    min-height: 14px
    padding-bottom: 3px

  .social-link :deep(.v-icon)
    color: rgba(var(--v-theme-on-background), var(--v-disabled-opacity))
    text-decoration: none
    transition: color .2s ease-in-out

    &:hover
      color: rgb(var(--v-theme-primary))

  .brand-logo
    height: 16px
    width: auto

  .brand-link
    display: inline-flex !important
    align-items: center
    opacity: var(--v-disabled-opacity)
    text-decoration: none
    color: rgba(var(--v-theme-on-background), 1)
    transition: opacity .2s ease-in-out, color .2s ease-in-out

    &:hover
      opacity: 1
      color: rgb(var(--v-theme-primary))

  // v-btn uppercases its label and strips the underline. The control was a plain link-styled
  // <button> before it became a v-btn, and it sits in a row of sentence-case footer text —
  // "COOKIE PREFERENCES" reads as a heading rather than the link it is.
  .cookie-pref-btn
    text-transform: none
    letter-spacing: normal
    text-decoration: underline

  .footer-copy-link
    color: rgb(var(--v-theme-primary))
    text-decoration: none

    &:hover
      text-decoration: underline

</style>
