import { Injectable, computed, signal } from '@angular/core'
import { getMe, hasSession, login, logout, onSessionExpired } from './api'
import type { Me } from './types'

// Who is logged in, shared by the shell, the route guards and the pages.
@Injectable({ providedIn: 'root' })
export class Session {
  readonly me = signal<Me | null>(null)
  readonly loggedIn = signal(hasSession())
  readonly isAdmin = computed(() => this.me()?.role === 'admin')

  constructor() {
    onSessionExpired(() => this.clear())
  }

  async login(username: string, password: string) {
    await login(username, password)
    this.loggedIn.set(true)
    await this.loadMe()
  }

  async loadMe() {
    if (!hasSession()) return
    try { this.me.set(await getMe()) } catch { /* a 401 already cleared the session */ }
  }

  logout() {
    logout()
    this.clear()
  }

  private clear() {
    this.me.set(null)
    this.loggedIn.set(false)
  }
}
