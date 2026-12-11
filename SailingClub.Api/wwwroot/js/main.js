import { createApp, computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import { api, ensureCsrf } from './api.js';
import { store, roleHas, homeFor, accountLink, canBecomeMember } from './store.js';
import { router } from './router.js';
import { site, loadSite } from './siteMenu.js';
import { OfficeNav } from './officeMenu.js';
import { renderText } from './markup.js';
import { MemberEditView } from './views/memberEdit.js';

const gbp = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP' });
const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
const dayLong = new Intl.DateTimeFormat('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });

// Signs out and goes to the public home page. Used by the layout and by pages (e.g. My details).
async function logout() {
  await api('/auth/logout', { method: 'POST' });
  store.user = null; store.actAs = null; await ensureCsrf();
  router.push('/home');
}

async function boot() {
  await ensureCsrf();
  try { store.user = await api('/auth/me'); } catch { store.user = null; }
  loadSite();   // menus fill in when they arrive; nothing waits for them
  // Members-only menus depend on who is signed in, so load the menus again whenever that changes.
  watch(() => store.user?.email ?? null, () => loadSite(true));

  // The root component renders the layout in index.html (#app); each page is a <router-view>.
  const app = createApp({
    setup() {
      const route = useRoute();
      const menuOpen = ref(false);
      watch(() => route.fullPath, () => { menuOpen.value = false; });
      return {
        route, menuOpen,
        page: computed(() => route.meta.page ?? ''),
        isPublic: computed(() => !!route.meta.public),
        // My details (#/me and its child pages) draws its own layout for everyone, staff included.
        inMyDetails: computed(() => route.matched[0]?.path === '/me'),
        homeLink: () => homeFor(store.user),
        accountLink: () => accountLink
      };
    }
  });
  app.use(router);
  app.component('member-record', MemberEditView);   // office fields (name, email, address, status, login) shown on a member's page
  // A boat's details and insurance, inside a form's .grid: the membership application's boat request and My boats.
  // typeLocked: the type (which sets the storage fee) is already set, so it is shown but cannot be changed.
  app.component('boat-fields', { template: '#boat-fields-tpl',
    props: { boat: Object, boatTypes: Array, typeLocked: Boolean, typeName: String } });
  // A public-site menu and its sub-menus, at any depth (it uses itself for the sub-menus).
  // mode 'bar': drop-downs, for the top of the page; 'tree': expanding sections, for the left toolbar.
  app.component('menu-items', { template: '#menu-items-tpl', props: { items: Array, mode: { type: String, default: 'bar' } } });
  // The club office side panel menu (edited on Website menus, Club office menu).
  app.component('office-nav', OfficeNav);
  // Available in every template.
  Object.assign(app.config.globalProperties, {
    store,
    site,
    renderText,
    money: n => gbp.format(n),
    fmtDate: d => day.format(new Date(d)),
    fmtDay: d => dayLong.format(new Date(d)),
    can: (...roles) => roleHas(store.user, ...roles),
    // A member's login with no staff role: they get the member's version of the side panel.
    memberOnly: () => roleHas(store.user, 'Member') && !roleHas(store.user, 'Admin', 'Secretary', 'Treasurer'),
    // A staff login with no member record: offered Become a member in the club office.
    canBecomeMember: () => canBecomeMember(store.user),
    // The club office's start page for staff (the Club office button on the home page welcome).
    officeLink: () => homeFor(store.user),
    logout
  });
  await router.isReady();
  app.mount('#app');
  window.__clubReady = true;
}

boot().catch(err => {
  console.error('Startup failed', err);
  const el = document.getElementById('app');
  el.removeAttribute('v-cloak');
  el.textContent = 'The app failed to start: ' + (err?.message ?? JSON.stringify(err));
});
