import { reactive } from 'vue';
import { api } from './api.js';

// The public site's menus and home page text, edited by admins on the Website menus screen (#/website).
// top: menus along the top of the page (at most four); left: menus in the toolbar down the left of the home page.
// pictures: the home page carousel, in order (url, description).
export const site = reactive({ top: [], left: [], home: null, pictures: [], loaded: false });

let pending = null;
export function loadSite(force = false) {
  if (site.loaded && !force) return Promise.resolve();
  pending ??= api('/site')
    .then(r => { site.top = r.top; site.left = r.left; site.home = r.home; site.pictures = r.pictures ?? []; site.loaded = true; })
    .catch(() => { /* the site still works without menus */ })
    .finally(() => { pending = null; });
  return pending;
}
