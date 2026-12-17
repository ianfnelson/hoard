import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createVuetify } from 'vuetify'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import PortfolioHistoryPage from '../PortfolioHistoryPage.vue'
import { getPortfolioValuationSeries } from '@/api/portfoliosApi'

vi.mock('@/api/portfoliosApi')
vi.mock('vue3-apexcharts', () => ({
  default: {
    name: 'ApexChart',
    props: ['type', 'height', 'options', 'series'],
    template: '<div class="apexchart" />',
  },
}))

const fetchMock = vi.mocked(getPortfolioValuationSeries)

async function settle() {
  await flushPromises()
  await vi.dynamicImportSettled()
  await flushPromises()
}

async function mountPage(query = '') {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/portfolios/:id/history', component: PortfolioHistoryPage }],
  })
  await router.push(`/portfolios/7/history${query}`)

  const wrapper = mount(PortfolioHistoryPage, {
    props: { id: '7' },
    global: { plugins: [createVuetify(), pinia, router] },
  })
  await settle()
  return { wrapper, router, chart: () => wrapper.findComponent({ name: 'ApexChart' }) }
}

describe('PortfolioHistoryPage', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'], now: new Date('2026-12-17T12:00:00') })
    vi.clearAllMocks()
    fetchMock.mockResolvedValue({
      series: [{ name: 'Total', color: null, data: [{ x: 0, y: 1000 }] }],
    })
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('should load the last year as a full-height stacked area chart', async () => {
    const { chart } = await mountPage()

    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledWith(
      7,
      { from: '2025-12-17', to: '2026-12-17', disaggregateBy: 'none' },
      expect.any(AbortSignal)
    )
    expect(chart().props('type')).toBe('area')
    expect(chart().props('height')).toBe(550)
    expect(chart().props('options').yaxis.min).toBe(0)
  })

  it('should load the period and grouping given in the querystring', async () => {
    await mountPage('?from=2024-01-01&to=2024-06-30&disaggregateBy=accounts')

    expect(fetchMock).toHaveBeenCalledWith(
      7,
      { from: '2024-01-01', to: '2024-06-30', disaggregateBy: 'accounts' },
      expect.any(AbortSignal)
    )
  })

  it('should replace the chart with a spinner and reload when Load is clicked', async () => {
    const { wrapper, router, chart } = await mountPage()
    fetchMock.mockReturnValue(new Promise(() => {}))

    await wrapper.find('input[type="date"]').setValue('2026-06-01')
    expect(fetchMock).toHaveBeenCalledTimes(1)

    const loadButton = wrapper.findAll('button').find((b) => b.text() === 'Load')
    await loadButton!.trigger('click')
    await settle()

    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(fetchMock.mock.lastCall![1]).toMatchObject({ from: '2026-06-01' })
    expect(router.currentRoute.value.query.from).toBe('2026-06-01')
    expect(chart().exists()).toBe(false)
    expect(wrapper.find('.v-progress-circular').exists()).toBe(true)
  })
})
