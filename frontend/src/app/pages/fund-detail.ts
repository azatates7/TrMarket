import { Component, computed, input, signal, effect } from '@angular/core'
import { RouterLink } from '@angular/router'
import { ApiError, getFund, getFundMetrics, getFundPrices } from '../core/api'
import { percent } from '../core/format'
import type { FundDetail, FundMetrics, FundPrices } from '../core/types'

@Component({
  selector: 'app-fund-detail',
  imports: [RouterLink],
  template: `
    <p><a routerLink="/funds">← All funds</a></p>
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    @if (detail(); as d) {
      <h1>{{ d.fund.code }} · {{ d.fund.name }}</h1>
      <p class="muted">{{ d.fund.manager ?? 'Unknown manager' }} · {{ d.fund.currency }}</p>

      <section class="stats">
        <div><span class="muted">Last price</span><strong>{{ d.lastPrice ?? '-' }}</strong><small>{{ d.lastPriceDate ?? '' }}</small></div>
        <div><span class="muted">1 month</span><strong>{{ percent(d.returnsPercent.oneMonth) }}</strong></div>
        <div><span class="muted">3 months</span><strong>{{ percent(d.returnsPercent.threeMonths) }}</strong></div>
        <div><span class="muted">Year to date</span><strong>{{ percent(d.returnsPercent.yearToDate) }}</strong></div>
        <div><span class="muted">1 year</span><strong>{{ percent(d.returnsPercent.oneYear) }}</strong></div>
      </section>

      <h2>Risk (1 year)</h2>
      @if (metrics(); as m) {
        <section class="stats">
          <div><span class="muted">Volatility</span><strong>{{ percent(m.volatilityOneYearPercent) }}</strong></div>
          <div><span class="muted">Max drawdown</span><strong>{{ percent(m.maxDrawdownOneYearPercent) }}</strong></div>
          <div><span class="muted">Observations</span><strong>{{ m.observations }}</strong></div>
        </section>
      } @else if (metricsNote()) {
        <p class="note">{{ metricsNote() }}</p>
      }

      <h2>Latest prices</h2>
      <table>
        <thead><tr><th>Date</th><th>Price</th></tr></thead>
        <tbody>
          @for (p of latestPrices(); track p.date) {
            <tr><td>{{ p.date }}</td><td>{{ p.price }}</td></tr>
          } @empty {
            <tr><td colspan="2" class="muted">No prices yet.</td></tr>
          }
        </tbody>
      </table>
    }
  `,
})
export class FundDetailPage {
  // Bound from the route parameter (withComponentInputBinding).
  readonly code = input.required<string>()

  protected readonly percent = percent
  protected readonly detail = signal<FundDetail | null>(null)
  protected readonly prices = signal<FundPrices | null>(null)
  protected readonly metrics = signal<FundMetrics | null>(null)
  protected readonly metricsNote = signal<string | null>(null)
  protected readonly error = signal<string | null>(null)
  protected readonly latestPrices = computed(() => [...(this.prices()?.prices ?? [])].reverse().slice(0, 30))

  constructor() {
    effect(() => void this.load(this.code()))
  }

  private async load(code: string) {
    this.error.set(null)
    try {
      const [detail, prices] = await Promise.all([getFund(code), getFundPrices(code)])
      this.detail.set(detail)
      this.prices.set(prices)
    } catch (e) {
      this.error.set(e instanceof ApiError && e.status === 404 ? 'Fund not found.' : 'Fund could not be loaded.')
      return
    }

    try {
      this.metrics.set(await getFundMetrics(code))
    } catch (e) {
      this.metricsNote.set(e instanceof ApiError && e.status === 403 ? 'Risk metrics are available on the Pro and Business plans.' : 'Metrics could not be loaded.')
    }
  }
}
