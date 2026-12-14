import { Component, signal } from '@angular/core'
import { FormsModule } from '@angular/forms'
import { getJobRuns } from '../core/api'
import { dateTime } from '../core/format'
import type { JobRun } from '../core/types'

const JOBS = ['kap-ingest', 'kap-company-sync', 'tefas-daily', 'enrichment', 'webhook-dispatch', 'job-run-retention']

@Component({
  selector: 'app-admin-jobs',
  imports: [FormsModule],
  template: `
    <h1>Job runs</h1>
    <p class="muted">Runs that processed records or failed, last 30 days. Empty runs are not recorded.</p>

    <form class="filters" (ngSubmit)="load()">
      <label>Job
        <select name="job" [(ngModel)]="job">
          <option value="">All jobs</option>
          @for (j of jobs; track j) { <option [value]="j">{{ j }}</option> }
        </select>
      </label>
      <button type="submit" [disabled]="loading()">Apply</button>
    </form>

    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    <table>
      <thead><tr><th>Job</th><th>Started</th><th>Duration</th><th>Result</th><th>Processed</th><th>Error</th></tr></thead>
      <tbody>
        @for (r of runs(); track r.startedAt + r.job) {
          <tr>
            <td>{{ r.job }}</td>
            <td>{{ dateTime(r.startedAt) }}</td>
            <td>{{ seconds(r) }} s</td>
            <td><span class="badge" [class.imp-high]="!r.succeeded">{{ r.succeeded ? 'OK' : 'Failed' }}</span></td>
            <td>{{ r.processed }}</td>
            <td class="wrap">{{ r.error ?? '' }}</td>
          </tr>
        } @empty {
          @if (!loading()) { <tr><td colspan="6" class="muted">No runs recorded.</td></tr> }
        }
      </tbody>
    </table>
  `,
})
export class AdminJobsPage {
  protected readonly jobs = JOBS
  protected readonly dateTime = dateTime
  protected job = ''
  protected readonly runs = signal<JobRun[]>([])
  protected readonly loading = signal(false)
  protected readonly error = signal<string | null>(null)

  constructor() {
    void this.load()
  }

  protected seconds(r: JobRun) {
    return ((new Date(r.finishedAt).getTime() - new Date(r.startedAt).getTime()) / 1000).toFixed(1)
  }

  protected async load() {
    this.loading.set(true)
    this.error.set(null)
    try {
      this.runs.set(await getJobRuns(this.job || undefined))
    } catch (e) {
      this.error.set(e instanceof Error ? e.message : 'Job runs could not be loaded.')
    } finally {
      this.loading.set(false)
    }
  }
}
