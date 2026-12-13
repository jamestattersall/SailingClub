import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ eventTypeId: null, name: '', description: '', isActive: true, duties: [] });
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

export const EventTypesView = defineView('#event-types-tpl', () => ({
    types: [], quals: [], form: null, error: '', busy: false,

    async load() {
      try { this.types = await api('/event-types'); } catch (e) { this.error = describeError(e); }
      try { this.quals = await api('/qualifications'); } catch { this.quals = []; }
    },
    // The table's rows, with the form just below the type being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.types, t => t.eventTypeId, this.form ? this.form.eventTypeId : undefined); },
    startNew() { this.form = blank(); this.error = ''; },
    startEdit(t) {
      this.form = { eventTypeId: t.eventTypeId, name: t.name, description: t.description || '', isActive: t.isActive,
        duties: t.duties.map(d => ({ role: d.role, requiredCount: d.requiredCount, notes: d.notes || '', qualificationId: d.qualificationId ?? '' })) };
      this.error = '';
    },
    addDuty() { this.form.duties.push({ role: '', requiredCount: 1, notes: '', qualificationId: '' }); },
    // The qualifications a duty can need: the active ones, plus a retired one it already needs.
    qualOptions(current) { return this.quals.filter(q => q.isActive || q.qualificationId === current); },
    removeDuty(i) { this.form.duties.splice(i, 1); },
    summary(t) { return t.duties.map(d => `${d.role} × ${d.requiredCount}${d.qualificationName ? ` (needs ${d.qualificationName})` : ''}`).join(', ') || 'No duties'; },

    async save() {
      this.busy = true; this.error = '';
      const f = this.form;
      const body = { name: f.name, description: text(f.description), isActive: f.isActive,
        duties: f.duties.map(d => ({ role: d.role, requiredCount: Number(d.requiredCount), notes: text(d.notes), qualificationId: d.qualificationId || null })) };
      try {
        if (f.eventTypeId) await api(`/event-types/${f.eventTypeId}`, { method: 'PUT', body });
        else await api('/event-types', { method: 'POST', body });
        toast(f.eventTypeId ? 'Event type saved. Events already scheduled keep their duties.' : 'Event type added');
        this.form = null;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove(t) {
      if (!confirm(`Delete the event type ${t.name}?`)) return;
      this.error = '';
      try { await api(`/event-types/${t.eventTypeId}`, { method: 'DELETE' }); toast('Event type deleted'); await this.load(); }
      catch (e) { this.error = describeError(e); }
    }
}));
