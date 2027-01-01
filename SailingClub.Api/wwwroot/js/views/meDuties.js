import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const today = () => new Date().toISOString().slice(0, 10);

export const MeDutiesView = defineView('#me-duties-tpl', () => ({
    duties: { mine: [], open: [], swapsWanted: [] }, error: '', busy: false,
    picked: {},   // the duty chosen in exchange, by 'my duty-accepting member'

    future(d) { return d.date >= today(); },
    statusText(s) { return { NoShow: 'No show', Offered: 'Swap requested' }[s] ?? s; },
    async load() {
      try { this.duties = await api('/me/duties'); } catch (e) { this.error = describeError(e); }
    },
    async act(fn, ok) {
      if (this.busy) return;
      this.error = ''; this.busy = true;
      try { await fn(); toast(ok); await this.load(); }
      catch (e) { const message = describeError(e); await this.load(); this.error = message; }   // show how things stand now
      finally { this.busy = false; }
    },
    signUp(d) { return this.act(() => api(`/me/duties/${d.dutySlotId}/signup`, { method: 'POST' }), 'You are on the duty'); },

    // Swapping: ask (the duty stays yours), others accept, then you choose one of their duties and the two change hands.
    swap(d, step, body) { return api(`/me/duties/${d.dutySlotId}/swap${step}`, { method: 'POST', body }); },
    requestSwap(d) { return this.act(() => this.swap(d, ''), 'Swap requested. The duty stays yours until a swap is agreed'); },
    cancelSwap(d) { return this.act(() => this.swap(d, '/cancel'), 'You are keeping the duty'); },
    accept(w) {
      if (!confirm(`Accept this swap? ${w.fromName} then chooses one of your coming duties to take in exchange.`)) return;
      return this.act(() => this.swap(w, '/accept', { fromMemberId: w.fromMemberId }), `Accepted. ${w.fromName} can now choose one of your duties`);
    },
    withdraw(w) { return this.act(() => this.swap(w, '/withdraw', { fromMemberId: w.fromMemberId }), 'You are no longer offering to swap'); },
    choiceText(c) { return `${this.fmtDay(c.date)}, ${c.eventTitle}: ${c.role}`; },
    choose(d, o) {
      const theirs = o.duties.find(c => c.dutySlotId === this.picked[`${d.dutySlotId}-${o.memberId}`]);
      if (!theirs) { this.error = `Choose which of ${o.name}'s duties you will do.`; return; }
      if (!confirm(`Swap duties? You will do ${this.choiceText(theirs)}. ${o.name} will do ${this.choiceText(d)}.`)) return;
      return this.act(() => this.swap(d, '/choose', { withMemberId: o.memberId, theirDutySlotId: theirs.dutySlotId }), 'The duties have been swapped');
    }
}));
