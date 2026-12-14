import { Component, effect, inject } from '@angular/core'
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router'
import { Session } from './core/session'
import packageInfo from '../../package.json'

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="topbar">
      <a class="brand" routerLink="/events">TR Market Events</a>
      @if (session.loggedIn()) {
        <nav aria-label="Main">
          <a routerLink="/events" routerLinkActive="active">Events</a>
          <a routerLink="/funds" routerLinkActive="active">Funds</a>
          <a routerLink="/account" routerLinkActive="active">Account</a>
          @if (session.isAdmin()) { <a routerLink="/admin/jobs" routerLinkActive="active">Job runs</a> }
        </nav>
        <span class="who">{{ session.me()?.username }} <span class="badge cap">{{ session.me()?.plan }}</span></span>
        <button class="secondary" (click)="logout()">Sign out</button>
      }
    </header>
    <main><router-outlet /></main>
    <footer class="muted">v{{ version }} · Data from KAP and TEFAS; English text is machine-translated, the linked original prevails.</footer>
  `,
})
export class App {
  protected readonly session = inject(Session)
  private readonly router = inject(Router)
  protected readonly version = packageInfo.version

  constructor() {
    void this.session.loadMe()
    // Session ended (401 or sign out): back to the login page.
    effect(() => {
      if (!this.session.loggedIn()) void this.router.navigateByUrl('/login')
    })
  }

  protected logout() {
    this.session.logout()
  }
}
