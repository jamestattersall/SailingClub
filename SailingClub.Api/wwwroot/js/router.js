import { createRouter, createWebHashHistory } from 'vue-router';
import { store, roleHas, homeFor, stillJoining, canBecomeMember } from './store.js';
import { api } from './api.js';
import { HomeView } from './views/home.js';
import { ForecastView } from './views/forecast.js';
import { LoginView } from './views/login.js';
import { SignupView } from './views/signup.js';
import { CreateAccountView } from './views/createAccount.js';
import { JoinChoiceView } from './views/joinChoice.js';
import { JoinInfoView } from './views/joinInfo.js';
import { JoinPageAdminView } from './views/joinPageAdmin.js';
import { VerifyView } from './views/verify.js';
import { SetPasswordView } from './views/setPassword.js';
import { ForgotPasswordView } from './views/forgotPassword.js';
import { MembersView } from './views/members.js';
import { HouseholdsView } from './views/households.js';
import { HouseholdEditView } from './views/householdEdit.js';
import { InvoicesView } from './views/invoices.js';
import { RenewalsView } from './views/renewals.js';
import { DiscountsView } from './views/discounts.js';
import { QualificationsView } from './views/qualifications.js';
import { GroupsView } from './views/groups.js';
import { KeysView } from './views/keys.js';
import { DonationsView } from './views/donations.js';
import { BoatTypesView } from './views/boatTypes.js';
import { MembershipTypesView } from './views/membershipTypes.js';
import { BoatsView } from './views/boats.js';
import { StorageView } from './views/storage.js';
import { BoatRequestsView } from './views/boatRequests.js';
import { EventsView } from './views/events.js';
import { EventTypesView } from './views/eventTypes.js';
import { SiteMenuAdminView } from './views/siteMenuAdmin.js';
import { CarouselAdminView } from './views/carouselAdmin.js';
import { ArticlesAdminView } from './views/articlesAdmin.js';
import { GuideView } from './views/guide.js';
import { MyDetailsView } from './views/myDetails.js';
import { MeView } from './views/me.js';
import { MeInvoicesView } from './views/meInvoices.js';
import { MeDutiesView } from './views/meDuties.js';
import { MeFamilyView } from './views/meFamily.js';
import { MeBoatsView } from './views/meBoats.js';
import { BoatParkMapView } from './views/boatParkMap.js';

const staff = ['Admin', 'Secretary'];
const money = ['Admin', 'Treasurer'];
const office = ['Admin', 'Secretary', 'Treasurer'];
const member = ['Member'];
const signedIn = ['Admin', 'Secretary', 'Treasurer', 'Member'];
const admin = ['Admin'];

const NotFound = { template: '<p class="empty">Page not found. <a href="#/">Go to the start page</a></p>' };

