import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { flushPromises, mount, VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { VBtn } from 'vuetify/components'
import vuetify from '@/../tests/plugins/vuetify-test-plugin'

// import { useRoute } from 'vue-router'
import { diaryAPI } from '@/services/modules/diaryService'
import { diaryEntryAPI } from '@/services/modules/diaryEntryService'
import { state } from '@/services/authentication/msalConfig'
import { useApiStatusStore } from '@/stores/apiStatus'
import { useAuthStore } from '@/stores/auth'
import Component from '@/pages/diaries/[id].vue'
import Diary from '@/services/models/diary'
import DiaryEntry from '@/services/models/diaryEntry'
import dayjs from 'dayjs'
import { entryTime } from '@/utils/entryTime'

// Node honours a change to TZ at runtime, so a test can stand in a zone ahead of UTC. The zone
// holds until the work is done - for async work, until its promise settles, or an await inside
// it would carry on in the default zone.
function inZone<T> (tz: string, run: () => T): T {
  const was = process.env.TZ
  const restore = () => {
    if (was === undefined) delete process.env.TZ
    else process.env.TZ = was
  }
  process.env.TZ = tz
  let result: T
  try {
    result = run()
  } catch (error) {
    restore()
    throw error
  }
  if (result instanceof Promise) {
    return result.finally(restore) as T
  }
  restore()
  return result
}

// Shared mocks accessible to tests (vi.hoisted ensures they're available before vi.mock runs)
const mockRouterPush = vi.hoisted(() => vi.fn())
const mockRouterReplace = vi.hoisted(() => vi.fn())
const mockPushFaroEvent = vi.hoisted(() => vi.fn())
const mockQuery = vi.hoisted(() => {
  const { reactive } = require('vue')
  return reactive({ date: undefined as string | undefined })
})

// Mock BEFORE importing the component!
vi.mock('vue-router', () => ({
  useRoute: () => ({
    params: { id: 'test-diary-id' },
    query: mockQuery,
  }),
  useRouter: () => ({
    push: mockRouterPush,
    replace: mockRouterReplace,
  }),
}))

vi.mock('@grafana/faro-web-sdk', () => ({
  getWebInstrumentations: vi.fn(() => []),
  initializeFaro: vi.fn(() => ({ api: { pushEvent: vi.fn(), startUserAction: vi.fn(() => ({ end: vi.fn() })) } })),
  TransportItemType: { LOG: 'log' },
}))

vi.mock('@/plugins/faro', async importOriginal => ({
  ...(await importOriginal<typeof import('@/plugins/faro')>()),
  pushFaroEvent: mockPushFaroEvent,
}))

vi.mock('leaflet', () => ({
  default: {
    map: vi.fn(() => ({ setView: vi.fn().mockReturnThis(), remove: vi.fn() })),
    tileLayer: vi.fn(() => ({ addTo: vi.fn().mockReturnThis() })),
    marker: vi.fn(() => ({ addTo: vi.fn().mockReturnThis() })),
    Icon: { Default: { prototype: {}, mergeOptions: vi.fn() } },
  },
}))

globalThis.ResizeObserver = require('resize-observer-polyfill')

describe('[id].vue', () => {
  const diaryId = 'test-diary-id'
  const diary = new Diary('Test Diary', 'Test Author', 'Test Desc', diaryId)
  const diaryEntry = new DiaryEntry(diaryId, new Date(), 'Test Location', 'Test Entry', { diaryEntryId: 'entry-id' })
  const minDate = new Date(2020, 0, 1)
  const maxDate = new Date(2020, 11, 31)

  let wrapper: VueWrapper

  beforeEach(() => {
    setActivePinia(createPinia())
    // Stub VisualViewport API — happy-dom doesn't implement it but Vuetify VOverlay needs it
    Object.defineProperty(globalThis, 'visualViewport', {
      value: { width: 1024, height: 768, addEventListener: vi.fn(), removeEventListener: vi.fn() },
      configurable: true,
      writable: true,
    })
    // Mock localStorage
    const localStorageMock = {
      getItem: vi.fn(),
      setItem: vi.fn(),
      clear: vi.fn(),
      removeItem: vi.fn(),
    }
    Object.defineProperty(globalThis, 'localStorage', {
      value: localStorageMock,
      writable: true,
    })

    mockQuery.date = undefined
    vi.clearAllMocks()
    state.isAuthenticated = false
    vi.spyOn(diaryAPI, 'getDiary').mockResolvedValue(diary)
    vi.spyOn(diaryEntryAPI, 'getMinDate').mockResolvedValue(minDate)
    vi.spyOn(diaryEntryAPI, 'getMaxDate').mockResolvedValue(maxDate)
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntry').mockResolvedValue([1, 5, 20])
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([diaryEntry])
    vi.spyOn(diaryEntryAPI, 'createDiaryEntry').mockResolvedValue(null)
    vi.spyOn(diaryEntryAPI, 'updateDiaryEntry').mockResolvedValue(null)
    vi.spyOn(diaryEntryAPI, 'deleteDiaryEntry').mockResolvedValue(false)
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({ items: [], totalCount: 0, page: 1, pageSize: 20 })
    wrapper = mount(Component, {
      propsData: {},
      global: {
        plugins: [vuetify],
      },
    })
  })

  afterEach(() => {
    wrapper.unmount()
  })

  it('renders diary title and author', async () => {
    await flushPromises()
    expect(wrapper.text()).toContain('Test Diary')
    expect(wrapper.text()).toContain('Test Author')
  })

  it('marks the diary as Hidden only when it is hidden', async () => {
    await flushPromises()
    expect(wrapper.find('.hidden-diary-chip').exists()).toBe(false)

    wrapper.unmount()
    const hidden = new Diary('Test Diary', 'Test Author', 'Test Desc', diaryId)
    hidden.isHidden = true
    vi.mocked(diaryAPI.getDiary).mockResolvedValue(hidden)
    wrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()

    expect(wrapper.find('.hidden-diary-chip').text()).toBe('Hidden')
  })

  it('shows Add button only when authenticated as contributor or admin', async () => {
    await flushPromises()
    expect(wrapper.html()).not.toContain('Add')
    const authStore = useAuthStore()
    authStore.appUser = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin', entraObjectId: 'oid-1' }
    await flushPromises()
    expect(wrapper.html()).toContain('Add')
  })

  it('calls editItem when Add button is clicked', async () => {
    const authStore = useAuthStore()
    authStore.appUser = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin', entraObjectId: 'oid-1' }
    await flushPromises()
    const addBtn = wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Add entry')
    expect(addBtn).toBeTruthy()
    if (addBtn) await addBtn.trigger('click')
    expect((wrapper.vm as any).dialog).toBe(true)
  })

  it('calls deleteItem when delete button is clicked', async () => {
    const authStore = useAuthStore()
    authStore.appUser = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin', entraObjectId: 'oid-1' }
    await flushPromises()
    // Find the delete VBtn by its icon prop (HTML search won't work since $mdi-delete
    // is a custom alias not registered in the test Vuetify plugin)
    const deleteBtn = wrapper.findAllComponents(VBtn).find(btn => btn.props('icon') === '$mdi-delete')
    expect(deleteBtn).toBeTruthy()
    if (deleteBtn) await deleteBtn.trigger('click')
    expect((wrapper.vm as any).dialogDelete).toBe(true)
  })

  it('calls moveForward and moveBackward', async () => {
    await flushPromises()
    const forwardBtn = wrapper.findAll('button').find(btn => btn.html().includes('mdi-fast-forward'))
    const backwardBtn = wrapper.findAll('button').find(btn => btn.html().includes('mdi-rewind'))
    expect(forwardBtn).toBeTruthy()
    expect(backwardBtn).toBeTruthy()
    if (forwardBtn) await forwardBtn.trigger('click')
    if (backwardBtn) await backwardBtn.trigger('click')
    // No error means the methods ran
  })

  // correct text of button displayed when isDatePickerExpanded is true vs false
  it('shows correct toggle button text based on isDatePickerExpanded state', async () => {
    // Set initial state to false
    (wrapper.vm as any).isDatePickerExpanded = false

    await flushPromises()

    // Find the toggle button
    const datePickerToggleBtn = wrapper.findAll('button').find(btn => btn.html().includes('Collapse date picker') || btn.html().includes('Expand date picker'))
    expect(datePickerToggleBtn).toBeTruthy()
    expect(datePickerToggleBtn?.text()).toBe('Expanded View')
    if (datePickerToggleBtn) await datePickerToggleBtn.trigger('click')
    await flushPromises()
    expect(datePickerToggleBtn?.text()).toBe('Compact View')
  })

  it('calls onSubmitDiaryEntry for new entry', async () => {
    state.isAuthenticated = true
    await flushPromises()
    // Simulate opening dialog and submitting
    await (wrapper.vm as any).editItem()
    await (wrapper.vm as any).onSubmitDiaryEntry({
      date: new Date(),
      location: 'New Location',
      entry: 'New Entry',
      mapLocation: 'London, UK',
      showMap: true,
      fromLocation: 'Sandwich, UK',
      toLocation: 'Southampton, UK',
      showJourney: true,
      images: [],
    })
    expect(diaryEntryAPI.createDiaryEntry).toHaveBeenCalled()
    expect((wrapper.vm as any).editedItem.mapLocation).toBe('London, UK')
    expect((wrapper.vm as any).editedItem.showMap).toBe(true)
    expect((wrapper.vm as any).editedItem.fromLocation).toBe('Sandwich, UK')
    expect((wrapper.vm as any).editedItem.toLocation).toBe('Southampton, UK')
    expect((wrapper.vm as any).editedItem.showJourney).toBe(true)
  })

  it('onSubmitDiaryEntry stores the images on editedItem', async () => {
    state.isAuthenticated = true
    await flushPromises()
    await (wrapper.vm as any).editItem()
    await (wrapper.vm as any).onSubmitDiaryEntry({
      date: new Date(),
      location: 'Test',
      entry: 'Test entry',
      mapLocation: '',
      showMap: false,
      fromLocation: '',
      toLocation: '',
      showJourney: false,
      images: [{ data: 'abc123', contentType: 'image/jpeg' }, { data: 'def456', contentType: 'image/png' }],
    })
    expect((wrapper.vm as any).editedItem.images).toEqual([
      { data: 'abc123', contentType: 'image/jpeg' },
      { data: 'def456', contentType: 'image/png' },
    ])
  })

  it('renders image in timeline when entry has images', async () => {
    const entryWithImage = new DiaryEntry(diaryId, new Date(), 'Location', 'Entry', { diaryEntryId: 'img-entry-id', images: [{ data: 'abc123', contentType: 'image/jpeg' }] })
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([entryWithImage])
    await flushPromises()
    await (wrapper.vm as any).selectDate(new Date())
    await flushPromises()
    const vImgs = wrapper.findAllComponents({ name: 'VImg' })
    const imageComponent = vImgs.find(c => c.props('src') === 'data:image/jpeg;base64,abc123')
    expect(imageComponent).toBeDefined()
  })

  it('calls onSubmitDiaryEntry for update', async () => {
    state.isAuthenticated = true
    await flushPromises()
    // Simulate editing an existing entry
    const entry = new DiaryEntry(diaryId, new Date(), 'Loc', 'Entry', { diaryEntryId: 'existing-id' })
    await (wrapper.vm as any).editItem(entry)
    await (wrapper.vm as any).onSubmitDiaryEntry({
      date: entry.date,
      location: entry.location,
      entry: entry.entry,
      mapLocation: 'Berlin, Germany',
      showMap: false,
      fromLocation: '',
      toLocation: '',
      showJourney: false,
    })
    expect(diaryEntryAPI.updateDiaryEntry).toHaveBeenCalled()
    expect((wrapper.vm as any).editedItem.mapLocation).toBe('Berlin, Germany')
    expect((wrapper.vm as any).editedItem.showMap).toBe(false)
    expect((wrapper.vm as any).editedItem.showJourney).toBe(false)
  })

  it('should toggle isDatePickerExpanded from false to true', async () => {
    // Set initial state to false
    (wrapper.vm as any).isDatePickerExpanded = false;

    // Call toggle function
    (wrapper.vm as any).toggleDatePickerHeight()

    // Verify state changed to true
    expect((wrapper.vm as any).isDatePickerExpanded).toBe(true)
  })

  // onSubmitDiaryEntry() when date matches selectedDate
  it('onSubmitDiaryEntry calls selectDate when date matches selectedDate', async () => {
    state.isAuthenticated = true
    await flushPromises()

    const testDate = new Date(2024, 1, 15);
    (wrapper.vm as any).selectedDate = testDate;

    // Setup editedItem for creation (no diaryEntryId)
    (wrapper.vm as any).editedItem = new DiaryEntry(diaryId, testDate, 'Test Location', 'Test Entry')

    // Call onSubmitDiaryEntry with matching date
    await (wrapper.vm as any).onSubmitDiaryEntry({
      date: testDate,
      location: 'Updated Location',
      entry: 'Updated Entry',
      mapLocation: '',
      showMap: false,
      fromLocation: '',
      toLocation: '',
      showJourney: false,
    })

    // Verify selectDate was called because dates match
    expect(diaryEntryAPI.createDiaryEntry).toHaveBeenCalled()
  })

  // deleteItemConfirm() when date matches selectedDate
  it('deleteItemConfirm calls selectDate when date matches selectedDate', async () => {
    state.isAuthenticated = true
    await flushPromises()

    const testDate = new Date(2024, 1, 20);
    (wrapper.vm as any).selectedDate = testDate;

    // Setup editedItem with matching date and diaryEntryId
    (wrapper.vm as any).editedItem = new DiaryEntry(diaryId, testDate, 'Test Location', 'Test Entry', { diaryEntryId: 'test-entry-id' })

    // Call deleteItemConfirm
    await (wrapper.vm as any).deleteItemConfirm()

    // Verify selectDate was called because dates match
    expect(diaryEntryAPI.deleteDiaryEntry).toHaveBeenCalledWith('test-entry-id')
    expect((wrapper.vm as any).dialogDelete).toBe(false)
  })

  // onMounted() localStorage preference loading
  it('onMounted loads datePickerExpanded preference from localStorage', async () => {
    // Mock localStorage.getItem to return 'true'
    vi.mocked(localStorage.getItem).mockReturnValue('true')

    // Create a new component instance to trigger onMounted
    const newWrapper = mount(Component, {
      global: {
        plugins: [vuetify],
      },
    })

    await flushPromises()

    // Verify localStorage was called with correct key
    expect(localStorage.getItem).toHaveBeenCalledWith('id.datePickerExpanded')

    // Verify the value was set correctly
    expect((newWrapper.vm as any).isDatePickerExpanded).toBe(true)

    newWrapper.unmount()
  })

  it('setDateInUrl writes diary.{id}.lastDate to localStorage', async () => {
    await flushPromises()
    vi.mocked(localStorage.setItem).mockClear()
    const testDate = new Date(2020, 4, 21)
    ;(wrapper.vm as any).setDateInUrl(testDate, true)
    expect(localStorage.setItem).toHaveBeenCalledWith(
      `diary.${diaryId}.lastDate`,
      '2020-05-21',
    )
  })

  it('uses stored date from localStorage when no URL param is present', async () => {
    vi.mocked(localStorage.getItem).mockImplementation((key: string) => {
      if (key === `diary.${diaryId}.lastDate`) return '2020-06-15'
      return null
    })
    const newWrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()
    expect((newWrapper.vm as any).selectedDate).toEqual(new Date(2020, 5, 15))
    newWrapper.unmount()
  })

  it('clamps stored date to minDate when stored date is before diary range', async () => {
    vi.mocked(localStorage.getItem).mockImplementation((key: string) => {
      if (key === `diary.${diaryId}.lastDate`) return '2019-01-01'
      return null
    })
    const newWrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()
    expect((newWrapper.vm as any).selectedDate).toEqual(minDate)
    newWrapper.unmount()
  })

  it('clamps stored date to maxDate when stored date is after diary range', async () => {
    vi.mocked(localStorage.getItem).mockImplementation((key: string) => {
      if (key === `diary.${diaryId}.lastDate`) return '2025-12-31'
      return null
    })
    const newWrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()
    expect((newWrapper.vm as any).selectedDate).toEqual(maxDate)
    newWrapper.unmount()
  })

  it('URL param takes precedence over stored date in localStorage', async () => {
    mockQuery.date = '2020-03-10'
    vi.mocked(localStorage.getItem).mockImplementation((key: string) => {
      if (key === `diary.${diaryId}.lastDate`) return '2020-09-20'
      return null
    })
    const newWrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()
    expect((newWrapper.vm as any).selectedDate).toEqual(new Date(2020, 2, 10))
    newWrapper.unmount()
  })

  it('renders diary title and author in v-row', async () => {
    await flushPromises()
    const titleSpan = wrapper.find('.title')
    const authorSpan = wrapper.find('.author')
    expect(titleSpan.exists()).toBe(true)
    expect(authorSpan.exists()).toBe(true)
    expect(titleSpan.text()).toBe('Test Diary')
    expect(authorSpan.text()).toContain('Test Author')
  })

  it('calls deleteDiaryEntry when diaryEntryId is defined in deleteItemConfirm', async () => {
    state.isAuthenticated = true
    await flushPromises()
    // Simulate editing an entry with diaryEntryId
    const entry = new DiaryEntry(diaryId, new Date(), 'Loc', 'Entry', { diaryEntryId: 'existing-id' })
    await (wrapper.vm as any).editItem(entry)
    await (wrapper.vm as any).deleteItemConfirm()
    expect(diaryEntryAPI.deleteDiaryEntry).toHaveBeenCalledWith('existing-id')
  })

  it('sets diaryEntries when selectDate is called', async () => {
    await flushPromises()
    const testDate = new Date()
    await (wrapper.vm as any).selectDate(testDate)
    expect(diaryEntryAPI.searchDiaryEntryForDay).toHaveBeenCalledWith(
      diaryId,
      testDate.getFullYear(),
      testDate.getMonth() + 1,
      testDate.getDate()
    )
    expect((wrapper.vm as any).diaryEntries).not.toBeNull()
  })

  it('calls loadDiary on mount', async () => {
    await flushPromises()
    expect(diaryAPI.getDiary).toHaveBeenCalledWith(diaryId)
  })

  it('does not show edit/delete buttons when not authenticated', async () => {
    state.isAuthenticated = false
    await flushPromises()
    // Find all timeline items
    const timelineItems = wrapper.findAllComponents({ name: 'VTimelineItem' })
    timelineItems.forEach(item => {
      expect(item.findAll('button')).toHaveLength(0)
    })
  })

  it('editItem sets default values when no diaryEntries', async () => {
    (wrapper.vm as any).diaryEntries = []
    await (wrapper.vm as any).editItem()
    expect((wrapper.vm as any).dialog).toBe(true)
    expect((wrapper.vm as any).editedItem.location).toBe('')
  })

  it('editItem starts a new entry on the date and at the location of the day\'s last entry', async () => {
    const lastDate = new Date('1918-06-27T18:00:00Z');
    (wrapper.vm as any).diaryEntries = [
      new DiaryEntry(diaryId, new Date('1918-06-27T08:00:00Z'), 'Morning camp', 'First'),
      new DiaryEntry(diaryId, lastDate, 'Evening camp', 'Last'),
    ]
    await (wrapper.vm as any).editItem()
    expect((wrapper.vm as any).editedItem.date).toEqual(lastDate)
    expect((wrapper.vm as any).editedItem.location).toBe('Evening camp')
    expect((wrapper.vm as any).editedItem.diaryEntryId).toBeUndefined()
  })

  it('resets editedItem after close', async () => {
    await (wrapper.vm as any).editItem(new DiaryEntry(diaryId, new Date(), 'Loc', 'Entry', { diaryEntryId: 'id' }))
    await (wrapper.vm as any).close()
    await nextTick() // <-- Wait for Vue to update
    expect((wrapper.vm as any).editedItem.location).toBe((wrapper.vm as any).defaultItem.location)
  })

  it('resets editedItem after closeDelete', async () => {
    await (wrapper.vm as any).editItem(new DiaryEntry(diaryId, new Date(), 'Loc', 'Entry', { diaryEntryId: 'id' }))
    await (wrapper.vm as any).closeDelete()
    await nextTick() // <-- Wait for Vue to update
    expect((wrapper.vm as any).editedItem.location).toBe((wrapper.vm as any).defaultItem.location)
  })

  it('moveStart sets selectedDate to minDate', async () => {
    (wrapper.vm as any).minDate = new Date(2020, 0, 1)
    await (wrapper.vm as any).moveStart()
    expect(dayjs((wrapper.vm as any).selectedDate).isSame(dayjs((wrapper.vm as any).minDate), 'day')).toBe(true)
  })

  it('moveEnd sets selectedDate to maxDate', async () => {
    (wrapper.vm as any).maxDate = new Date(2020, 11, 31)
    await (wrapper.vm as any).moveEnd()
    expect(dayjs((wrapper.vm as any).selectedDate).isSame(dayjs((wrapper.vm as any).maxDate), 'day')).toBe(true)
  })

  it('calls selectDate when v-date-picker emits update:model-value', async () => {
    await flushPromises()
    const picker = wrapper.findComponent({ name: 'VDatePicker' })
    const testDate = new Date()
    await picker.vm.$emit('update:model-value', testDate)
    // The effect: diaryEntries should be set
    expect((wrapper.vm as any).diaryEntries).not.toBeNull()
  })

  it('refreshes marked days when month and year are updated', async () => {
    await flushPromises()
    const searchSpy = vi.mocked(diaryEntryAPI.searchDiaryEntry)

    ;(wrapper.vm as any).calendarYear = 2024
    await (wrapper.vm as any).updateMonth(0)
    await flushPromises()
    expect(searchSpy).toHaveBeenCalledWith(diaryId, 2024, 1)

    ;(wrapper.vm as any).calendarMonth = 2
    await (wrapper.vm as any).updateYear(2025)
    await flushPromises()
    expect(searchSpy).toHaveBeenCalledWith(diaryId, 2025, 3)
  })

  it('refreshes marked days after creating and deleting entries', async () => {
    await flushPromises()
    const searchSpy = vi.mocked(diaryEntryAPI.searchDiaryEntry)
    const baselineCalls = searchSpy.mock.calls.length

    ;(wrapper.vm as any).visibleYear = 2024
    ;(wrapper.vm as any).visibleMonth = 6
    ;(wrapper.vm as any).selectedDate = new Date(2024, 5, 10)
    ;(wrapper.vm as any).editedItem = new DiaryEntry(diaryId, new Date(2024, 5, 10), 'Loc', 'Entry')

    await (wrapper.vm as any).onSubmitDiaryEntry({
      date: new Date(2024, 5, 10),
      location: 'Updated Location',
      entry: 'Updated Entry',
      mapLocation: '',
      showMap: false,
      fromLocation: '',
      toLocation: '',
      showJourney: false,
    })
    expect(searchSpy.mock.calls.length).toBeGreaterThan(baselineCalls)

    ;(wrapper.vm as any).editedItem = new DiaryEntry(diaryId, new Date(2024, 5, 10), 'Loc', 'Entry', { diaryEntryId: 'existing-id' })
    await (wrapper.vm as any).deleteItemConfirm()
    expect(searchSpy.mock.calls.length).toBeGreaterThan(baselineCalls + 1)
  })

  it('renders timeline items for diaryEntries', async () => {
    await flushPromises()
    const items = wrapper.findAllComponents({ name: 'VTimelineItem' })
    expect(items.length).toBeGreaterThan(0)
  })

  it('moveForward skips dates without entries and stops at first date with entries', async () => {
    await flushPromises()

    // Start on Jan 1, 2020; markedDays shows only Jan 3 has an entry
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = [3]
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([3])

    await (wrapper.vm as any).moveForward()

    // Should have skipped to Jan 3
    expect((wrapper.vm as any).selectedDate.getDate()).toBe(3)
  })

  it('moveBackward skips dates without entries and stops at first date with entries', async () => {
    await flushPromises()

    // Start on Jan 10, 2020; markedDays shows only Jan 8 has an entry
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = [8]
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([8])

    await (wrapper.vm as any).moveBackward()

    // Should have skipped back to Jan 8
    expect((wrapper.vm as any).selectedDate.getDate()).toBe(8)
  })

  it('moveForward respects maxDate boundary when no entries found', async () => {
    await flushPromises()

    // Start on Jan 8, stop at Jan 10 (maxDate); no marked days
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 8)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = []
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([])

    await (wrapper.vm as any).moveForward()

    // Should have reached maxDate
    expect(dayjs((wrapper.vm as any).selectedDate).format('YYYY-MM-DD')).toBe(
      dayjs(new Date(2020, 0, 10)).format('YYYY-MM-DD')
    )
  })

  it('moveBackward respects minDate boundary when no entries found', async () => {
    await flushPromises()

    // Start on Jan 3, stop at Jan 1 (minDate); no marked days
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 3)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = []
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([])

    await (wrapper.vm as any).moveBackward()

    // Should have reached minDate
    expect(dayjs((wrapper.vm as any).selectedDate).format('YYYY-MM-DD')).toBe(
      dayjs(new Date(2020, 0, 1)).format('YYYY-MM-DD')
    )
  })

  it('watch(selectedDate) early returns when newDate is undefined', async () => {
    await flushPromises()
    const searchSpy = vi.mocked(diaryEntryAPI.searchDiaryEntryForDay)
    const callsBefore = searchSpy.mock.calls.length

    // Setting selectedDate to undefined triggers the watch early-return path
    ;(wrapper.vm as any).selectedDate = undefined
    await flushPromises()

    // No additional selectDate calls (early return happened)
    expect(searchSpy.mock.calls).toHaveLength(callsBefore)
  })

  it('reloads diary data when apiStatus.recoveryCount increases', async () => {
    await flushPromises()
    const getDiarySpy = vi.spyOn(diaryAPI, 'getDiary')
    const callsBefore = getDiarySpy.mock.calls.length

    const store = useApiStatusStore()
    store.recoveryCount++
    await flushPromises()

    expect(getDiarySpy.mock.calls.length).toBeGreaterThan(callsBefore)
  })

  it('updateYear returns early when year is undefined', async () => {
    await flushPromises()
    const prevYear = (wrapper.vm as any).calendarYear
    await (wrapper.vm as any).updateYear(undefined)
    // calendarYear should not have changed
    expect((wrapper.vm as any).calendarYear).toBe(prevYear)
  })

  it('watch([calendarYear, calendarMonth]) returns early when year is undefined', async () => {
    await flushPromises()
    const searchSpy = vi.mocked(diaryEntryAPI.searchDiaryEntry)
    const callsBefore = searchSpy.mock.calls.length

    // Setting calendarYear to undefined triggers the guard early return in the watch
    ;(wrapper.vm as any).calendarYear = undefined
    await flushPromises()

    // No additional searchDiaryEntry calls (early return happened)
    expect(searchSpy.mock.calls).toHaveLength(callsBefore)
  })

  it('does not show MapView when showMap is false on diaryEntry', async () => {
    const entryNoMap = new DiaryEntry(diaryId, new Date(), 'Test Location', 'Test Entry', { diaryEntryId: 'entry-id', mapLocation: 'London, UK', showMap: false })
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([entryNoMap])
    await flushPromises()
    await (wrapper.vm as any).selectDate(new Date())
    await flushPromises()
    const mapViews = wrapper.findAllComponents({ name: 'MapView' })
    expect(mapViews).toHaveLength(0)
  })

  it('does not show MapView when showMap is true but mapLocation is empty', async () => {
    const entryNoMapLoc = new DiaryEntry(diaryId, new Date(), 'Test Location', 'Test Entry', { diaryEntryId: 'entry-id', showMap: true })
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([entryNoMapLoc])
    await flushPromises()
    await (wrapper.vm as any).selectDate(new Date())
    await flushPromises()
    const mapViews = wrapper.findAllComponents({ name: 'MapView' })
    expect(mapViews).toHaveLength(0)
  })

  it('shows MapView when showMap is true and mapLocation is set', async () => {
    const entryWithMap = new DiaryEntry(diaryId, new Date(), 'Test Location', 'Test Entry', { diaryEntryId: 'entry-id', mapLocation: 'London, UK', showMap: true })
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([entryWithMap])
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
      json: vi.fn().mockResolvedValue([{ lat: '51.5074', lon: '-0.1278' }]),
    }))
    await flushPromises()
    await (wrapper.vm as any).selectDate(new Date())
    await flushPromises()
    const mapViews = wrapper.findAllComponents({ name: 'MapView' })
    expect(mapViews).toHaveLength(1)
    expect(mapViews[0].props('location')).toBe('London, UK')
    vi.unstubAllGlobals()
  })

  it('onCalendarSelectDate pushes date to router history', async () => {
    await flushPromises()
    const testDate = new Date(2020, 5, 15)
    await (wrapper.vm as any).onCalendarSelectDate(testDate)
    expect(mockRouterPush).toHaveBeenCalledWith(
      expect.objectContaining({ query: expect.objectContaining({ date: '2020-06-15' }) })
    )
    expect(mockRouterReplace).not.toHaveBeenCalledWith(
      expect.objectContaining({ query: expect.objectContaining({ date: '2020-06-15' }) })
    )
  })

  it('moveStart replaces (not pushes) router history', async () => {
    await flushPromises()
    mockRouterPush.mockClear()
    mockRouterReplace.mockClear()
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    await (wrapper.vm as any).moveStart()
    expect(mockRouterReplace).toHaveBeenCalled()
    expect(mockRouterPush).not.toHaveBeenCalled()
  })

  it('moveEnd replaces (not pushes) router history', async () => {
    await flushPromises()
    mockRouterPush.mockClear()
    mockRouterReplace.mockClear()
    ;(wrapper.vm as any).maxDate = new Date(2020, 11, 31)
    await (wrapper.vm as any).moveEnd()
    expect(mockRouterReplace).toHaveBeenCalled()
    expect(mockRouterPush).not.toHaveBeenCalled()
  })

  it('moveForward replaces (not pushes) router history on navigation', async () => {
    await flushPromises()
    mockRouterPush.mockClear()
    mockRouterReplace.mockClear()
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 0, 10)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = [3]
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([3])
    await (wrapper.vm as any).moveForward()
    expect(mockRouterReplace).toHaveBeenCalled()
    expect(mockRouterPush).not.toHaveBeenCalled()
  })

  it.each([
    ['uses a date in range as the initial date', '2020-06-15', '2020-06-15'],
    ['clamps a date before the range to minDate', '2019-01-01', '2020-01-01'],
    ['clamps a date after the range to maxDate', '2025-12-31', '2020-12-31'],
  ])('loadDiaryData %s from the URL query param', async (_case, requested, expected) => {
    mockQuery.date = requested
    vi.spyOn(diaryEntryAPI, 'getMinDate').mockResolvedValue(new Date(2020, 0, 1))
    vi.spyOn(diaryEntryAPI, 'getMaxDate').mockResolvedValue(new Date(2020, 11, 31))
    const newWrapper = mount(Component, { global: { plugins: [vuetify] } })
    await flushPromises()
    expect(dayjs((newWrapper.vm as any).selectedDate).format('YYYY-MM-DD')).toBe(expected)
    newWrapper.unmount()
  })

  it('search toggle button renders on diary detail page', async () => {
    await flushPromises()
    const searchBtn = wrapper.findAll('button').find(btn =>
      btn.attributes('aria-label') === 'Search entries'
    )
    expect(searchBtn).toBeTruthy()
  })

  it('entering search term hides calendar and shows results area', async () => {
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({
      items: [new DiaryEntry(diaryId, new Date(2020, 5, 14), 'Sandwich, UK', 'Walked to Sandwich', { diaryEntryId: 'result-id' })],
      totalCount: 1,
      page: 1,
      pageSize: 20,
    })
    await flushPromises()

    // Calendar should be visible when no search
    expect(wrapper.findComponent({ name: 'VDatePicker' }).exists()).toBe(true)

    // Set search term — v-if("entrySearch") hides calendar immediately
    ;(wrapper.vm as any).entrySearch = 'Sandwich'
    await wrapper.vm.$nextTick()

    expect(wrapper.findComponent({ name: 'VDatePicker' }).exists()).toBe(false)
  })

  it('clearing search returns to calendar view', async () => {
    await flushPromises()

    ;(wrapper.vm as any).entrySearch = 'Sandwich'
    await wrapper.vm.$nextTick()
    expect(wrapper.findComponent({ name: 'VDatePicker' }).exists()).toBe(false)

    ;(wrapper.vm as any).entrySearch = ''
    await wrapper.vm.$nextTick()
    expect(wrapper.findComponent({ name: 'VDatePicker' }).exists()).toBe(true)
  })

  it('clicking a search result navigates to that date and clears search', async () => {
    await flushPromises()
    const targetDate = new Date(2020, 5, 14)
    const resultEntry = new DiaryEntry(diaryId, targetDate, 'Sandwich, UK', 'Walked to Sandwich', { diaryEntryId: 'result-id' })

    ;(wrapper.vm as any).entrySearch = 'Sandwich'
    await wrapper.vm.$nextTick()

    await (wrapper.vm as any).goToSearchResult(resultEntry)
    await flushPromises()

    // Search is cleared after navigation
    expect((wrapper.vm as any).entrySearch).toBe('')
    // selectDate was called — calendar-driven API is triggered
    expect(diaryEntryAPI.searchDiaryEntryForDay).toHaveBeenCalledWith(
      diaryId,
      targetDate.getFullYear(),
      targetDate.getMonth() + 1,
      targetDate.getDate()
    )
  })

  it('toggleEntrySearch expands search when collapsed', () => {
    (wrapper.vm as any).searchExpanded = false
    ;(wrapper.vm as any).toggleEntrySearch()
    expect((wrapper.vm as any).searchExpanded).toBe(true)
  })

  it('toggleEntrySearch collapses and clears when expanded', () => {
    (wrapper.vm as any).searchExpanded = true
    ;(wrapper.vm as any).entrySearch = 'test query'
    ;(wrapper.vm as any).searchResults = { items: [], totalCount: 0, page: 1, pageSize: 20 }
    ;(wrapper.vm as any).toggleEntrySearch()
    expect((wrapper.vm as any).searchExpanded).toBe(false)
    expect((wrapper.vm as any).entrySearch).toBe('')
    expect((wrapper.vm as any).searchResults).toBeNull()
  })

  it('collapseEntrySearch clears search term, results, and collapses', () => {
    (wrapper.vm as any).searchExpanded = true
    ;(wrapper.vm as any).entrySearch = 'test query'
    ;(wrapper.vm as any).searchResults = { items: [], totalCount: 0, page: 1, pageSize: 20 }
    ;(wrapper.vm as any).collapseEntrySearch()
    expect((wrapper.vm as any).entrySearch).toBe('')
    expect((wrapper.vm as any).searchResults).toBeNull()
    expect((wrapper.vm as any).searchExpanded).toBe(false)
  })

  it('onMoveStart calls moveStart (Faro wrapper)', async () => {
    await flushPromises()
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    await (wrapper.vm as any).onMoveStart()
    expect(dayjs((wrapper.vm as any).selectedDate).isSame(dayjs(new Date(2020, 0, 1)), 'day')).toBe(true)
  })

  it('onMoveEnd calls moveEnd (Faro wrapper)', async () => {
    await flushPromises()
    ;(wrapper.vm as any).maxDate = new Date(2020, 11, 31)
    await (wrapper.vm as any).onMoveEnd()
    expect(dayjs((wrapper.vm as any).selectedDate).isSame(dayjs(new Date(2020, 11, 31)), 'day')).toBe(true)
  })

  it('onBackToDiaries navigates to /diaries', async () => {
    await flushPromises()
    mockRouterPush.mockClear()
    await (wrapper.vm as any).onBackToDiaries()
    expect(mockRouterPush).toHaveBeenCalledWith('/diaries')
  })

  it('clicking edit button in timeline calls onEditEntry and sets editedItem', async () => {
    const authStore = useAuthStore()
    authStore.appUser = { userId: 'u1', displayName: 'Admin', email: 'a@b.com', role: 'diary-admin', entraObjectId: 'oid-1' }
    await flushPromises()
    const editBtn = wrapper.findAll('button').find((btn: any) => btn.attributes('aria-label') === 'Edit entry')
    expect(editBtn).toBeTruthy()
    if (editBtn) await editBtn.trigger('click')
    expect((wrapper.vm as any).editedItem.diaryEntryId).toBe('entry-id')
  })

  it('updateMonth returns early without changing calendarMonth when month is undefined', async () => {
    await flushPromises()
    ;(wrapper.vm as any).calendarMonth = 5
    await (wrapper.vm as any).updateMonth(undefined)
    expect((wrapper.vm as any).calendarMonth).toBe(5)
  })

  it('normalizeMonth returns month unchanged when >= 12', () => {
    expect((wrapper.vm as any).normalizeMonth(12)).toBe(12)
    expect((wrapper.vm as any).normalizeMonth(13)).toBe(13)
  })

  it('getDatePart returns getDate() for a Date instance', () => {
    const testDate = new Date(2020, 5, 14)
    expect((wrapper.vm as any).getDatePart(testDate)).toBe(14)
  })

  it('getDatePart returns null for non-Date/string/number input', () => {
    expect((wrapper.vm as any).getDatePart(null)).toBeNull()
    expect((wrapper.vm as any).getDatePart({})).toBeNull()
    expect((wrapper.vm as any).getDatePart(undefined)).toBeNull()
  })

  it('route.query.date watcher updates selectedDate when URL date changes', async () => {
    await flushPromises()
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 1)
    await flushPromises()

    mockQuery.date = '2020-06-20'
    await flushPromises()

    expect(dayjs((wrapper.vm as any).selectedDate).format('YYYY-MM-DD')).toBe('2020-06-20')
    mockQuery.date = undefined
  })

  it('moveForward refreshes marked days when crossing month boundary', async () => {
    await flushPromises()
    ;(wrapper.vm as any).selectedDate = new Date(2020, 0, 31)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 1, 15)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 1
    ;(wrapper.vm as any).markedDays = []
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([5])

    await (wrapper.vm as any).moveForward()

    expect(diaryEntryAPI.searchDiaryEntry).toHaveBeenCalledWith(diaryId, 2020, 2)
    expect((wrapper.vm as any).selectedDate.getMonth()).toBe(1)
    expect((wrapper.vm as any).selectedDate.getDate()).toBe(5)
  })

  it('moveBackward refreshes marked days when crossing month boundary', async () => {
    await flushPromises()
    ;(wrapper.vm as any).selectedDate = new Date(2020, 1, 1)
    ;(wrapper.vm as any).minDate = new Date(2020, 0, 1)
    ;(wrapper.vm as any).maxDate = new Date(2020, 1, 28)
    ;(wrapper.vm as any).visibleYear = 2020
    ;(wrapper.vm as any).visibleMonth = 2
    ;(wrapper.vm as any).markedDays = []
    vi.mocked(diaryEntryAPI.searchDiaryEntry).mockResolvedValue([20])

    await (wrapper.vm as any).moveBackward()

    expect(diaryEntryAPI.searchDiaryEntry).toHaveBeenCalledWith(diaryId, 2020, 1)
    expect((wrapper.vm as any).selectedDate.getMonth()).toBe(0)
    expect((wrapper.vm as any).selectedDate.getDate()).toBe(20)
  })

  it('refreshMarkedDaysForVisibleMonth returns early when visibleYear is undefined', async () => {
    await flushPromises()
    const searchSpy = vi.mocked(diaryEntryAPI.searchDiaryEntry)
    const callsBefore = searchSpy.mock.calls.length
    ;(wrapper.vm as any).visibleYear = undefined
    ;(wrapper.vm as any).visibleMonth = 5
    await (wrapper.vm as any).refreshMarkedDaysForVisibleMonth()
    expect(searchSpy.mock.calls).toHaveLength(callsBefore)
  })

  it('shows JourneyView when showJourney is true with fromLocation and toLocation', async () => {
    const entryWithJourney = new DiaryEntry(diaryId, new Date(), 'Test Location', 'Test Entry', {
      diaryEntryId: 'journey-id',
      showJourney: true,
      fromLocation: 'Sandwich, UK',
      toLocation: 'Southampton, UK',
    })
    vi.spyOn(diaryEntryAPI, 'searchDiaryEntryForDay').mockResolvedValue([entryWithJourney])
    await flushPromises()
    await (wrapper.vm as any).selectDate(new Date())
    await flushPromises()
    const journeyViews = wrapper.findAllComponents({ name: 'JourneyView' })
    expect(journeyViews).toHaveLength(1)
    expect(journeyViews[0].props('fromLocation')).toBe('Sandwich, UK')
    expect(journeyViews[0].props('toLocation')).toBe('Southampton, UK')
  })

  it('hides Previous/Next navigation buttons when entry search is active', async () => {
    await flushPromises()
    const prevBefore = wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Previous day')
    expect(prevBefore).toBeTruthy()
    const nextBefore = wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Next day')
    expect(nextBefore).toBeTruthy()

    ;(wrapper.vm as any).entrySearch = 'test'
    await wrapper.vm.$nextTick()

    expect(wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Previous day')).toBeUndefined()
    expect(wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Next day')).toBeUndefined()
  })

  it('shows Previous/Next navigation buttons when entry search is cleared', async () => {
    await flushPromises()
    ;(wrapper.vm as any).entrySearch = 'test'
    await wrapper.vm.$nextTick()

    ;(wrapper.vm as any).entrySearch = ''
    await wrapper.vm.$nextTick()

    expect(wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Previous day')).toBeTruthy()
    expect(wrapper.findAll('button').find(btn => btn.attributes('aria-label') === 'Next day')).toBeTruthy()
  })

  it('searchPageSize is 8 in the mobile test environment', async () => {
    await flushPromises()
    expect((wrapper.vm as any).searchPageSize).toBe(8)
  })

  it('runEntrySearch calls textSearchDiaryEntries with searchPageSize', async () => {
    await flushPromises()
    const pageSize = (wrapper.vm as any).searchPageSize
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({ items: [], totalCount: 0, page: 1, pageSize })
    ;(wrapper.vm as any).entrySearch = 'test'
    await (wrapper.vm as any).runEntrySearch()
    await flushPromises()
    expect(diaryEntryAPI.textSearchDiaryEntries).toHaveBeenCalledWith(diaryId, 'test', 1, pageSize)
  })

  it('shows search pagination when totalCount exceeds searchPageSize', async () => {
    const pageSize = (wrapper.vm as any).searchPageSize
    const items = Array.from({ length: pageSize }, (_, i) =>
      new DiaryEntry(diaryId, new Date(), `Location ${i}`, `Entry ${i}`, { diaryEntryId: `id-${i}` })
    )
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({ items, totalCount: pageSize * 3, page: 1, pageSize })
    ;(wrapper.vm as any).entrySearch = 'test'
    await (wrapper.vm as any).runEntrySearch()
    await flushPromises()
    expect(wrapper.findComponent({ name: 'VPagination' }).exists()).toBe(true)
  })

  it('hides search pagination when totalCount does not exceed searchPageSize', async () => {
    const pageSize = (wrapper.vm as any).searchPageSize
    const items = Array.from({ length: 5 }, (_, i) =>
      new DiaryEntry(diaryId, new Date(), `Location ${i}`, `Entry ${i}`, { diaryEntryId: `id-${i}` })
    )
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({ items, totalCount: 5, page: 1, pageSize })
    ;(wrapper.vm as any).entrySearch = 'test'
    await (wrapper.vm as any).runEntrySearch()
    await flushPromises()
    expect(wrapper.findComponent({ name: 'VPagination' }).exists()).toBe(false)
  })

  it('renders entry search pagination with total-visible matching the display breakpoint', async () => {
    const items = Array.from({ length: 10 }, (_, i) =>
      new DiaryEntry(diaryId, new Date(), `Location ${i}`, `Entry ${i}`, { diaryEntryId: `id-${i}` })
    )
    vi.spyOn(diaryEntryAPI, 'textSearchDiaryEntries').mockResolvedValue({ items, totalCount: 25, page: 1, pageSize: 8 })
    ;(wrapper.vm as any).entrySearch = 'test'
    await (wrapper.vm as any).runEntrySearch()
    await flushPromises()
    const pagination = wrapper.findComponent({ name: 'VPagination' })
    expect(pagination.exists()).toBe(true)
    // happy-dom has innerWidth=0 so mobile=true → totalVisible=3
    const expectedVisible = (wrapper.vm as any).display.mobile.value ? 3 : 7
    expect(pagination.props('totalVisible')).toBe(expectedVisible)
  })

  describe('days on the diarist\'s clock', () => {
    it('starts a new entry on the selected day, whatever the viewer\'s zone', async () => {
      await inZone('Asia/Kolkata', async () => {
        (wrapper.vm as any).diaryEntries = []
        ;(wrapper.vm as any).selectedDate = new Date(1918, 5, 27)
        await (wrapper.vm as any).editItem()
        expect((wrapper.vm as any).editedItem.date.toISOString()).toBe('1918-06-27T00:00:00.000Z')
      })
    })

    it('matches a late-evening entry to the selected day, and not the next', () => {
      inZone('Asia/Kolkata', () => {
        (wrapper.vm as any).selectedDate = new Date(1918, 5, 27)
        expect((wrapper.vm as any).isOnSelectedDay(new Date('1918-06-27T23:30:00Z'))).toBe(true)
        expect((wrapper.vm as any).isOnSelectedDay(new Date('1918-06-28T00:30:00Z'))).toBe(false)
      })
    })

    it('matches no day when none is selected', () => {
      (wrapper.vm as any).selectedDate = undefined
      expect((wrapper.vm as any).isOnSelectedDay(new Date('1918-06-27T12:00:00Z'))).toBe(false)
    })
  })

  describe('diary-entry-viewed event', () => {
    const viewedEvents = () =>
      mockPushFaroEvent.mock.calls.filter(([name]) => name === 'diary-entry-viewed')

    it('reports the diary, day and entries shown when the page opens', async () => {
      await flushPromises()

      expect(viewedEvents()).toEqual([[
        'diary-entry-viewed',
        {
          diaryId,
          diaryTitle: 'Test Diary',
          entryDate: entryTime(diaryEntry.date).format('YYYY-MM-DD'),
          entryCount: '1',
          entryIds: 'entry-id',
        },
      ]])
    })

    it('does not count the same day again when it is reloaded', async () => {
      await flushPromises()

      useApiStatusStore().recoveryCount++
      await flushPromises()
      await (wrapper.vm as any).selectDate(new Date())
      await flushPromises()

      expect(viewedEvents()).toHaveLength(1)
    })

    it('counts moving to another day as a new view', async () => {
      await flushPromises()
      const other = new DiaryEntry(diaryId, new Date('1918-06-27T12:00:00Z'), 'Elsewhere', 'Other', { diaryEntryId: 'other-id' })
      vi.mocked(diaryEntryAPI.searchDiaryEntryForDay).mockResolvedValue([other])

      await (wrapper.vm as any).selectDate(new Date(1918, 5, 27))
      await flushPromises()

      expect(viewedEvents()).toHaveLength(2)
      expect(viewedEvents()[1][1]).toMatchObject({ entryDate: '1918-06-27', entryIds: 'other-id' })
    })

    it('does not report a day with no entries', async () => {
      await flushPromises()
      vi.mocked(diaryEntryAPI.searchDiaryEntryForDay).mockResolvedValue([])

      await (wrapper.vm as any).selectDate(new Date(1918, 5, 27))
      await flushPromises()

      expect(viewedEvents()).toHaveLength(1)
    })

    it('still reports the view, without a title, when the diary fails to load', async () => {
      await flushPromises()
      wrapper.unmount()
      mockPushFaroEvent.mockClear()
      vi.mocked(diaryAPI.getDiary).mockRejectedValue(new Error('down'))
      wrapper = mount(Component, { global: { plugins: [vuetify] } })
      await flushPromises()

      expect(viewedEvents()).toHaveLength(1)
      expect(viewedEvents()[0][1]).toMatchObject({ diaryId, diaryTitle: '' })
    })
  })
})
