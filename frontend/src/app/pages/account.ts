import { Component, inject, signal } from '@angular/core'
import { createApiKey, getUsage, revokeApiKey } from '../core/api'
import { Session } from '../core/session'
import type { Usage } from '../core/types'

@Component({
  selector: 'app-account',
  template: `
    <h1>Account</h1>
    @if (session.me(); as me) {
      <section class="stats">
        <div><span class="muted">Username</span><strong>{{ me.username }}</strong></div>
        <div><span class="muted">Plan</span><strong class="cap">{{ me.plan }}</strong></div>
        <div><span class="muted">Role</span><strong class="cap">{{ me.role }}</strong></div>
      </section>
    }

    <h2>Usage</h2>
    @if (usage(); as u) {
      <section class="stats">
        <div><span class="muted">Today</span><strong>{{ u.usedToday }}{{ u.dailyQuota ? ' / ' + u.dailyQuota : '' }}</strong></div>
        <div><span class="muted">This month</span><strong>{{ u.usedThisMonth }}{{ u.monthlyQuota ? ' / ' + u.monthlyQuota : '' }}</strong></div>
      </section>
    }

    <h2>API key</h2>
    <p class="muted">For servers and scripts: send it as the X-Api-Key header instead of logging in. Creating a new key disables the old one at once.</p>
    @if (newKey()) {
      <div class="note">
        <p><strong>Copy this key now; it is not shown again.</strong></p>
        <code class="key">{{ newKey() }}</code>
        <button class="secondary" (click)="copy()">{{ copied() ? 'Copied' : 'Copy' }}</button>
      </div>
    }
    <div class="row">
      <button (click)="create()" [disabled]="busy()">{{ session.me()?.hasApiKey ? 'Create a new key' : 'Create API key' }}</button>
      @if (session.me()?.hasApiKey) {
        <button class="danger" (click)="revoke()" [disabled]="busy()">Revoke key</button>
      }
    </div>
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    <p class="muted">API reference: <a href="/scalar" target="_blank" rel="noopener">/scalar</a></p>
  `,
})
export class AccountPage {
  protected readonly session = inject(Session)
  protected readonly usage = signal<Usage | null>(null)
  protected readonly newKey = signal<string | null>(null)
  protected readonly copied = signal(false)
  protected readonly busy = signal(false)
  protected readonly error = signal<string | null>(null)

  constructor() {
    void this.refresh()
  }

  protected async create() {
    await this.run(async () => {
      this.newKey.set((await createApiKey()).apiKey)
      this.copied.set(false)
    })
  }

  protected async revoke() {
    await this.run(async () => {
      await revokeApiKey()
      this.newKey.set(null)
    })
  }

  protected async copy() {
    try {
      await navigator.clipboard.writeText(this.newKey() ?? '')
      this.copied.set(true)
    } catch { /* clipboard blocked: the key is still visible to copy by hand */ }
  }

  private async run(action: () => Promise<void>) {
    this.busy.set(true)
    this.error.set(null)
    try {
      await action()
      await this.refresh()
    } catch (e) {
      this.error.set(e instanceof Error ? e.message : 'The request failed.')
    } finally {
      this.busy.set(false)
    }
  }

  private async refresh() {
    await this.session.loadMe()
    try { this.usage.set(await getUsage()) } catch { /* usage is optional on this page */ }
  }
}