// meta.page is the name the menus use to highlight the current page; meta.roles who may open it (none = anyone);
// meta.public pages use the club website layout; meta.acting pages are a member's own pages opened by an Admin (/as/{id}/...).
// meta.menu: the page the club office menu highlights for this one, when it has no menu item of its own.
const routes = [
  { path: '/home', component: HomeView, meta: { page: 'home', public: true } },
  // A page of text from a public menu, shown in the home page layout.
  { path: '/page/:id(\\d+)', component: HomeView, props: true, meta: { page: 'home', public: true } },
  // An article (sections, optionally FAQ style) from a public menu, by the menu item's id, in the same layout.
  { path: '/article/:id(\\d+)', component: HomeView, props: r => ({ id: r.params.id, asArticle: true }), meta: { page: 'home', public: true } },
  // The 7-day weather forecast, from the left toolbar on the home page.
  { path: '/forecast', component: ForecastView, meta: { page: 'forecast', public: true } },
  { path: '/login', component: LoginView, meta: { page: 'login', public: true } },
  { path: '/verify', component: VerifyView, props: r => ({ token: String(r.query.token ?? '') }), meta: { page: 'verify', public: true } },
  // Joining online. The Join links open the membership information page; its Apply to join button opens the form that
  // creates a login (#/signup/apply). After confirming their email the person chooses whether to ask for a boat space
  // (#/join), then sends the membership application (#/join/apply; ?boats=1 adds the boat park request).
  { path: '/signup', component: JoinInfoView, meta: { page: 'signup', public: true } },   // signed-in admins can view it too
  { path: '/signup/apply', component: CreateAccountView, meta: { page: 'signup', public: true, guestOnly: true } },
  // Also staff logins with no member record ("Become a member" in the club office): see the joining check below.
  { path: '/join', component: JoinChoiceView, meta: { page: 'signup', public: true, roles: signedIn, joining: true } },
  { path: '/join/apply', component: SignupView, props: r => ({ withBoats: r.query.boats === '1' }),
    meta: { page: 'signup', public: true, roles: signedIn, joining: true } },
  // Asks for an email address and sends a "choose a new password" link (#/set-password).
  { path: '/forgot-password', component: ForgotPasswordView, meta: { page: 'login', public: true, guestOnly: true } },
  // From the "choose your password" email: sent to family members given a login, and by Forgot your password.
  { path: '/set-password', component: SetPasswordView, props: r => ({ email: String(r.query.email ?? ''), token: String(r.query.token ?? '') }),
    meta: { page: 'setPassword', public: true } },

  // The boat park map on its own, in the club website layout (for a link on the website menus). Members only: it names boats
  // and owners. #/me/boat-park is the same page inside My details; #/office/boat-park inside the club office.
  { path: '/boat-park', component: BoatParkMapView, meta: { page: 'boatParkMap', public: true, roles: signedIn } },
  { path: '/office/boat-park', component: BoatParkMapView, meta: { page: 'boatParkMap', roles: office } },

  { path: '/members', component: MembersView, meta: { page: 'members', roles: staff } },
  // Adding a member is signing them up: the same form as the public one, without a password (they choose it from the email).
  { path: '/members/new', component: SignupView, props: { office: true }, meta: { page: 'members', roles: staff, menu: '/members' } },
  // There is no separate member record page any more: a member's own page (with the office fields on it) is the one place.
  { path: '/members/:id(\\d+)', redirect: to => `/as/${to.params.id}/me` },
  { path: '/households', component: HouseholdsView, meta: { page: 'households', roles: staff } },
  { path: '/qualifications', component: QualificationsView, meta: { page: 'qualifications', roles: admin } },
  { path: '/groups', component: GroupsView, meta: { page: 'groups', roles: staff } },
  { path: '/households/:id', component: HouseholdEditView, props: true, meta: { page: 'householdEdit', roles: staff, menu: '/households' } },
  { path: '/invoices', component: InvoicesView, meta: { page: 'invoices', roles: money } },
  { path: '/renewals', component: RenewalsView, meta: { page: 'renewals', roles: money } },
  { path: '/discounts', component: DiscountsView, meta: { page: 'discounts', roles: money } },
  { path: '/keys', component: KeysView, meta: { page: 'keys', roles: money } },
  { path: '/donations', component: DonationsView, meta: { page: 'donations', roles: money } },
  { path: '/membership-types', component: MembershipTypesView, meta: { page: 'membershipTypes', roles: money } },
  { path: '/boat-types', component: BoatTypesView, meta: { page: 'boatTypes', roles: money } },
  { path: '/boats', component: BoatsView, meta: { page: 'boats', roles: office } },
  { path: '/storage', component: StorageView, meta: { page: 'storage', roles: office } },
  // Requests for a space in the boat park. The boat park manager has an Admin login.
  { path: '/boat-requests', component: BoatRequestsView, meta: { page: 'boatRequests', roles: staff } },
  { path: '/duties', component: EventsView, meta: { page: 'duties', roles: staff } },   // the events calendar (path kept for old bookmarks)
  { path: '/event-types', component: EventTypesView, meta: { page: 'eventTypes', roles: staff } },
  { path: '/website', component: SiteMenuAdminView, meta: { page: 'website', roles: admin } },
  { path: '/website/pictures', component: CarouselAdminView, meta: { page: 'pictures', roles: admin } },
  { path: '/website/join', component: JoinPageAdminView, meta: { page: 'joinPage', roles: admin } },
  { path: '/website/articles', component: ArticlesAdminView, meta: { page: 'articles', roles: admin } },
  // The club office User guide (linked from the office's top bar). Its text is data/office-guide.txt.
  { path: '/guide', component: GuideView, meta: { page: 'guide', roles: office } },

  // My details: the parent of a member's own pages, with each page docked in it as a child. Account (#/me) is the default.
  // Staff use the same layout (the Account button), with Club office added to its links. A staff login with no member record
  // gets only Account (to change its password), Add membership and Club office.
  { path: '/me', component: MyDetailsView, meta: { roles: signedIn }, children: [
    { path: '', component: MeView, meta: { page: 'me', roles: signedIn } },
    { path: 'boats', component: MeBoatsView, meta: { page: 'meBoats', roles: member } },
    // Every member can see who is kept where; staff open it from the office menu.
    { path: 'boat-park', component: BoatParkMapView, meta: { page: 'boatParkMap', roles: signedIn } },
    { path: 'duties', component: MeDutiesView, meta: { page: 'meDuties', roles: member } },
    { path: 'invoices', component: MeInvoicesView, meta: { page: 'meInvoices', roles: member } },
    { path: 'family', component: MeFamilyView, meta: { page: 'meFamily', roles: member } }
  ] },

  // An Admin or Secretary using a member's own pages on their behalf: the same screens, with portal calls made for that member.
  // (Invoices are Admin only.)
  { path: '/as/:id(\\d+)/me', component: MeView, meta: { page: 'me', roles: staff, acting: true, menu: '/members' } },
  { path: '/as/:id(\\d+)/invoices', component: MeInvoicesView, meta: { page: 'meInvoices', roles: admin, acting: true, menu: '/members' } },
  { path: '/as/:id(\\d+)/family', component: MeFamilyView, meta: { page: 'meFamily', roles: staff, acting: true, menu: '/members' } },
  { path: '/as/:id(\\d+)/boats', component: MeBoatsView, meta: { page: 'meBoats', roles: staff, acting: true, menu: '/members' } },
  { path: '/as/:id(\\d+)/duties', component: MeDutiesView, meta: { page: 'meDuties', roles: staff, acting: true, menu: '/members' } },

  { path: '/:pathMatch(.*)*', component: NotFound, meta: { page: 'notfound' } }
];

export const router = createRouter({ history: createWebHashHistory(), routes });

function setActing(id) {
  if (store.actAs === id) return;
  store.actAs = id; store.actAsName = '';
  if (id) api(`/members/${id}`).then(r => { if (store.actAs === id) store.actAsName = `${r.firstName} ${r.lastName}`; }).catch(() => {});
}

router.beforeEach(to => {
  const home = homeFor(store.user).slice(1);
  if (to.path === '/') return store.user ? home : '/home';
  const { roles, guestOnly } = to.meta;
  if (roles) {
    if (!store.user) return '/login';
    if (!roleHas(store.user, ...roles)) return home;
  }
  if (guestOnly && store.user) return home;   // already signed in
  // A login that has not applied to join yet has no member pages; once it has applied, the joining pages are done with.
  if (stillJoining(store.user) && to.path.startsWith('/me')) return '/join';
  if (to.meta.joining && !stillJoining(store.user) && !canBecomeMember(store.user)) return '/home';
  setActing(to.meta.acting ? Number(to.params.id) : null);
});
