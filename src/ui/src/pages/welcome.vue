<template>
  <v-container max-width="520">
    <v-card v-if="!state.isAuthenticated" id="welcome-sign-in-card" class="pa-2">
      <v-card-title class="text-h5 text-wrap">Accept your invitation</v-card-title>
      <v-card-text class="text-body-1">
        <p class="mb-4">Your request to join ccDiary has been approved.</p>
        <p class="mb-4">
          Sign in with the email address the invitation was sent to. The first time, Microsoft will ask
          you to accept the invitation to ccDiary. Choose <strong>Accept</strong> to continue.
        </p>
        <v-btn
          id="welcome-sign-in"
          block
          color="primary"
          :loading="busy"
          prepend-icon="$mdi-login"
          size="x-large"
          @click="signIn()"
        >
          Sign in
        </v-btn>
      </v-card-text>
    </v-card>

    <v-card v-else-if="checking" class="pa-6 text-center">
      <v-progress-circular color="primary" indeterminate />
    </v-card>

    <v-card v-else-if="authStore.isContributor" id="welcome-done" class="pa-2">
      <v-card-title class="text-h5 text-wrap">You're in</v-card-title>
      <v-card-text class="text-body-1">
        <p class="mb-4">Welcome to ccDiary, {{ state.user?.name || 'and thanks for joining' }}. You can now create and edit diaries.</p>
        <v-btn
          id="welcome-diaries"
          block
          color="primary"
          size="x-large"
          to="/diaries"
        >Go to diaries</v-btn>
      </v-card-text>
    </v-card>

    <v-card v-else id="welcome-no-access" class="pa-2">
      <v-card-title class="text-h5 text-wrap">This account has no access yet</v-card-title>
      <v-card-text class="text-body-1">
        <p class="mb-4">
          You're signed in as <strong>{{ signedInAs }}</strong>, but that isn't the address the invitation was
          sent to. Sign in with the address the invitation email was sent to.
        </p>
        <v-btn
          id="welcome-switch-account"
          block
          color="primary"
          :loading="busy"
          prepend-icon="$mdi-account-switch"
          size="x-large"
          @click="signIn(true)"
        >
          Use another account
        </v-btn>
      </v-card-text>
    </v-card>
  </v-container>
</template>

<script setup lang="ts">
  import { state } from '@/services/authentication/msalConfig'
  import { msalService } from '@/services/authentication/msalService'
  import { useAuthStore } from '@/stores/auth'

  // Where the invitation email lands. Signing in through the tenant accepts the invitation on the
  // way (Microsoft's just-in-time redemption), so the page's one job is to make that button obvious,
  // then say whether it worked.
  const authStore = useAuthStore()
  const { login } = msalService()
  const busy = ref(false)
  const checking = ref(false)

  const signedInAs = computed(() => state.user?.username || state.user?.name || 'this account')

  async function refreshRole () {
    checking.value = true
    try {
      await authStore.fetchAppUser()
    } finally {
      checking.value = false
    }
  }

  async function signIn (selectAccount = false) {
    busy.value = true
    try {
      await login({ selectAccount })
    } finally {
      busy.value = false
    }
  }

  // Whichever sign-in finishes (this page's button, the header's, or one already in place when
  // the page opens), look the role up again: a first sign-in is what grants it.
  watch(() => state.user?.homeAccountId, id => {
    if (id) void refreshRole()
  }, { immediate: true })
</script>
