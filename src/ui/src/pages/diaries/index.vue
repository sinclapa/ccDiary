<template>
  <v-container>
    <v-progress-linear
      :active="loading"
      color="primary"
      height="2"
      indeterminate
    />

    <div class="d-flex align-center gap-2 mb-4">
      <h1 class="text-headline-small">Diaries</h1>
      <v-spacer />
      <div class="d-flex align-center mr-3">
        <v-expand-x-transition>
          <v-text-field
            v-if="searchExpanded && !display.mobile.value"
            v-model="searchTerm"
            autofocus
            class="search-inline mr-2"
            clearable
            density="compact"
            hide-details
            placeholder="Search diaries…"
            variant="outlined"
            @click:clear="collapseSearch"
          />
        </v-expand-x-transition>
        <v-btn
          aria-label="Search diaries"
          :color="searchExpanded ? 'primary' : undefined"
          icon="$mdi-magnify"
          size="small"
          :variant="searchExpanded ? 'tonal' : 'text'"
          @click="toggleSearch"
        />
      </div>
      <v-dialog
        v-model="dialog"
        max-width="560px"
        scrim-clickable
      >
        <template #activator="{ props }">
          <v-btn
            v-if="authStore.isContributor"
            color="primary"
            size="small"
            variant="tonal"
            v-bind="props"
            @click="editItem()"
          >
            Add Diary
          </v-btn>
        </template>
        <DiaryEditor
          :add-mode="editedItem?.diaryId == undefined"
          :author="editedItem?.author"
          :description="editedItem?.description"
          :is-hidden="editedItem?.isHidden ?? false"
          :title="editedItem?.title"
          @close="close"
          @submit="onAddDiary"
        />
      </v-dialog>
      <ConfirmDeleteDialog
        v-model="dialogDelete"
        confirm-label="Delete Diary"
        item-type="diary"
        :items="[
          { label: 'Title', value: editedItem?.title || 'Untitled diary' },
          { label: 'Author', value: editedItem?.author || 'Unknown author' },
        ]"
        title="Delete Diary"
        @cancel="closeDelete"
        @confirm="deleteItemConfirm"
      />
    </div>

    <v-expand-transition>
      <v-text-field
        v-if="searchExpanded && display.mobile.value"
        v-model="searchTerm"
        autofocus
        class="mb-4"
        clearable
        density="compact"
        hide-details
        placeholder="Search diaries…"
        variant="outlined"
        @click:clear="collapseSearch"
      />
    </v-expand-transition>

    <!--
      Placeholder cards while the first load is outstanding. This page can be waiting on the
      API to wake up, and an empty grid under a 2px progress bar reads as "you have no
      diaries" rather than "still loading".
    -->
    <v-row v-if="loading && diaries.length === 0">
      <v-col
        v-for="n in 6"
        :key="`skeleton-${n}`"
        cols="12"
        md="4"
        sm="6"
      >
        <v-skeleton-loader type="article" />
      </v-col>
    </v-row>

    <v-row v-else>
      <v-col
        v-for="item in diaries"
        :key="item.diaryId"
        cols="12"
        md="4"
        sm="6"
      >
        <v-card
          class="diary-card"
          height="100%"
          :href="'diaries/' + item.diaryId"
          rounded="xl"
        >
          <v-card-title class="text-primary">{{ item.title }}</v-card-title>
          <v-card-subtitle>{{ item.author }}</v-card-subtitle>
          <HiddenDiaryChip v-if="item.isHidden" class="ms-4 mt-2" />
          <v-card-text class="diary-description">{{ item.description }}</v-card-text>
          <v-card-actions v-if="canEdit(item)" class="px-4 pb-3">
            <v-spacer />
            <v-btn
              :id="item.diaryId + '_edit'"
              class="action-btn"
              color="primary"
              icon="$mdi-pencil"
              size="x-small"
              variant="outlined"
              @click.prevent="editItem(item)"
            />
            <v-btn
              :id="item.diaryId + '_delete'"
              class="action-btn"
              color="primary"
              icon="$mdi-delete"
              size="x-small"
              variant="outlined"
              @click.prevent="deleteItem(item)"
            />
          </v-card-actions>
        </v-card>
      </v-col>
    </v-row>

    <div v-if="totalPages > 1" class="d-flex justify-center pb-4">
      <v-pagination
        v-model="currentPage"
        :length="totalPages"
        rounded="circle"
        :total-visible="display.mobile.value ? 3 : 7"
      />
    </div>
  </v-container>
