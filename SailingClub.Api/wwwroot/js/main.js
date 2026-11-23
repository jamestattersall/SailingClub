import { createApp, computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import { api, ensureCsrf } from './api.js';
import { store, roleHas, homeFor } from './store.js';
import { router } from './router.js';
import { siteMenu } from './siteMenu.js';
import { MemberEditView } from './views/memberEdit.js';

const gbp = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP' });
const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
const dayLong = new Intl.DateTimeFormat('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });

async function boot() {
  await ensureCsrf();
  try { store.user = await api('/auth/me'); } catch { store.user = null; }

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
        siteMenu: () => siteMenu(store.user),
        homeLink: () => homeFor(store.user),
        async logout() {
          await api('/auth/logout', { method: 'POST' });
          store.user = null; store.actAs = null; await ensureCsrf();
          router.push('/home');
        }
      };
    }
  });
  app.use(router);
  app.component('member-record', MemberEditView);   // office fields (name, email, address, status, login) shown on a member's page
  // Available in every template.
  Object.assign(app.config.globalProperties, {
    store,
    money: n => gbp.format(n),
    fmtDate: d => day.format(new Date(d)),
    fmtDay: d => dayLong.format(new Date(d)),
    can: (...roles) => roleHas(store.user, ...roles)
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
