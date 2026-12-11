<template>
  <v-container v-if="authStore.isAdmin">
    <h1 class="text-headline-small mb-4">Admin</h1>
    <v-tabs v-model="tab" color="primary">
      <v-tab value="pending">Pending</v-tab>
      <v-tab value="approved">Approved</v-tab>
      <v-tab value="declined">Declined</v-tab>
      <v-tab value="users">Users</v-tab>
    </v-tabs>
    <v-progress-linear v-if="loading" color="primary" height="2" indeterminate />
    <!-- One search per tab, under the tabs, so it plainly belongs to the list below it. -->
    <v-text-field
      id="request-search"
      v-model="search"
      :aria-label="searchLabel"
      class="request-search mt-4 mb-2"
      clearable
      density="compact"
      hide-details
      :label="searchLabel"
      prepend-inner-icon="$mdi-magnify"
      variant="outlined"
    />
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
          v-model:sort-by="pendingSort"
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
        <p id="approved-delete-hint" class="text-body-small text-medium-emphasis mt-2">{{ deleteHint.approved }}</p>
        <div v-if="approvedRequests.length > 0" class="bulk-bar d-flex flex-wrap align-center ga-2 my-3">
          <span id="approved-selection-count" class="text-body-medium mr-2">{{ selectedApprovedRows.length }} selected</span>
          <v-btn
            id="bulk-delete-approved"
            color="error"
            :disabled="selectedApprovedRows.length === 0 || bulkBusy"
            size="small"
            variant="tonal"
            @click="askBulkDelete('approved')"
          >
            Delete selected
          </v-btn>
        </div>
        <v-data-table
          v-model="selectedApproved"
          v-model:sort-by="approvedSort"
          :headers="approvedHeaders"
          item-value="accessRequestId"
          :items="approvedRequests"
          :no-data-text="search ? 'No approved requests match your search' : 'No approved access requests'"
          show-select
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
                  :disabled="bulkBusy"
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
        <p id="declined-delete-hint" class="text-body-small text-medium-emphasis mt-2">{{ deleteHint.declined }}</p>
        <div v-if="declinedRequests.length > 0" class="bulk-bar d-flex flex-wrap align-center ga-2 my-3">
          <span id="declined-selection-count" class="text-body-medium mr-2">{{ selectedDeclinedRows.length }} selected</span>
          <v-btn
            id="bulk-delete-declined"
            color="error"
            :disabled="selectedDeclinedRows.length === 0 || bulkBusy"
            size="small"
            variant="tonal"
            @click="askBulkDelete('declined')"
          >
            Delete selected
          </v-btn>
        </div>
        <v-data-table
          v-model="selectedDeclined"
          v-model:sort-by="declinedSort"
          :headers="declinedHeaders"
          item-value="accessRequestId"
          :items="declinedRequests"
          :no-data-text="search ? 'No declined requests match your search' : 'No declined access requests'"
          show-select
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
                :disabled="bulkBusy"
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
      <v-tabs-window-item value="users">
        <v-data-table
          v-model:sort-by="userSort"
          :headers="userHeaders"
          item-value="userId"
          :items="visibleUsers"
          :no-data-text="search ? 'No users match your search' : 'No users'"
        >
          <template #item.displayName="{ item }">
            {{ item.displayName }}<span v-if="isSelf(item)" class="text-medium-emphasis"> (you)</span>
          </template>
          <template #item.role="{ item }">
            <v-chip
              :color="item.role === 'diary-admin' ? 'primary' : undefined"
              size="small"
              variant="tonal"
            >
              {{ roleLabel(item.role) }}
            </v-chip>
          </template>
          <template #item.createdAt="{ item }">
            {{ item.createdAt ? formatDateTime(item.createdAt) : '—' }}
          </template>
          <template #item.actions="{ item }">
            <div class="d-flex gap-2">
              <v-btn
                :id="item.userId + '_role'"
                color="primary"
                :disabled="isSelf(item)"
                :loading="busyUserId === item.userId"
                size="small"
                variant="tonal"
                @click="askRole(item)"
              >
                {{ item.role === 'diary-admin' ? 'Make contributor' : 'Make admin' }}
              </v-btn>
              <v-btn
                :id="item.userId + '_remove'"
                color="error"
                :disabled="isSelf(item)"
                :loading="busyUserId === item.userId"
                size="small"
                variant="tonal"
                @click="askRemove(item)"
              >
                Remove
              </v-btn>
            </div>
          </template>
        </v-data-table>
        <p class="text-body-small text-medium-emphasis mt-2">
          You cannot change your own role or remove yourself, so there is always an admin.
        </p>
      </v-tabs-window-item>
    </v-tabs-window>

    <v-dialog v-model="confirmOpen" max-height="90dvh" max-width="480" scrollable>
      <v-card v-if="confirmation" id="confirm-dialog">
        <v-card-title class="text-wrap">{{ confirmation.title }}</v-card-title>
        <v-card-text>{{ confirmation.detail }}</v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn id="confirm-cancel" :disabled="confirmBusy" variant="text" @click="confirmOpen = false">Cancel</v-btn>
          <v-btn
            id="confirm-ok"
            :color="confirmation.color"
            :loading="confirmBusy"
            variant="flat"
            @click="runConfirmation"
          >
            {{ confirmation.confirmLabel }}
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
  <!-- Opened straight from a link, the page arrives before the role is known. -->
  <v-container v-else id="admin-checking">
    <v-progress-linear color="primary" height="2" indeterminate />
  </v-container>
