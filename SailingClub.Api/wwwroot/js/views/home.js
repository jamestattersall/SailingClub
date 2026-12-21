import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { store, toast } from '../store.js';
import { loadSite } from '../siteMenu.js';

// The visitor's choice to show or hide the events and welcome panels, remembered in this browser only. Storage can be
// blocked (private windows, strict settings), in which case the panels simply start shown.
const EVENTS_KEY = 'club.home.showEvents';
const WELCOME_KEY = 'club.home.showWelcome';
const readShown = key => { try { return localStorage.getItem(key) !== 'false'; } catch { return true; } };
const saveShown = (key, v) => { try { localStorage.setItem(key, String(v)); } catch { /* not remembered */ } };

const SLIDE_MS = 7000;   // how long each carousel picture shows
const WIND_REFRESH_MS = 5 * 60 * 1000;   // the wind is fetched again this often (the server asks Ecowitt at most every 2 minutes)
// Compass points in words, for screen readers and the "From the ..." line.
const COMPASS_WORDS = {
  N: 'north', NNE: 'north-north-east', NE: 'north-east', ENE: 'east-north-east', E: 'east', ESE: 'east-south-east',
  SE: 'south-east', SSE: 'south-south-east', S: 'south', SSW: 'south-south-west', SW: 'south-west', WSW: 'west-south-west',
  W: 'west', WNW: 'west-north-west', NW: 'north-west', NNW: 'north-north-west'
};
// People who ask their device for less motion get the first picture, still; they can still step through or press play.
const reducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

