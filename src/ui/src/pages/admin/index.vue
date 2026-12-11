<template>
  <v-container>
    <h1 class="text-headline-small mb-4">Access Requests</h1>
    <v-text-field
      id="request-search"
      v-model="search"
      aria-label="Search requests by name or email"
      class="request-search mb-2"
      clearable
      density="compact"
      hide-details
      label="Search name or email"
      prepend-inner-icon="$mdi-magnify"
      variant="outlined"
    />
    <v-progress-linear v-if="loading" color="primary" height="2" indeterminate />
    <v-tabs v-model="tab" color="primary">
      <v-tab value="pending">Pending</v-tab>
      <v-tab value="approved">Approved</v-tab>
      <v-tab value="declined">Declined</v-tab>
    </v-tabs>
    <v-tabs-window v-model="tab">
      <v-tabs-window-item value="pending">
        <div v-if="pendingRequests.length > 0" class="bulk-bar d-flex flex-wrap align-center ga-2 my-3">
          <span id="selection-count" class="text-body-medium mr-2">{{ selectedPending.length }} selected</span>
          <v-btn
            id="bulk-approve"
            color="success"
            :disabled="selectedPending.length === 0 || bulkBusy"
            size="small"
            variant="tonal"
            @click="askBulk('approve')"
          >
            Approve selected
          </v-btn>
          <v-btn
            id="bulk-decline"
            color="error"
            :disabled="selectedPending.length === 0 || bulkBusy"
            size="small"
            variant="tonal"
            @click="askBulk('decline')"
          >
            Decline selected
          </v-btn>
        </div>
        <v-data-table
          v-model="selected"
          :headers="pendingHeaders"
          item-value="accessRequestId"
          :items="pendingRequests"
          :no-data-text="search ? 'No pending requests match your search' : 'No pending access requests'"
          show-select
        >
          <template #item.requestedAt="{ item }">
            {{ formatDateTime(item.requestedAt) }}
          </template>
          <template #item.actions="{ item }">
            <div class="d-flex gap-2">
              <v-btn
                :id="item.accessRequestId + '_approve'"
                color="success"
                :disabled="bulkBusy"
                :loading="processingId === item.accessRequestId"
                size="small"
                variant="tonal"
                @click="approve(item)"
              >
                Approve
              </v-btn>
              <v-btn
                :id="item.accessRequestId + '_decline'"
                color="error"
                :disabled="bulkBusy"
                :loading="processingId === item.accessRequestId"
                size="small"
                variant="tonal"
                @click="decline(item)"
              >
                Decline
              </v-btn>
            </div>
          </template>
        </v-data-table>
      </v-tabs-window-item>

      <v-tabs-window-item value="approved">
        <v-data-table
          :headers="approvedHeaders"
          :items="approvedRequests"
          :no-data-text="search ? 'No approved requests match your search' : 'No approved access requests'"
        >
          <template #item.requestedAt="{ item }">
            {{ formatDateTime(item.requestedAt) }}
          </template>
          <template #item.processedAt="{ item }">
            {{ item.processedAt ? formatDateTime(item.processedAt) : '—' }}
          </template>
          <template #item.actions="{ item }">
            <div class="d-flex gap-2 align-center">
              <v-btn
                :id="item.accessRequestId + '_resend'"
                color="primary"
                :loading="processingId === item.accessRequestId"
                size="small"
                variant="tonal"
                @click="resend(item)"
              >
                Resend Email
              </v-btn>
              <div class="copy-wrap">
                <v-btn
                  :id="item.accessRequestId + '_copy'"
                  :disabled="!item.inviteRedeemUrl"
                  icon
                  size="small"
                  variant="text"
                  @click="item.inviteRedeemUrl && copyLink(item.inviteRedeemUrl)"
                >
                  <v-icon>$mdi-content-copy</v-icon>
                </v-btn>
                <span class="copy-tooltip">
                  {{ item.inviteRedeemUrl ? 'Copy invitation link' : 'No invitation link available' }}
                </span>
              </div>
              <div class="copy-wrap">
                <v-btn
                  :id="item.accessRequestId + '_delete'"
                  color="primary"
                  icon
                  :loading="processingId === item.accessRequestId"
                  size="small"
                  variant="text"
                  @click="deleteEntry(item)"
                >
                  <v-icon>$mdi-delete</v-icon>
                </v-btn>
                <span class="copy-tooltip">Delete record</span>
              </div>
            </div>
          </template>
        </v-data-table>
      </v-tabs-window-item>

      <v-tabs-window-item value="declined">
        <v-data-table
          :headers="declinedHeaders"
          :items="declinedRequests"
          :no-data-text="search ? 'No declined requests match your search' : 'No declined access requests'"
        >
          <template #item.requestedAt="{ item }">
            {{ formatDateTime(item.requestedAt) }}
          </template>
          <template #item.processedAt="{ item }">
            {{ item.processedAt ? formatDateTime(item.processedAt) : '—' }}
          </template>
          <template #item.actions="{ item }">
            <div class="copy-wrap">
              <v-btn
                :id="item.accessRequestId + '_delete'"
                color="primary"
                icon
                :loading="processingId === item.accessRequestId"
                size="small"
                variant="text"
                @click="deleteEntry(item)"
              >
                <v-icon>$mdi-delete</v-icon>
              </v-btn>
              <span class="copy-tooltip">Delete record</span>
            </div>
          </template>
        </v-data-table>
      </v-tabs-window-item>
    </v-tabs-window>

    <v-dialog v-model="confirmOpen" max-height="90dvh" max-width="480" scrollable>
      <v-card id="bulk-confirm">
        <v-card-title class="text-wrap">{{ confirmTitle }}</v-card-title>
        <v-card-text>
          <p class="mb-3">{{ confirmDetail }}</p>
          <ul class="bulk-list">
            <li v-for="r in bulkTargets" :key="r.accessRequestId">
              {{ r.displayName }} <span class="text-medium-emphasis">({{ r.email }})</span>
            </li>
          </ul>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn id="bulk-cancel" :disabled="bulkBusy" variant="text" @click="confirmOpen = false">Cancel</v-btn>
          <v-btn
            id="bulk-confirm-button"
            :color="bulkAction === 'approve' ? 'success' : 'error'"
            :loading="bulkBusy"
            variant="flat"
            @click="runBulk"
          >
            {{ bulkAction === 'approve' ? 'Approve' : 'Decline' }} {{ bulkTargets.length }}
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-alert
      v-if="feedbackMessage"
      class="mt-4"
      closable
      :type="feedbackType"
      @click:close="clearFeedback"
    >
      {{ feedbackMessage }}
      <div v-if="redeemUrl" class="mt-2">
        <span class="text-body-medium">Invitation link (share if email doesn't arrive):</span>
        <a class="d-block text-body-medium text-truncate" :href="redeemUrl" rel="noopener" target="_blank">{{ redeemUrl }}</a>
      </div>
    </v-alert>
  </v-container>
</template>

<script setup lang="ts">
  import { computed, onMounted, ref, watch } from 'vue'
  import type { AccessRequest } from '@/services/models/accessRequest'
  import { approveRequest, declineRequest, deleteRequest, getAllRequests, resendInvitation } from '@/services/modules/adminService'

  const loading = ref(false)
  const requests = ref<AccessRequest[]>([])
  const tab = ref('pending')
  const processingId = ref<string | null>(null)
  const feedbackMessage = ref('')
  const feedbackType = ref<'success' | 'error'>('success')
  const redeemUrl = ref<string | null>(null)
  const search = ref<string | null>('')
  const selected = ref<string[]>([])
  const confirmOpen = ref(false)
  const bulkAction = ref<'approve' | 'decline'>('approve')
  const bulkTargets = ref<AccessRequest[]>([])
  const bulkBusy = ref(false)

  /** The request's date and time in the viewer's own time zone; the API sends UTC. */
  function formatDateTime (iso: string) {
    return new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
  }

  function matchesSearch (r: AccessRequest) {
    const term = (search.value ?? '').trim().toLowerCase()
    return term === '' || r.displayName.toLowerCase().includes(term) || r.email.toLowerCase().includes(term)
  }

  function byDates (a: AccessRequest, b: AccessRequest) {
    const byRequested = b.requestedAt.localeCompare(a.requestedAt)
    if (byRequested !== 0) return byRequested
    return (b.processedAt ?? '').localeCompare(a.processedAt ?? '')
  }

  const visible = computed(() => requests.value.filter(matchesSearch))
  const pendingRequests = computed(() => visible.value.filter(r => r.status === 'pending'))
  const approvedRequests = computed(() => visible.value.filter(r => r.status === 'approved').sort(byDates))
  const declinedRequests = computed(() => visible.value.filter(r => r.status === 'declined').sort(byDates))

  // Only what is selected and still on screen: a search can hide rows that stay ticked, and
  // a bulk action must never reach someone the admin cannot see.
  const selectedPending = computed(() => pendingRequests.value.filter(r => selected.value.includes(r.accessRequestId)))

  const plural = (n: number) => n === 1 ? 'request' : 'requests'

  const confirmTitle = computed(() =>
    `${bulkAction.value === 'approve' ? 'Approve' : 'Decline'} ${bulkTargets.value.length} ${plural(bulkTargets.value.length)}?`)

  const confirmDetail = computed(() => bulkAction.value === 'approve'
    ? 'Each person below will be sent an invitation to join.'
    : 'These requests will move to Declined. No email is sent.')

  const pendingHeaders = [
    { title: 'Name', value: 'displayName' },
    { title: 'Email', value: 'email' },
    { title: 'Requested', value: 'requestedAt' },
    { title: 'Actions', value: 'actions', sortable: false },
  ]

  const approvedHeaders = [
    { title: 'Name', value: 'displayName' },
    { title: 'Email', value: 'email' },
    { title: 'Requested', value: 'requestedAt' },
    { title: 'Approved', value: 'processedAt' },
    { title: 'Actions', value: 'actions', sortable: false },
  ]

  const declinedHeaders = [
    { title: 'Name', value: 'displayName' },
    { title: 'Email', value: 'email' },
    { title: 'Requested', value: 'requestedAt' },
    { title: 'Declined', value: 'processedAt' },
    { title: 'Actions', value: 'actions', sortable: false },
  ]

  async function load () {
    loading.value = true
    try {
      requests.value = await getAllRequests()
      const pendingIds = new Set(requests.value.filter(r => r.status === 'pending').map(r => r.accessRequestId))
      selected.value = selected.value.filter(id => pendingIds.has(id))
    } finally {
      loading.value = false
    }
  }

  function askBulk (action: 'approve' | 'decline') {
    bulkAction.value = action
    bulkTargets.value = [...selectedPending.value]
    confirmOpen.value = true
  }

  // One at a time: each approval sends an Entra invitation, and the API is not asked to
  // absorb a burst of them.
  async function runBulk () {
    const action = bulkAction.value
    bulkBusy.value = true
    clearFeedback()
    const failed: AccessRequest[] = []
    let invited = 0
    for (const item of bulkTargets.value) {
      let ok: boolean
      if (action === 'approve') {
        const result = await approveRequest(item.accessRequestId)
        ok = result.ok
        if (result.redeemUrl) invited++
      } else {
        ok = await declineRequest(item.accessRequestId)
      }
      if (!ok) failed.push(item)
    }
    const done = bulkTargets.value.length - failed.length
    bulkBusy.value = false
    confirmOpen.value = false
    selected.value = []

    const verb = action === 'approve' ? 'approved' : 'declined'
    if (failed.length === 0) {
      feedbackType.value = 'success'
      feedbackMessage.value = action === 'approve' && invited > 0
        ? `${done} ${plural(done)} approved. Invitation emails have been sent.`
        : `${done} ${plural(done)} ${verb}.`
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = `${done} ${plural(done)} ${verb}. Could not ${action}: ${failed.map(r => r.displayName).join(', ')}. Please try again.`
    }
    await load()
  }

  function clearFeedback () {
    feedbackMessage.value = ''
    redeemUrl.value = null
  }

  async function approve (item: AccessRequest) {
    processingId.value = item.accessRequestId
    const result = await approveRequest(item.accessRequestId)
    processingId.value = null
    if (result.ok) {
      redeemUrl.value = result.redeemUrl
      feedbackType.value = 'success'
      feedbackMessage.value = result.redeemUrl
        ? `${item.displayName} has been approved. An invitation email has been sent.`
        : `${item.displayName} has been approved.`
      await load()
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = 'Failed to approve request. Please try again.'
    }
  }

  async function decline (item: AccessRequest) {
    processingId.value = item.accessRequestId
    const ok = await declineRequest(item.accessRequestId)
    processingId.value = null
    if (ok) {
      feedbackType.value = 'success'
      feedbackMessage.value = `${item.displayName}'s request has been declined.`
      await load()
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = 'Failed to decline request. Please try again.'
    }
  }

  async function resend (item: AccessRequest) {
    processingId.value = item.accessRequestId
    const result = await resendInvitation(item.accessRequestId)
    processingId.value = null
    if (result.ok) {
      redeemUrl.value = result.redeemUrl
      feedbackType.value = 'success'
      feedbackMessage.value = `Invitation email resent to ${item.displayName}.`
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = 'Failed to resend invitation. The invitation link may no longer be available.'
    }
  }

  async function deleteEntry (item: AccessRequest) {
    processingId.value = item.accessRequestId
    const ok = await deleteRequest(item.accessRequestId)
    processingId.value = null
    if (ok) {
      feedbackType.value = 'success'
      feedbackMessage.value = `${item.displayName}'s record has been deleted.`
      await load()
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = 'Failed to delete record. Please try again.'
    }
  }

  function copyLink (url: string) {
    void navigator.clipboard.writeText(url)
  }

  watch(tab, clearFeedback)

  onMounted(load)
</script>

<style scoped>
.request-search {
  max-width: 420px;
}

.bulk-list {
  padding-left: 1.25rem;
}

.copy-wrap {
  position: relative;
  display: inline-flex;
}

.copy-tooltip {
  position: absolute;
  bottom: calc(100% + 6px);
  left: 50%;
  transform: translateX(-50%);
  background: rgb(var(--v-theme-primary));
  color: #fff;
  font-size: 0.72rem;
  white-space: nowrap;
  padding: 3px 8px;
  border-radius: 4px;
  pointer-events: none;
  opacity: 0;
  transition: opacity 0.15s ease;
  z-index: 100;
}

.copy-wrap:hover .copy-tooltip {
  opacity: 1;
}
</style>
