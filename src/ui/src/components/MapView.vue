<template>
  <div class="map-wrapper">
    <div v-if="status === 'loading'" class="map-component-placeholder" :style="heightStyle">
      <v-progress-circular color="red" indeterminate />
    </div>
    <div v-else-if="status === 'not-found'" class="map-component-placeholder map-not-found" :style="heightStyle">
      <v-icon color="grey">$mdi-map-marker-off</v-icon>
      <span class="text-body-small text-grey">Location not found</span>
    </div>
    <div v-else-if="status === 'error'" class="map-component-placeholder map-error" :style="heightStyle">
      <v-icon color="grey">$mdi-map-off</v-icon>
      <span class="text-body-small text-grey">Map unavailable</span>
    </div>
    <div
      ref="mapContainer"
      class="map-container"
      :class="{ 'map-hidden': status !== 'ready' }"
      :style="heightStyle"
    />
  </div>
</template>

<script setup lang="ts">
  import 'leaflet/dist/leaflet.css'
  import L from 'leaflet'
  import { getAppConfigField } from '@/utils/appConfig'
  import { mapInteraction } from '@/utils/mapInteraction'
  import { useLeafletMap } from '@/composables/useLeafletMap'

  const props = defineProps<{
    location: string
    /** Pan and zoom with the pointer; off for maps inline with the page. */
    interactive?: boolean
    /** A CSS height for the map, instead of the app's --cc-map-height. */
    height?: string
  }>()

  const { mapContainer, status, heightStyle, clearMap, setMap } = useLeafletMap(props)

  async function initMap () {
    if (!props.location) {
      return
    }

    status.value = 'loading'

    try {
      const apiBase = getAppConfigField('VITE_API')
      const response = await fetch(
        `${apiBase}v1/MapTile/Geocode?q=${encodeURIComponent(props.location)}`
      )

      if (!response.ok) {
        status.value = 'not-found'
        return
      }

      const result = await response.json()
      const lat: number = result.lat
      const lon: number = result.lon
      status.value = 'ready'

      // Wait for Vue to remove the map-hidden class before Leaflet measures dimensions
      await nextTick()

      clearMap()

      const leafletMap = setMap(L.map(mapContainer.value!, mapInteraction(props.interactive)).setView([lat, lon], 13))
      L.tileLayer(`${apiBase}v1/MapTile/Tile/osm/{z}/{x}/{y}`, {
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
      }).addTo(leafletMap)
      L.marker([lat, lon]).addTo(leafletMap)
    } catch {
      status.value = 'error'
    }
  }

  onMounted(() => {
    void initMap()
  })

  watch(() => props.location, () => {
    void initMap()
  })
</script>

<style scoped>
  .map-wrapper {
    width: 100%;
    isolation: isolate;
  }

  .map-container {
    width: 100%;
    height: var(--cc-map-height);
  }

  .map-hidden {
    display: none;
  }
</style>
