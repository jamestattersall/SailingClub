import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const today = () => new Date().toISOString().slice(0, 10);

export const MeDutiesView = defineView('#me-duties-tpl', () => ({
    duties: { mine: [], open: [], needCover: [] }, error: '',

    future(d) { return d.date >= today(); },
    statusText(s) { return s === 'NoShow' ? 'No show' : s; },
    async load() {
      try { this.duties = await api('/me/duties'); } catch (e) { this.error = describeError(e); }
    },
    async act(fn, ok) {
      this.error = '';
      try { await fn(); toast(ok); await this.load(); }
      catch (e) { this.error = describeError(e); }
    },
    signUp(d) { return this.act(() => api(`/me/duties/${d.dutySlotId}/signup`, { method: 'POST' }), 'You are on the duty'); },
    withdraw(d) {
      if (!confirm('Drop out of this duty?')) return;
      return this.act(() => api(`/me/duties/${d.dutySlotId}/withdraw`, { method: 'POST' }), 'You are off the duty');
    },
    offer(d) { return this.act(() => api(`/me/duties/${d.dutySlotId}/offer`, { method: 'POST' }), 'Offered for cover. You stay on it until someone takes it'); },
    takeBack(d) { return this.act(() => api(`/me/duties/${d.dutySlotId}/offer/cancel`, { method: 'POST' }), 'You are keeping the duty'); },
    take(c) { return this.act(() => api(`/me/duties/${c.dutySlotId}/take`, { method: 'POST', body: { fromMemberId: c.fromMemberId } }), 'You have taken over the duty'); }
}));