</template>

<script setup lang="ts">
  import { useDisplay } from 'vuetify'
  import { diaryAPI } from '@/services/modules/diaryService'
  import Diary from '@/services/models/diary'
  import { state } from '@/services/authentication/msalConfig'
  import { useApiStatusStore } from '@/stores/apiStatus'
  import { useAuthStore } from '@/stores/auth'
  import { useSearchDebounce } from '@/composables/useSearchDebounce'

  const display = useDisplay()

  const PAGE_SIZE = 12

  const apiStatus = useApiStatusStore()
  const authStore = useAuthStore()
  const loading = ref(false)
  const dialogDelete = ref(false)
  const dialog = ref(false)
  const diaries = ref([] as Diary[])
  const currentPage = ref(1)
  const totalCount = ref(0)
  const searchTerm = ref('')
  const searchExpanded = ref(false)
  const totalPages = computed(() => Math.ceil(totalCount.value / PAGE_SIZE))

  function toggleSearch () {
    searchExpanded.value = !searchExpanded.value
    if (!searchExpanded.value) searchTerm.value = ''
  }

  function collapseSearch () {
    searchTerm.value = ''
    searchExpanded.value = false
  }
  const defaultItem = ref(new Diary('', '', '', undefined) as Diary)
  const editedItem = ref<Diary>(new Diary('', '', '', undefined) as Diary)

  function canEdit (item: Diary): boolean {
    if (authStore.isAdmin) return true
    return authStore.isContributor && item.ownerId === authStore.appUser?.entraObjectId
  }

  async function onAddDiary (payload : { title: string, author: string, description: string, isHidden: boolean }) {
    editedItem.value.title = payload.title
    editedItem.value.author = payload.author
    editedItem.value.description = payload.description
    editedItem.value.isHidden = payload.isHidden
    if (editedItem.value.diaryId === undefined) {
      await diaryAPI.createDiary(editedItem.value)
    } else {
      await diaryAPI.updateDiary(editedItem.value)
    }
    await data()
    close()
  }

  function close () {
    dialog.value = false
    void nextTick(() => {
      editedItem.value = { ...defaultItem.value }
    })
  }

  function editItem (item?: Diary) {
    if (item === undefined) {
      editedItem.value = { ...defaultItem.value }
    } else {
      editedItem.value = { ...item }
    }
    dialog.value = true
  }

  function deleteItem (item: Diary) {
    editedItem.value = { ...item }
    dialogDelete.value = true
  }

  function closeDelete () {
    dialogDelete.value = false
    void nextTick(() => {
      editedItem.value = { ...defaultItem.value }
    })
  }

  async function deleteItemConfirm () {
    if (editedItem.value.diaryId !== undefined) {
      await diaryAPI.deleteDiary(editedItem.value.diaryId)
      await data()
    }
    closeDelete()
  }

  async function data () {
    loading.value = true
    try {
      const result = await diaryAPI.getDiaries(currentPage.value, PAGE_SIZE, searchTerm.value || undefined)
      diaries.value = result.items
      totalCount.value = result.totalCount
    } catch {
      // API unavailable — ApiStatusBanner surfaces this to the user
    } finally {
      loading.value = false
    }
  }

  useSearchDebounce(searchTerm, () => { currentPage.value = 1; void data() })

  watch(currentPage, () => data())

  watch(() => apiStatus.recoveryCount, count => {
    if (count > 0) void data()
  })

  onMounted(async () => {
    await data()
    defaultItem.value.author = state.user?.name ?? ''
  })

</script>

<style scoped>
.diary-card {
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  transition: box-shadow 0.2s ease, border-color 0.2s ease;
  text-decoration: none;
}

.diary-card:hover {
  box-shadow: 0 4px 16px rgba(var(--v-theme-primary), 0.15);
  border-color: rgba(var(--v-theme-primary), 0.4);
}

.diary-description {
  color: rgb(var(--v-theme-on-surface));
  opacity: 0.75;
}

.action-btn {
  transition: background-color 0.15s ease, color 0.15s ease;
}

.action-btn:hover {
  background-color: rgb(var(--v-theme-primary)) !important;
  color: white !important;
}

.action-btn:hover :deep(.v-btn__overlay) {
  opacity: 0 !important;
}

.search-inline {
  width: 480px;
}
</style>
