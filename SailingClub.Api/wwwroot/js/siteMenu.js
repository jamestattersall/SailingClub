import { reactive } from 'vue';
import { api } from './api.js';

// The public site's menus and home page text, edited by admins on the Website menus screen (#/website).
// top: menus along the top of the page (at most four); left: menus in the toolbar down the left of the home page.
// pictures: the home page carousel, in order (url, description).
export const site = reactive({ top: [], left: [], home: null, pictures: [], loaded: false });

// force: load again even if loaded (after an edit, or signing in or out, as members-only menus depend on who is signed in).
// A forced load never reuses one already on its way, which may have been asked for before the change; only the latest counts.
let pending = null;
let latest = 0;
export function loadSite(force = false) {
  if (site.loaded && !force) return Promise.resolve();
  if (pending && !force) return pending;
  const n = ++latest;
  pending = api('/site')
    .then(r => {
      if (n !== latest) return;
      site.top = r.top; site.left = r.left; site.home = r.home; site.pictures = r.pictures ?? []; site.loaded = true;
    })
    .catch(() => { /* the site still works without menus */ })
    .finally(() => { if (n === latest) pending = null; });
  return pending;
}
