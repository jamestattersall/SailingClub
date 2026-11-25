import { defineView } from '../defineView.js';
import { api } from '../api.js';
import { loadSite } from '../siteMenu.js';

// The visitor's choice to show or hide the events panel, remembered in this browser only. Storage can be blocked
// (private windows, strict settings), in which case the panel simply starts shown.
const EVENTS_KEY = 'club.home.showEvents';
const readShowEvents = () => { try { return localStorage.getItem(EVENTS_KEY) !== 'false'; } catch { return true; } };
const saveShowEvents = v => { try { localStorage.setItem(EVENTS_KEY, String(v)); } catch { /* not remembered */ } };

// The home page (no id) shows the admin's home page text; /page/{id} shows a menu item's page in the same layout.
export const HomeView = defineView('#home-tpl', id => ({
    pageId: id ? Number(id) : null,
    page: null, pageMissing: false,
    events: [], loading: true, showEvents: readShowEvents(),

    async load() {
      // Public. When an active member is signed in the server also says which events still need people.
      const events = api('/upcoming-events').then(r => { this.events = r; }).catch(() => { this.events = []; })
        .finally(() => { this.loading = false; });
      if (this.pageId) {
        try { this.page = await api(`/site/pages/${this.pageId}`); } catch { this.pageMissing = true; }
      } else {
        await loadSite();
      }
      await events;
    },
    toggleEvents() {
      this.showEvents = !this.showEvents;
      saveShowEvents(this.showEvents);
    }
}), ['id']);
