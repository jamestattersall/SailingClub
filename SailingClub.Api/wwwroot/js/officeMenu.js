import { reactive, computed } from 'vue';
import { useRoute } from 'vue-router';
import { api } from './api.js';
import { store, roleHas } from './store.js';
import { router } from './router.js';

// The club office side panel menu, edited by admins on the Website menus screen (Club office menu). Each item goes to a page of
// the app (#/...) or only opens its sub-items. Only top-level items show at first; a menu opens when clicked, and the one holding
// the current page is open.
export const officeMenu = reactive({ items: [], loaded: false });

let latest = 0;
export function loadOfficeMenu() {
  const n = ++latest;
  return api('/office-menu')
    .then(items => { if (n === latest) { officeMenu.items = items; officeMenu.loaded = true; } })
    .catch(() => { if (n === latest) officeMenu.loaded = true; });   // the fallback below still gives admins Website menus
}

// The route a menu link opens, and the path the menu highlights for it (meta.menu: a page that belongs under another item,
// such as a family's page under Families).
const pathOf = href => href?.startsWith('#/') ? href.slice(1).split('?')[0] : null;
const menuPath = r => r.meta?.menu ?? r.path;

// Shown when the signed-in role may open the page (the route's meta.roles); links elsewhere always show.
function allowed(href) {
  const path = pathOf(href);
  if (!path) return true;
  const roles = router.resolve(path).meta?.roles;
  return !roles || roleHas(store.user, ...roles);
}

// One level of the menu, using itself for the levels below.
export const OfficeMenuItems = {
  name: 'office-menu-items',
  template: '#office-menu-items-tpl',
  props: { items: Array, state: Object }
};

// The whole side panel menu.
export const OfficeNav = {
  template: '#office-nav-tpl',
  components: { 'office-menu-items': OfficeMenuItems },
  setup() {
    const route = useRoute();
    const open = reactive({});   // id -> true/false once clicked; until then a menu is open only if it holds the current page
    const current = computed(() => menuPath(route));

    // The visible tree for this login: pages it cannot open are left out, and so are menus left with nothing in them.
    const tree = computed(() => {
      const build = nodes => nodes.flatMap(n => {
        const children = build(n.children ?? []);
        const path = pathOf(n.href);
        const ok = n.href ? allowed(n.href) : false;
        if (!ok && !children.length) return [];
        const on = !!path && menuPath(router.resolve(path)) === current.value;
        return [{ id: n.id, label: n.label, href: ok ? n.href : null, on, holdsOn: on || children.some(c => c.holdsOn), children }];
      });
      const items = build(officeMenu.items);
      // Never lock an admin out of the menu editor: if no item links to it, it is added at the end.
      const links = nodes => nodes.some(n => pathOf(n.href) === '/website' || links(n.children));
      if (officeMenu.loaded && roleHas(store.user, 'Admin') && !links(items))
        items.push({ id: 'website', label: 'Website menus', href: '#/website', on: current.value === '/website', holdsOn: false, children: [] });
      return items;
    });

    // Click a menu to open or close it. One holding the current page starts open.
    const isOpen = n => open[n.id] ?? n.holdsOn;
    const toggle = n => { open[n.id] = !isOpen(n); };

    loadOfficeMenu();
    return { tree, state: { isOpen, toggle } };
  }
};
