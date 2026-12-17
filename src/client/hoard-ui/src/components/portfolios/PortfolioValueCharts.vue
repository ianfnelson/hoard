<script setup lang="ts">
import { computed, defineAsyncComponent, ref, watch } from 'vue'
import { usePortfolioStore } from '@/stores/portfolioStore'
import { usePortfolioValuationSeries } from '@/composables/usePortfolioValuationSeries'
import { toIsoDate } from '@/utils/dates'

const PortfolioValuationChart = defineAsyncComponent(
  () => import('@/components/charts/PortfolioValuationChart.vue')
)

const props = defineProps<{ portfolioId: number }>()

const store = usePortfolioStore()
const { series, error, fetchSeries } = usePortfolioValuationSeries()

const thirtyDaysAgo = ref('')

const thirtyDaySeries = computed(() => {
  // Points are stamped at midnight UTC, which is how a date-only string is parsed
  const start = Date.parse(thirtyDaysAgo.value)
  return series.value.map((s) => ({ ...s, data: s.data.filter((p) => p.x >= start) }))
})

const charts = computed(() => [
  { title: '30 days', series: thirtyDaySeries.value },
  { title: '1 year', series: series.value },
])

// Only true until the first response, so that a refresh leaves the existing lines in place
const isAwaitingData = computed(() => series.value.length === 0)

// Changes each time the summary tiles finish refreshing. While switching portfolio the store
// briefly still holds the previous one, which must not trigger a load. A failed first refresh
// counts, because the charts can load without the tiles.
const refreshToken = computed(() =>
  store.portfolioId === props.portfolioId ? (store.lastUpdated ?? store.error) : null
)

function loadData() {
  const today = new Date()
  const oneYearAgo = new Date(today)
  oneYearAgo.setFullYear(today.getFullYear() - 1)
  const startOfThirtyDays = new Date(today)
  startOfThirtyDays.setDate(today.getDate() - 30)

  thirtyDaysAgo.value = toIsoDate(startOfThirtyDays)

  // The 30-day values are a subset of the year's, so one request feeds both charts
  fetchSeries(props.portfolioId, toIsoDate(oneYearAgo), toIsoDate(today), 'none')
}

watch(
  refreshToken,
  (token) => {
    if (token) loadData()
  },
  { immediate: true }
)
</script>

<template>
  <v-row dense>
    <v-col v-for="chart in charts" :key="chart.title" cols="12" sm="6">
      <v-card density="compact" flat class="summary-card" height="220">
        <v-card-text class="pt-3 pb-0">
          <div class="text-caption-lg text-medium-emphasis text-center mb-2">
            {{ chart.title }}
          </div>

          <PortfolioValuationChart
            variant="line"
            :height="165"
            :series="chart.series"
            :is-loading="isAwaitingData"
            :error="error"
          />
        </v-card-text>
      </v-card>
    </v-col>
  </v-row>
</template>