// The home page (no id) shows the admin's home page text; /page/{id} shows a menu item's page in the same layout, and
// /article/{id} (asArticle) the article a menu item shows.
export const HomeView = defineView('#home-tpl', (id, asArticle) => ({
    pageId: id ? Number(id) : null,
    page: null, pageMissing: false, pageError: '',
    // An article: its heading, layout ('Expanded', or 'Collapsed' for FAQ style) and sections. In FAQ style each section
    // is a <details>, so it opens and closes without any code; openAll() opens or closes every one at once.
    isArticle: !!asArticle, article: null,
    // Hide article shows the pictures behind it. Not remembered: an article opened from the menu always starts shown.
    showArticle: true,
    articleHidden() { return !!this.article && !this.showArticle; },
    toggleArticle() { this.showArticle = !this.showArticle; },
    openAll(open) { document.querySelectorAll('details.article-section').forEach(d => { d.open = open; }); },
    events: [], moreEvents: false, allEvents: false, loading: true, showEvents: readShown(EVENTS_KEY), showWelcome: readShown(WELCOME_KEY),

    slide: 0, playing: !reducedMotion(), timer: null,
    // Width ÷ height of the widest carousel picture loaded so far. The picture area takes these proportions, so every picture
    // shows at the same height and the widest one fills the page width (0 until a picture loads; the CSS assumes 16:9).
    pictureRatio: 0,

    // Only the home page's welcome text can be hidden: a page opened from the menu always shows.
    // A signed-in member's own welcome (name and membership), shown instead of the club's home page text. Null for visitors
    // and for staff logins that are not linked to a member record.
    welcome: null,
    personal() { return this.store.user && this.welcome ? this.welcome : null; },   // goes as soon as they sign out
    // In January, last year's membership still counts until the renewal is paid (the grace month): its end date has passed.
    inGrace() {
      const d = new Date(), today = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
      return !!this.welcome?.endsOn && this.welcome.endsOn < today;
    },
    welcomeHidden() { return !this.pageId && !this.showWelcome && (!!this.site.home || !!this.personal()); },

    // An applicant the boat park had no space for chooses: join without a space (the invoice is issued now), or cancel.
    joinError: '', joinBusy: false,
    async joinWithoutSpace() {
      if (!confirm('Join the club without a boat space? Your membership invoice is issued now.')) return;
      await this.joinAction('/join/without-boat-space', () => { toast('Your membership invoice is ready.'); location.hash = '#/me/invoices'; });
    },
    async cancelApplication() {
      if (!confirm('Cancel your application to join? Your login stays, so you can apply again later.')) return;
      await this.joinAction('/join/cancel', async () => {
        store.user = { ...store.user, hasMember: false };
        toast('Your application has been cancelled.');
        this.welcome = await api('/me/welcome').catch(() => null);
      });
    },
    async joinAction(path, then) {
      this.joinBusy = true; this.joinError = '';
      try { await api(path, { method: 'POST' }); await then(); }
      catch (e) { this.joinError = describeError(e); }
      finally { this.joinBusy = false; }
    },

    // ---- The wind at Combs (home page only), from the club's Ecowitt station through /api/weather/wind. Nothing shows
    // until the station is set up, or when it cannot be reached.
    wind: null, windTimer: null,
    loadWind() { return api('/weather/wind').then(r => { this.wind = r; }).catch(() => { this.wind = null; }); },
    calm() { return this.wind && this.wind.speed < 0.5; },
    windFrom() { return COMPASS_WORDS[this.wind.compass] ?? this.wind.compass; },
    // The direction as an adjective: "westerly", "south-westerly", "north-north-easterly".
    windly() { const w = COMPASS_WORDS[this.wind.compass]; return w ? w + 'erly' : this.wind.compass; },
    windLabel() {
      const w = this.wind;
      if (this.calm()) return 'Wind at Combs: calm';
      return `Wind at Combs: from the ${this.windFrom()} at ${w.speed} knots` + (w.gust != null ? `, gusting ${w.gust}` : '');
    },
    // When the station took the reading: just the time today, with the date when it is older (the station may be offline).
    windTime() {
      const at = new Date(this.wind.observedAt), old = Date.now() - at > 30 * 60 * 1000;
      const time = at.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
      return old ? `Updated ${at.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}, ${time}` : `Updated ${time}`;
    },

    async load() {
      this.restartTimer();
      if (!this.pageId) {
        this.loadWind();
        clearInterval(this.windTimer);
        this.windTimer = setInterval(() => this.loadWind(), WIND_REFRESH_MS);
      }
      if (!this.pageId && this.store.user) api('/me/welcome').then(r => { this.welcome = r; }).catch(() => { this.welcome = null; });
      // Public. When an active member is signed in the server also says which events still need people.
      const events = this.loadEvents();
      if (this.pageId && this.isArticle) {
        // A members-only article says so (403), rather than "not found".
        try { this.article = await api(`/site/articles/${this.pageId}`); }
        catch (e) { this.pageMissing = true; if (e.status === 403) this.pageError = describeError(e); }
      } else if (this.pageId) {
        try { this.page = await api(`/site/pages/${this.pageId}`); } catch { this.pageMissing = true; }
      } else {
        await loadSite();
      }
      await events;
    },
    // The next few events, or every future event after Show all.
    loadEvents() {
      this.loading = true;
      return api(this.allEvents ? '/upcoming-events?all=true' : '/upcoming-events')
        .then(r => { this.events = r.events; this.moreEvents = r.more; })
        .catch(() => { this.events = []; this.moreEvents = false; })
        .finally(() => { this.loading = false; });
    },
    toggleAllEvents() { this.allEvents = !this.allEvents; return this.loadEvents(); },
    toggleEvents() {
      this.showEvents = !this.showEvents;
      saveShown(EVENTS_KEY, this.showEvents);
    },
    toggleWelcome() {
      this.showWelcome = !this.showWelcome;
      saveShown(WELCOME_KEY, this.showWelcome);
    },

    // ---- Carousel
    measurePicture(event) {
      const { naturalWidth: w, naturalHeight: h } = event.target;
      if (w && h && w / h > this.pictureRatio) this.pictureRatio = w / h;
    },
    current() { const n = this.site.pictures.length; return n ? this.slide % n : 0; },
    goTo(i) { this.slide = i; this.restartTimer(); },   // a picture chosen by hand gets its full time
    togglePlay() { this.playing = !this.playing; this.restartTimer(); },
    restartTimer() {
      clearInterval(this.timer);
      this.timer = this.playing ? setInterval(() => { if (this.site.pictures.length > 1) this.slide = (this.current() + 1) % this.site.pictures.length; }, SLIDE_MS) : null;
    },
    unload() { clearInterval(this.timer); clearInterval(this.windTimer); }
}), ['id', 'asArticle']);
