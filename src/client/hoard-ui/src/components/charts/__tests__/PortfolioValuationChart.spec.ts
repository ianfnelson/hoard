import { describe, it, expect, vi } from 'vitest'
import { nextTick } from 'vue'
import { mount } from '@vue/test-utils'
import { createVuetify } from 'vuetify'
import PortfolioValuationChart from '../PortfolioValuationChart.vue'

vi.mock('vue3-apexcharts', () => ({
  default: {
    name: 'ApexChart',
    props: ['type', 'height', 'options', 'series'],
    template: '<div class="apexchart" />',
  },
}))

const DAY = 86_400_000

function total(...values: number[]) {
  return [{ name: 'Total', color: null, data: values.map((y, i) => ({ x: i * DAY, y })) }]
}

function mountChart(props: Record<string, unknown> = {}) {
  const vuetify = createVuetify()
  const wrapper = mount(PortfolioValuationChart, {
    props: { series: total(1000, 1100), isLoading: false, error: null, ...props },
    global: { plugins: [vuetify] },
  })
  return { wrapper, vuetify, chart: () => wrapper.findComponent({ name: 'ApexChart' }) }
}

describe('PortfolioValuationChart', () => {
  describe('stacked (History tab)', () => {
    it('should be a 550px stacked area chart with a zero-based axis by default', () => {
      const { chart } = mountChart()

      expect(chart().props('type')).toBe('area')
      expect(chart().props('height')).toBe(550)

      const options = chart().props('options')
      expect(options.chart.type).toBe('area')
      expect(options.chart.stacked).toBe(true)
      expect(options.chart).not.toHaveProperty('toolbar')
      expect(options.chart).not.toHaveProperty('zoom')
      expect(options.stroke).toEqual({ curve: 'straight' })
      expect(options.yaxis).toEqual({ min: 0, forceNiceScale: true })
      expect(options.fill).toEqual({ opacity: 0.4 })
    })

    it('should keep the zeros that mark gaps', () => {
      const { chart } = mountChart({ series: total(1000, 0, 0, 1100) })

      expect(
        chart()
          .props('series')[0]
          .data.map((p: { y: number }) => p.y)
      ).toEqual([1000, 0, 0, 1100])
    })

    it('should order series by latest value and use their colours', () => {
      const { chart } = mountChart({
        series: [
          { name: 'Small', color: '#111111', data: [{ x: 0, y: 1 }] },
          { name: 'Large', color: '#222222', data: [{ x: 0, y: 9 }] },
        ],
      })

      const names = chart()
        .props('series')
        .map((s: { name: string }) => s.name)
      expect(names).toEqual(['Large', 'Small'])
      expect(chart().props('options').colors).toEqual(['#222222', '#111111'])
    })

    it('should show a spinner in place of the chart while loading', () => {
      const { wrapper, chart } = mountChart({ isLoading: true })

      expect(wrapper.find('.v-progress-circular').exists()).toBe(true)
      expect(chart().exists()).toBe(false)
    })
  })

  describe('line', () => {
    it('should be a plain unfilled line at the given height', () => {
      const { chart } = mountChart({ variant: 'line', height: 170 })

      expect(chart().props('type')).toBe('line')
      expect(chart().props('height')).toBe(170)
      expect(chart().props('options').chart.stacked).toBe(false)
      expect(chart().props('options')).not.toHaveProperty('fill')
    })

    it('should fit the y axis to the lowest and highest values with padding', () => {
      const { chart } = mountChart({ variant: 'line', series: total(1000, 1200, 1100) })

      expect(chart().props('options').yaxis).toMatchObject({ min: 990, max: 1210 })
    })

    it('should ignore gap-filling zeros in both the line and the y axis', () => {
      const { chart } = mountChart({ variant: 'line', series: total(1000, 0, 0, 1200) })

      expect(chart().props('series')[0].data).toEqual([
        { x: 0, y: 1000 },
        { x: 3 * DAY, y: 1200 },
      ])
      expect(chart().props('options').yaxis).toMatchObject({ min: 990, max: 1210 })
    })

    it('should still give a flat series some height on the y axis', () => {
      const { chart } = mountChart({ variant: 'line', series: total(1000, 1000) })

      expect(chart().props('options').yaxis).toMatchObject({ min: 950, max: 1050 })
    })

    it.each([
      ['no series', []],
      ['no points', total()],
      ['a single point', total(1000)],
      ['only zeros', total(0, 0)],
    ])('should show a message when there is %s', (_, series) => {
      const { wrapper, chart } = mountChart({ variant: 'line', series })

      expect(wrapper.text()).toContain('Not enough valuation data to display chart')
      expect(chart().exists()).toBe(false)
    })
  })

  it('should show the error in place of the chart', () => {
    const { wrapper, chart } = mountChart({ error: 'It broke' })

    expect(wrapper.text()).toContain('It broke')
    expect(chart().exists()).toBe(false)
  })

  it.each(['stacked', 'line'])('should follow the theme for the %s variant', async (variant) => {
    const { chart, vuetify } = mountChart({ variant })
    expect(chart().props('options').theme.mode).toBe('light')

    vuetify.theme.change('dark')
    await nextTick()

    expect(chart().props('options').theme.mode).toBe('dark')
  })
})
