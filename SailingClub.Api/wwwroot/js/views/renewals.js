import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const gbp = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP' });

export const RenewalsView = defineView('#renewals-tpl', () => ({
    seasons: [], seasonId: null, plan: null, result: null, discounts: [], picks: {},
    loading: false, busy: false, error: '', showNew: false,
    form: { name: '', startsOn: '', endsOn: '', renewalOpensOn: '' },

    // Discounts chosen so far, in the shape the API expects. 0 or empty means no discount.
    selections() {
      return Object.entries(this.picks).filter(([, id]) => Number(id) > 0)
        .map(([who, id]) => ({ billToMemberId: Number(who), discountCategoryId: Number(id) }));
    },
    changed() { setTimeout(() => this.preview(true)); },

    membershipCount() { return this.plan ? this.plan.lines.reduce((n, l) => n + l.memberCount, 0) : 0; },

    async load() {
      try {
        this.seasons = await api('/seasons');
        this.discounts = (await api('/discounts')).filter(d => d.isActive);
        if (this.seasons.length) {
          this.seasonId = this.seasons[this.seasons.length - 1].seasonId; // latest season
          await this.preview();
        }
        this.suggest();
      } catch (e) { this.error = describeError(e); }
    },
    // Default the "new season" form. Membership years run 1 February to 31 January: suggest the year after the latest
    // one that ends on 31 January, or, if there is none yet, the year we are in now.
    suggest() {
      const jan = this.seasons.filter(s => s.endsOn.slice(5) === '01-31');
      const last = jan[jan.length - 1];
      const now = new Date();
      const y = last ? Number(last.endsOn.slice(0, 4)) : (now.getMonth() >= 1 ? now.getFullYear() : now.getFullYear() - 1);
      this.form = {
        name: `${y}/${String((y + 1) % 100).padStart(2, '0')}`,
        startsOn: `${y}-02-01`, endsOn: `${y + 1}-01-31`, renewalOpensOn: `${y - 1}-11-01`
      };
    },
    async preview(keepPicks = false) {
      this.loading = true; this.error = ''; this.result = null;
      if (keepPicks !== true) this.picks = {};
      try {
        this.plan = await api(`/seasons/${this.seasonId}/renewals/preview`, { method: 'POST', body: { discounts: this.selections() } });
        // Make sure every row has a pick so the select binds cleanly.
        for (const l of this.plan.lines) if (this.picks[l.billToMemberId] === undefined) this.picks[l.billToMemberId] = 0;
      }
      catch (e) { this.error = describeError(e); this.plan = null; }
      finally { this.loading = false; }
    },
    async createSeason() {
      this.busy = true; this.error = '';
      try {
        await api('/seasons', { method: 'POST', body: { ...this.form, renewalOpensOn: this.form.renewalOpensOn || null } });
        toast('Season created');
        this.showNew = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async run() {
      const n = this.plan.lines.length;
      const ok = confirm(`Create ${n} invoice${n === 1 ? '' : 's'} for ${this.membershipCount()} memberships, ${gbp.format(this.plan.total)} in total?`);
      if (!ok) return;
      this.busy = true; this.error = '';
      try {
        const result = await api(`/seasons/${this.seasonId}/renewals/run`, { method: 'POST', body: { discounts: this.selections() } });
        this.seasons = await api('/seasons');
        await this.preview();   // clears picks and this.result, so set the result afterwards
        this.result = result;
        toast('Renewals created');
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
