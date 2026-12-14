import { Component, computed, inject, signal } from '@angular/core'
import { FormsModule } from '@angular/forms'
import { getEvents } from '../core/api'
import { dateTime, fieldEntries, fieldLabel, planDelay, typeLabel } from '../core/format'
import { Session } from '../core/session'
import { EVENT_TYPES, type EventDto } from '../core/types'

@Component({
  selector: 'app-events',
  imports: [FormsModule],
  template: `
    <h1>Corporate events</h1>
    @if (delayNote()) { <p class="note">{{ delayNote() }}</p> }

    <form class="filters" (ngSubmit)="reload()">
      <label>Ticker <input name="ticker" [(ngModel)]="ticker" placeholder="e.g. THYAO" /></label>
      <label>Type
        <select name="type" [(ngModel)]="type">
          <option value="">All types</option>
          @for (t of types; track t) { <option [value]="t">{{ typeLabel(t) }}</option> }
        </select>
      </label>
      <button type="submit" [disabled]="loading()">Apply</button>
    </form>

    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    @for (e of events(); track e.id) {
      <article class="card event">
        <header>
          <span class="badge">{{ typeLabel(e.type) }}</span>
          <span class="badge" [class]="'imp-' + e.importance">{{ e.importance }}</span>
          <span class="muted">{{ dateTime(e.publishedAt) }}</span>
        </header>
        <h2>{{ e.title }}</h2>
        <p class="muted">{{ e.ticker ?? 'No ticker' }}{{ e.companyName ? ' · ' + e.companyName : '' }}</p>
        @if (e.summary) { <p>{{ e.summary }}</p> }
        @if (fieldEntries(e.fields).length) {
          <dl class="fields">
            @for (f of fieldEntries(e.fields); track f[0]) {
              <dt>{{ fieldLabel(f[0]) }}</dt><dd>{{ f[1] }}</dd>
            }
          </dl>
        }
        <footer>
          <a [href]="e.source.url" target="_blank" rel="noopener">Original disclosure (KAP)</a>
          @if (!e.translation.available) { <span class="muted"> · Translation not available</span> }
        </footer>
      </article>
    } @empty {
      @if (!loading()) { <p class="muted">No events.</p> }
    }

    @if (nextCursor()) {
      <button class="secondary" (click)="loadMore()" [disabled]="loading()">{{ loading() ? 'Loading…' : 'Load more' }}</button>
    }
  `,
})
export class EventsPage {
  private readonly session = inject(Session)

  protected readonly types = EVENT_TYPES
  protected readonly typeLabel = typeLabel
  protected readonly fieldLabel = fieldLabel
  protected readonly fieldEntries = fieldEntries
  protected readonly dateTime = dateTime

  protected ticker = ''
  protected type = ''
  protected readonly events = signal<EventDto[]>([])
  protected readonly nextCursor = signal<string | undefined>(undefined)
  protected readonly loading = signal(false)
  protected readonly error = signal<string | null>(null)
  protected readonly delayNote = computed(() => planDelay[this.session.me()?.plan ?? ''] ?? null)

  constructor() {
    void this.reload()
  }

  protected async reload() {
    this.events.set([])
    this.nextCursor.set(undefined)
    await this.load()
  }

  protected loadMore() {
    return this.load(this.nextCursor())
  }

  private async load(cursor?: string) {
    this.loading.set(true)
    this.error.set(null)
    try {
      const page = await getEvents({ ticker: this.ticker.trim().toUpperCase() || undefined, type: this.type || undefined, cursor })
      this.events.update(list => [...list, ...page.items])
      this.nextCursor.set(page.nextCursor)
    } catch (e) {
      this.error.set(e instanceof Error ? e.message : 'Events could not be loaded.')
    } finally {
      this.loading.set(false)
    }
  }
}
