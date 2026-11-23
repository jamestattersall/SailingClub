import { defineView } from '../defineView.js';
import { api } from '../api.js';
import { homeCards } from '../siteMenu.js';

export const HomeView = defineView('#home-tpl', () => ({
    cards: homeCards, events: [], loading: true,
    // Public. When an active member is signed in the server also says which events still need people.
    async load() {
      try { this.events = await api('/upcoming-events'); }
      catch { this.events = []; }
      finally { this.loading = false; }
    }
}));
