import { inject } from '@angular/core'
import { Router, type Routes } from '@angular/router'
import { Session } from './core/session'
import { AccountPage } from './pages/account'
import { AdminJobsPage } from './pages/admin-jobs'
import { EventsPage } from './pages/events'
import { FundDetailPage } from './pages/fund-detail'
import { FundsPage } from './pages/funds'
import { LoginPage } from './pages/login'

// Guards only shape the UI; the API enforces login, plan and role on every request anyway.
const signedIn = () => inject(Session).loggedIn() || inject(Router).parseUrl('/login')
const signedOut = () => !inject(Session).loggedIn() || inject(Router).parseUrl('/events')
const admin = async () => {
  const session = inject(Session)
  if (!session.me()) await session.loadMe()
  return session.isAdmin() || inject(Router).parseUrl('/events')
}

export const routes: Routes = [
  { path: 'login', component: LoginPage, canActivate: [signedOut], title: 'Sign in · TR Market Events' },
  { path: 'events', component: EventsPage, canActivate: [signedIn], title: 'Events · TR Market Events' },
  { path: 'funds', component: FundsPage, canActivate: [signedIn], title: 'Funds · TR Market Events' },
  { path: 'funds/:code', component: FundDetailPage, canActivate: [signedIn], title: 'Fund · TR Market Events' },
  { path: 'account', component: AccountPage, canActivate: [signedIn], title: 'Account · TR Market Events' },
  { path: 'admin/jobs', component: AdminJobsPage, canActivate: [signedIn, admin], title: 'Job runs · TR Market Events' },
  { path: '', pathMatch: 'full', redirectTo: 'events' },
  { path: '**', redirectTo: 'events' },
]