</template>

<script setup lang="ts">
  import { computed, reactive, ref, watch } from 'vue'
  import { useRoute, useRouter } from 'vue-router'
  import type { AccessRequest } from '@/services/models/accessRequest'
  import type { AppUser, AppUserRole } from '@/services/models/appUser'
  import {
    approveRequest,
    declineRequest,
    deleteRequest,
    type EntraAccountOutcome,
    getAllRequests,
    getUsers,
    removeUser,
    resendInvitation,
    setUserRole,
  } from '@/services/modules/adminService'
  import { useAuthStore } from '@/stores/auth'

  const loading = ref(false)
  const requests = ref<AccessRequest[]>([])
  const processingId = ref<string | null>(null)
  const feedbackMessage = ref('')
  const feedbackType = ref<'success' | 'warning' | 'error'>('success')
  const redeemUrl = ref<string | null>(null)
  type Tab = 'pending' | 'approved' | 'declined' | 'users'
  const tabs: readonly Tab[] = ['pending', 'approved', 'declined', 'users']
  const isTab = (value: unknown): value is Tab => tabs.includes(value as Tab)

  // Each tab has its own address (/admin/users and so on), so a link or a reload opens the same
  // tab and the back button steps between tabs. Plain /admin is the pending tab.
  const route = useRoute('/admin/[[tab]]')
  const router = useRouter()
  const routeTab = (): Tab => {
    const value = route.params.tab
    return isTab(value) ? value : 'pending'
  }
  const tab = ref<Tab>(routeTab())
  watch(() => route.params.tab, value => {
    if (value !== undefined && value !== '' && !isTab(value)) {
      void router.replace('/admin')
      return
    }
    tab.value = routeTab()
  }, { immediate: true })
  watch(tab, value => {
    if (value !== routeTab()) void router.push(`/admin/${value}`)
  })

  // Each tab keeps its own search: one term carried across tabs read as if the users list were
  // being searched for access requests.
  const searches = reactive<Record<Tab, string | null>>({ pending: '', approved: '', declined: '', users: '' })
  const search = computed({
    get: () => searches[tab.value] ?? '',
    set: (value: string | null) => {
      searches[tab.value] = value
    },
  })
  const searchLabel = computed(() => tab.value === 'users'
    ? 'Search users by name or email'
    : `Search ${tab.value} requests by name or email`)

  const selected = ref<string[]>([])
  const selectedApproved = ref<string[]>([])
  const selectedDeclined = ref<string[]>([])

  type SortItem = { key: string, order: 'asc' | 'desc' }
  const pendingSort = ref<SortItem[]>([{ key: 'requestedAt', order: 'asc' }])
  const approvedSort = ref<SortItem[]>([{ key: 'processedAt', order: 'desc' }])
  const declinedSort = ref<SortItem[]>([{ key: 'processedAt', order: 'desc' }])
  const userSort = ref<SortItem[]>([{ key: 'displayName', order: 'asc' }])

  /** What deleting a record does, shown above each list and again in the confirmation. */
  const deleteHint = {
    approved: 'Deleting an approved request removes only the record. Anyone who has already signed in keeps their access (remove them on the Users tab). Someone who has not signed in yet will no longer be let in automatically when they do.',
    declined: 'Deleting a declined request removes only the record. Declined people can already ask again, so this just tidies the list.',
  }
  const users = ref<AppUser[]>([])
  const busyUserId = ref<string | null>(null)
  const authStore = useAuthStore()

  /** What the confirmation dialog asks, and what happens when the admin agrees. */
  interface Confirmation {
    title: string
    detail: string
    confirmLabel: string
    color: string
    run: () => Promise<void>
  }

  const confirmOpen = ref(false)
  const confirmation = ref<Confirmation | null>(null)
  const confirmBusy = ref(false)
  const bulkBusy = computed(() => confirmBusy.value && tab.value !== 'users')

  function ask (c: Confirmation) {
    confirmation.value = c
    confirmOpen.value = true
  }

  async function runConfirmation () {
    if (!confirmation.value) return
    confirmBusy.value = true
    try {
      await confirmation.value.run()
    } finally {
      confirmBusy.value = false
      confirmOpen.value = false
    }
  }

  /** The request's date and time in the viewer's own time zone; the API sends UTC. */
  function formatDateTime (iso: string) {
    return new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
  }

  function matchesSearch (r: { displayName: string, email: string }, rawTerm: string | null) {
    const term = (rawTerm ?? '').trim().toLowerCase()
    return term === '' || r.displayName.toLowerCase().includes(term) || r.email.toLowerCase().includes(term)
  }

  function byDates (a: AccessRequest, b: AccessRequest) {
    const byRequested = b.requestedAt.localeCompare(a.requestedAt)
    if (byRequested !== 0) return byRequested
    return (b.processedAt ?? '').localeCompare(a.processedAt ?? '')
  }

  const visible = computed(() => requests.value.filter(r => {
    const term = searches[r.status as Tab] ?? ''
    return matchesSearch(r, term)
  }))
  const pendingRequests = computed(() => visible.value.filter(r => r.status === 'pending'))
  const approvedRequests = computed(() => visible.value.filter(r => r.status === 'approved').sort(byDates))
  const declinedRequests = computed(() => visible.value.filter(r => r.status === 'declined').sort(byDates))
  const selectedApprovedRows = computed(() => approvedRequests.value.filter(r => selectedApproved.value.includes(r.accessRequestId)))
  const selectedDeclinedRows = computed(() => declinedRequests.value.filter(r => selectedDeclined.value.includes(r.accessRequestId)))

  // Only what is selected and still on screen: a search can hide rows that stay ticked, and
  // a bulk action must never reach someone the admin cannot see.
  const selectedPending = computed(() => pendingRequests.value.filter(r => selected.value.includes(r.accessRequestId)))

  const plural = (n: number) => n === 1 ? 'request' : 'requests'

  const visibleUsers = computed(() => users.value.filter(u => matchesSearch(u, searches.users)))

  const userHeaders = [
    { title: 'Name', key: 'displayName', sortable: true },
    { title: 'Email', key: 'email', sortable: true },
    { title: 'Role', key: 'role', sortable: true },
    { title: 'Joined', key: 'createdAt', sortable: true },
    { title: 'Actions', key: 'actions', sortable: false },
  ]

  const roleLabel = (role: AppUserRole) => role === 'diary-admin' ? 'Admin' : 'Contributor'

  const isSelf = (user: AppUser) => user.userId === authStore.appUser?.userId

  const pendingHeaders = [
    { title: 'Name', key: 'displayName', sortable: true },
    { title: 'Email', key: 'email', sortable: true },
    { title: 'Requested', key: 'requestedAt', sortable: true },
    { title: 'Actions', key: 'actions', sortable: false },
  ]

  const approvedHeaders = [
    { title: 'Name', key: 'displayName', sortable: true },
    { title: 'Email', key: 'email', sortable: true },
    { title: 'Requested', key: 'requestedAt', sortable: true },
    { title: 'Approved', key: 'processedAt', sortable: true },
    { title: 'Actions', key: 'actions', sortable: false },
  ]

  const declinedHeaders = [
    { title: 'Name', key: 'displayName', sortable: true },
    { title: 'Email', key: 'email', sortable: true },
    { title: 'Requested', key: 'requestedAt', sortable: true },
    { title: 'Declined', key: 'processedAt', sortable: true },
    { title: 'Actions', key: 'actions', sortable: false },
  ]

  async function load () {
    loading.value = true
    try {
      const [loadedRequests, loadedUsers] = await Promise.all([getAllRequests(), getUsers()])
      requests.value = loadedRequests
      users.value = loadedUsers
      const idsOf = (status: string) => new Set(requests.value.filter(r => r.status === status).map(r => r.accessRequestId))
      const pendingIds = idsOf('pending')
      const approvedIds = idsOf('approved')
      const declinedIds = idsOf('declined')
      selected.value = selected.value.filter(id => pendingIds.has(id))
      selectedApproved.value = selectedApproved.value.filter(id => approvedIds.has(id))
      selectedDeclined.value = selectedDeclined.value.filter(id => declinedIds.has(id))
    } finally {
      loading.value = false
    }
  }

  function askBulk (action: 'approve' | 'decline') {
    const targets = [...selectedPending.value]
    const n = targets.length
    ask({
      title: `${action === 'approve' ? 'Approve' : 'Decline'} ${n} ${plural(n)}?`,
      detail: action === 'approve'
        ? 'An invitation to join will be emailed to each of them.'
        : 'They will move to Declined. No email is sent.',
      confirmLabel: `${action === 'approve' ? 'Approve' : 'Decline'} ${n}`,
      color: action === 'approve' ? 'success' : 'error',
      run: () => runBulk(action, targets),
    })
  }

  // One at a time: each approval sends an Entra invitation, and the API is not asked to
  // absorb a burst of them.
  async function runBulk (action: 'approve' | 'decline', targets: AccessRequest[]) {
    clearFeedback()
    const failed: AccessRequest[] = []
    let invited = 0
    for (const item of targets) {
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
    const done = targets.length - failed.length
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

  function askBulkDelete (status: 'approved' | 'declined') {
    const targets = [...(status === 'approved' ? selectedApprovedRows.value : selectedDeclinedRows.value)]
    const n = targets.length
    ask({
      title: `Delete ${n} ${status} ${plural(n)}?`,
      detail: deleteHint[status],
      confirmLabel: `Delete ${n}`,
      color: 'error',
      run: () => runBulkDelete(status, targets),
    })
  }

  async function runBulkDelete (status: 'approved' | 'declined', targets: AccessRequest[]) {
    clearFeedback()
    const failed: AccessRequest[] = []
    for (const item of targets) {
      if (!await deleteRequest(item.accessRequestId)) failed.push(item)
    }
    const done = targets.length - failed.length
    if (status === 'approved') selectedApproved.value = []
    else selectedDeclined.value = []

    if (failed.length === 0) {
      feedbackType.value = 'success'
      feedbackMessage.value = `${done} ${plural(done)} deleted.`
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = `${done} ${plural(done)} deleted. Could not delete: ${failed.map(r => r.displayName).join(', ')}. Please try again.`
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

  function askRole (user: AppUser) {
    const toAdmin = user.role !== 'diary-admin'
    ask({
      title: toAdmin ? `Make ${user.displayName} an admin?` : `Make ${user.displayName} a contributor?`,
      detail: toAdmin
        ? 'Admins can approve requests, manage users and edit every diary.'
        : 'They will keep their own diaries but can no longer manage requests or users, or edit other people\'s diaries.',
      confirmLabel: toAdmin ? 'Make admin' : 'Make contributor',
      color: 'primary',
      run: () => changeRole(user, toAdmin ? 'diary-admin' : 'diary-contributor'),
    })
  }

  async function changeRole (user: AppUser, role: AppUserRole) {
    busyUserId.value = user.userId
    const result = await setUserRole(user.userId, role)
    busyUserId.value = null
    if (result.ok) {
      feedbackType.value = 'success'
      feedbackMessage.value = `${user.displayName} is now ${role === 'diary-admin' ? 'an admin' : 'a contributor'}.`
      await load()
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = result.message ?? 'Failed to change the role. Please try again.'
    }
  }

  function askRemove (user: AppUser) {
    ask({
      title: `Remove ${user.displayName}?`,
      detail: 'They lose their access straight away and can only read, and their guest account is deleted from Entra. Their diaries stay. To let them back in, approve a new request from them: they will get a fresh invitation.',
      confirmLabel: 'Remove',
      color: 'error',
      run: () => remove(user),
    })
  }

  async function remove (user: AppUser) {
    busyUserId.value = user.userId
    const result = await removeUser(user.userId)
    busyUserId.value = null
    if (result.ok) {
      feedbackType.value = result.entraAccount === 'failed' ? 'warning' : 'success'
      feedbackMessage.value = removedMessage(user.displayName, result.entraAccount)
      await load()
    } else {
      feedbackType.value = 'error'
      feedbackMessage.value = result.message ?? 'Failed to remove the user. Please try again.'
    }
  }

  function removedMessage (name: string, entraAccount: EntraAccountOutcome | null) {
    switch (entraAccount) {
      case 'removed': {
        return `${name} has been removed, and their guest account deleted from Entra.`
      }
      case 'not-guest': {
        return `${name} has been removed. Their Entra account belongs to the directory rather than being a guest, so it was kept.`
      }
      case 'failed': {
        return `${name} has been removed, but their guest account could not be deleted from Entra. Delete it in the Entra admin centre.`
      }
      default: {
        return `${name} has been removed.`
      }
    }
  }

  function copyLink (url: string) {
    void navigator.clipboard.writeText(url)
  }

  watch(tab, clearFeedback)

  // Opened straight from a link, the role is still being looked up when the page loads, so the
  // router lets it through and the page waits: it loads once the user turns out to be an admin
  // and sends anyone else home.
  let loaded = false
  watch([() => authStore.isAdmin, () => authStore.roleResolved], ([admin, resolved]) => {
    if (admin) {
      if (!loaded) {
        loaded = true
        void load()
      }
    } else if (resolved) {
      void router.replace('/')
    }
  }, { immediate: true })
</script>

<style scoped>
.request-search {
  max-width: 420px;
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
