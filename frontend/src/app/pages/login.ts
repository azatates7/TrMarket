import { Component, inject, signal } from '@angular/core'
import { FormsModule } from '@angular/forms'
import { Router } from '@angular/router'
import { ApiError } from '../core/api'
import { Session } from '../core/session'

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <section class="card narrow">
      <h1>Sign in</h1>
      <p class="muted">Turkish corporate events and fund data, in English.</p>
      <form (ngSubmit)="submit()">
        <label for="username">Username</label>
        <input id="username" name="username" autocomplete="username" [(ngModel)]="username" required />
        <label for="password">Password</label>
        <input id="password" name="password" type="password" autocomplete="current-password" [(ngModel)]="password" required />
        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        <button type="submit" [disabled]="busy() || !username || !password">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
      </form>
    </section>
  `,
})
export class LoginPage {
  private readonly session = inject(Session)
  private readonly router = inject(Router)

  protected username = ''
  protected password = ''
  protected readonly busy = signal(false)
  protected readonly error = signal<string | null>(null)

  protected async submit() {
    this.busy.set(true)
    this.error.set(null)
    try {
      await this.session.login(this.username.trim(), this.password)
      await this.router.navigateByUrl('/events')
    } catch (e) {
      const status = e instanceof ApiError ? e.status : 0
      this.error.set(status === 401 ? 'Wrong username or password.'
        : status === 429 ? 'Too many attempts. Try again in a minute.'
        : 'Sign-in failed. Try again later.')
    } finally {
      this.busy.set(false)
    }
  }
}
