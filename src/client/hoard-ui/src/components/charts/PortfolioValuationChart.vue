<script setup lang="ts">
import { computed } from 'vue'
import apexchart from 'vue3-apexcharts'
import { useTheme } from 'vuetify'
import type { PortfolioValuationSeriesGroupDto } from '@/api/dtos/Portfolios/PortfolioValuationSeriesDto'

const props = withDefaults(
  defineProps<{
    series: PortfolioValuationSeriesGroupDto[]
    isLoading: boolean
    error: string | null
    variant?: 'stacked' | 'line'
    height?: number
  }>(),
  { variant: 'stacked', height: 550 }
)

const Y_AXIS_PADDING = 0.05

const theme = useTheme()
const isDark = computed(() => theme.global.current.value.dark)

const isLine = computed(() => props.variant === 'line')
const chartType = computed(() => (isLine.value ? ('line' as const) : ('area' as const)))

// The API marks gaps in the valuation history with zero-value points. Stacked areas need them to
// break the shape; a line would plunge to zero, so it joins the points either side instead.
const plottedSeries = computed(() =>
  isLine.value
    ? props.series.map((s) => ({ ...s, data: s.data.filter((p) => p.y !== 0) }))
    : props.series
)

const totalDataPoints = computed(() =>
  plottedSeries.value.reduce((sum, s) => sum + s.data.length, 0)
)

// A line needs two points to be visible
const hasEnoughData = computed(() => totalDataPoints.value >= (isLine.value ? 2 : 1))

const sortedSeries = computed(() =>
  [...plottedSeries.value].sort((a, b) => {
    const aLast = a.data.at(-1)?.y ?? 0
    const bLast = b.data.at(-1)?.y ?? 0
    return bLast - aLast
  })
)

const chartColors = computed(() =>
  sortedSeries.value.map((s) => s.color).filter((c): c is string => Boolean(c))
)

const fittedRange = computed(() => {
  const values = plottedSeries.value.flatMap((s) => s.data.map((p) => p.y))
  const lowest = Math.min(...values)
  const highest = Math.max(...values)
  // A flat series has no spread to pad, so pad relative to its value
  const padding = (highest - lowest || Math.abs(highest)) * Y_AXIS_PADDING
  return { min: lowest - padding, max: highest + padding }
})

function formatWholePounds(value: number): string {
  return value.toLocaleString('en-GB', {
    style: 'currency',
    currency: 'GBP',
    maximumFractionDigits: 0,
  })
}

const variantOptions = computed(() =>
  isLine.value
    ? {
        stroke: { curve: 'straight' as const, width: 2 },
        yaxis: {
          ...fittedRange.value,
          tickAmount: 4,
          labels: { formatter: formatWholePounds },
        },
      }
    : {
        stroke: { curve: 'straight' as const },
        yaxis: { min: 0, forceNiceScale: true },
        fill: { opacity: 0.4 },
      }
)

const chartOptions = computed(() => ({
  chart: {
    type: chartType.value,
    stacked: !isLine.value,
    background: 'transparent',
    fontFamily: 'IBM Plex Sans, sans-serif',
    animations: { enabled: false },
    ...(isLine.value ? { toolbar: { show: false }, zoom: { enabled: false } } : {}),
  },
  theme: {
    mode: isDark.value ? ('dark' as const) : ('light' as const),
  },
  dataLabels: {
    enabled: false,
  },
  xaxis: {
    type: 'datetime' as const,
    tickAmount: 6,
    labels: {
      datetimeUTC: false,
    },
  },
  legend: {
    position: 'right' as const,
  },
  ...variantOptions.value,
  ...(chartColors.value.length > 0 ? { colors: chartColors.value } : {}),
}))

const chartSeries = computed(() =>
  sortedSeries.value.map((s) => ({
    name: s.name,
    data: s.data,
  }))
)

const loadingHeight = computed(() => (isLine.value ? props.height : 300))
const emptyHeight = computed(() => (isLine.value ? props.height : 100))
</script>

<template>
  <v-alert v-if="error" type="error" variant="tonal" class="mb-4">
    {{ error }}
  </v-alert>
  <div
    v-else-if="isLoading"
    class="d-flex justify-center align-center"
    :style="{ minHeight: `${loadingHeight}px` }"
  >
    <v-progress-circular indeterminate />
  </div>
  <div
    v-else-if="!hasEnoughData"
    class="d-flex justify-center align-center text-medium-emphasis"
    :style="{ minHeight: `${emptyHeight}px` }"
  >
    Not enough valuation data to display chart
  </div>
  <apexchart
    v-else
    :type="chartType"
    :height="height"
    :options="chartOptions"
    :series="chartSeries"
  />
</template>
