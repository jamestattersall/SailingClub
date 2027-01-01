import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

const REFRESH_MS = 10 * 60 * 1000;   // fetched again this often while the page is open (the server asks Open-Meteo at most every 5 minutes)

// The 7-day forecast for Combs, from Open-Meteo through /api/weather/forecast. Public; opened from the left toolbar.
export const ForecastView = defineView('#forecast-tpl', () => ({
  forecast: null, error: '', loading: true, timer: null,
  open: {},   // the dates whose hours are showing
  async load() {
    await this.refresh();
    clearInterval(this.timer);
    if (!this.gone) this.timer = setInterval(() => this.refresh(), REFRESH_MS);
  },
  gone: false,
  async refresh() {
    try { this.forecast = await api('/weather/forecast'); this.error = ''; }
    catch (e) { this.forecast = null; this.error = describeError(e); }
    finally { this.loading = false; }
  },
  // Today and tomorrow have an "Hour by hour" panel under them; a later day opens from its name.
  hasPanel(n) { return n < 2; },
  toggle(date) { this.open[date] = !this.open[date]; },
  range(low, high) { return low === high ? `${low}` : `${low} to ${high}`; },
  visibility(m) {
    if (m == null) return 'Not known';
    if (m < 1000) return `${Math.round(m / 100) * 100} m`;
    return `${m < 10000 ? (m / 1000).toFixed(1) : Math.round(m / 1000)} km`;
  },
  updated() { return new Date(this.forecast.fetchedAt).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' }); },
  unload() { this.gone = true; clearInterval(this.timer); }
}));
