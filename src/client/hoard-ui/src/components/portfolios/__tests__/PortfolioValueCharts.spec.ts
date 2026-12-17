import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createVuetify } from 'vuetify'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import PortfolioValueCharts from '../PortfolioValueCharts.vue'
import { usePortfolioStore } from '@/stores/portfolioStore'
import { getPortfolioValuationSeries } from '@/api/portfoliosApi'

vi.mock('@/api/portfoliosApi')
vi.mock('@/composables/useSignalRSubscription', () => ({
  useSignalRSubscription: () => ({ subscribe: vi.fn(), unsubscribe: vi.fn() }),
}))
vi.mock('vue3-apexcharts', () => ({
  default: {
    name: 'ApexChart',
    props: ['type', 'height', 'options', 'series'],
    template: '<div class="apexchart" />',
  },
}))

const fetchMock = vi.mocked(getPortfolioValuationSeries)

function point(date: string, y: number) {
  return { x: Date.parse(date), y }
}

function respondWith(...data: { x: number; y: number }[]) {
  return { series: [{ name: 'Total', color: null, data }] }
}

const yearOfData = respondWith(
  point('2025-12-17', 800),
  point('2026-11-16', 900),
  point('2026-11-17', 1000),
  point('2026-12-17', 1200)
)

let pinia: Pinia

async function settle() {
  await flushPromises()
  await vi.dynamicImportSettled()
  await flushPromises()
}

async function mountCharts(portfolioId = 1) {
  const wrapper = mount(PortfolioValueCharts, {
    props: { portfolioId },
    global: { plugins: [createVuetify(), pinia] },
  })
  await settle()
  return {
    wrapper,
    boxes: () => wrapper.findAll('.summary-card'),
    charts: () => wrapper.findAllComponents({ name: 'ApexChart' }),
  }
}

describe('PortfolioValueCharts', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'], now: new Date('2026-12-17T12:00:00') })
    vi.clearAllMocks()
    fetchMock.mockResolvedValue(yearOfData)

    pinia = createPinia()
    setActivePinia(pinia)
    const store = usePortfolioStore()
    store.portfolioId = 1
    store.lastUpdated = new Date()
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('should request the ungrouped total for the year ending today, once', async () => {
    await mountCharts()

    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledWith(
      1,
      { from: '2025-12-17', to: '2026-12-17', disaggregateBy: 'none' },
      expect.any(AbortSignal)
    )
  })

  it('should show the last 30 days, then the whole year', async () => {
    const { boxes, charts } = await mountCharts()

    expect(boxes().map((b) => b.text())).toEqual(['30 days', '1 year'])

    const [thirtyDays, oneYear] = charts()
    expect(thirtyDays!.props('series')[0].data).toEqual([
      point('2026-11-17', 1000),
      point('2026-12-17', 1200),
    ])
    expect(oneYear!.props('series')[0].data).toEqual(yearOfData.series[0]!.data)
  })

  it('should fit each y axis to its own period', async () => {
    const { charts } = await mountCharts()

    const [thirtyDays, oneYear] = charts()
    expect(thirtyDays!.props('options').yaxis).toMatchObject({ min: 990, max: 1210 })
    expect(oneYear!.props('options').yaxis).toMatchObject({ min: 780, max: 1220 })
  })

  it('should reload when the tiles refresh, keeping the lines visible meanwhile', async () => {
    const { wrapper, charts } = await mountCharts()

    let respond!: (value: typeof yearOfData) => void
    fetchMock.mockReturnValue(new Promise((resolve) => (respond = resolve)))
    usePortfolioStore().lastUpdated = new Date('2026-12-17T12:05:00')
    await settle()

    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(charts()).toHaveLength(2)
    expect(wrapper.find('.v-progress-circular').exists()).toBe(false)

    respond(respondWith(point('2026-12-16', 1200), point('2026-12-17', 1300)))
    await settle()

    expect(charts()[0]!.props('series')[0].data.at(-1)).toEqual(point('2026-12-17', 1300))
  })

  it('should move the periods on when a refresh happens on a later day', async () => {
    await mountCharts()

    vi.setSystemTime(new Date('2026-12-18T09:00:00'))
    usePortfolioStore().lastUpdated = new Date()
    await settle()

    expect(fetchMock).toHaveBeenLastCalledWith(
      1,
      { from: '2025-12-18', to: '2026-12-18', disaggregateBy: 'none' },
      expect.any(AbortSignal)
    )
  })

  it('should load once for the new portfolio after the store has switched to it', async () => {
    const { wrapper } = await mountCharts(2)
    const store = usePortfolioStore()

    expect(fetchMock).not.toHaveBeenCalled()
    expect(wrapper.findAll('.v-progress-circular')).toHaveLength(2)

    store.lastUpdated = null
    store.portfolioId = 2
    await settle()
    expect(fetchMock).not.toHaveBeenCalled()

    store.lastUpdated = new Date()
    await settle()
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(fetchMock.mock.calls[0]![0]).toBe(2)
  })

  it('should still load when the tiles fail to load', async () => {
    const store = usePortfolioStore()
    store.lastUpdated = null
    store.error = 'Failed to load portfolio data'

    const { charts } = await mountCharts()

    expect(charts()).toHaveLength(2)
  })

  it('should show a message only in the box that has no data', async () => {
    fetchMock.mockResolvedValue(respondWith(point('2026-01-01', 800), point('2026-01-02', 900)))

    const { boxes, charts } = await mountCharts()

    expect(boxes()[0]!.text()).toContain('Not enough valuation data to display chart')
    expect(boxes()[1]!.text()).not.toContain('Not enough valuation data')
    expect(charts()).toHaveLength(1)
  })

  it('should show an error in both boxes, and recover on the next refresh', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    fetchMock.mockRejectedValueOnce(new Error('fail'))

    const { boxes, charts } = await mountCharts()

    for (const box of boxes()) {
      expect(box.text()).toContain('Failed to load portfolio valuation series')
    }

    usePortfolioStore().lastUpdated = new Date('2026-12-17T12:05:00')
    await settle()

    expect(charts()).toHaveLength(2)
  })
})
