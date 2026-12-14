import { Component, signal } from '@angular/core'
import { FormsModule } from '@angular/forms'
import { RouterLink } from '@angular/router'
import { getFunds } from '../core/api'
import type { FundDto } from '../core/types'

@Component({
  selector: 'app-funds',
  imports: [FormsModule, RouterLink],
  template: `
    <h1>Funds (TEFAS)</h1>

    <form class="filters" (ngSubmit)="reload()">
      <label>Manager <input name="manager" [(ngModel)]="manager" placeholder="e.g. Portföy" /></label>
      <button type="submit" [disabled]="loading()">Apply</button>
    </form>

    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    <table>
      <thead><tr><th>Code</th><th>Name</th><th>Manager</th><th>Type</th><th>Currency</th></tr></thead>
      <tbody>
        @for (f of funds(); track f.code) {
          <tr>
            <td><a [routerLink]="['/funds', f.code]">{{ f.code }}</a></td>
            <td>{{ f.name }}</td>
            <td>{{ f.manager ?? '-' }}</td>
            <td>{{ f.type ?? '-' }}</td>
            <td>{{ f.currency }}</td>
          </tr>
        } @empty {
          @if (!loading()) { <tr><td colspan="5" class="muted">No funds.</td></tr> }
        }
      </tbody>
    </table>

    @if (nextCursor()) {
      <button class="secondary" (click)="load(nextCursor())" [disabled]="loading()">{{ loading() ? 'Loading…' : 'Load more' }}</button>
    }
  `,
})
export class FundsPage {
  protected manager = ''
  protected readonly funds = signal<FundDto[]>([])
  protected readonly nextCursor = signal<string | undefined>(undefined)
  protected readonly loading = signal(false)
  protected readonly error = signal<string | null>(null)

  constructor() {
    void this.reload()
  }

  protected async reload() {
    this.funds.set([])
    this.nextCursor.set(undefined)
    await this.load()
  }

  protected async load(cursor?: string) {
    this.loading.set(true)
    this.error.set(null)
    try {
      const page = await getFunds({ manager: this.manager.trim() || undefined, cursor })
      this.funds.update(list => [...list, ...page.items])
      this.nextCursor.set(page.nextCursor)
    } catch (e) {
      this.error.set(e instanceof Error ? e.message : 'Funds could not be loaded.')
    } finally {
      this.loading.set(false)
    }
  }
}
