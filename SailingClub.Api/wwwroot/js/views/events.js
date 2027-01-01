import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// Dates are handled as local yyyy-mm-dd strings (toISOString would shift them by the time zone).
const pad = n => String(n).padStart(2, '0');
const isoOf = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const parse = s => { const [y, m, d] = s.split('-').map(Number); return new Date(y, m - 1, d); };
const monthStart = d => new Date(d.getFullYear(), d.getMonth(), 1);
const blankDuty = () => ({ role: '', requiredCount: 1, notes: '', qualificationId: '' });
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

export const EventsView = defineView('#events-tpl', () => ({
    month: isoOf(monthStart(new Date())), events: [], types: [], quals: [], error: '', busy: false,
    selectedId: null, selected: null,
    showNew: false, form: { eventTypeId: '', title: '', date: isoOf(new Date()), startTime: '', notes: '', repeatUntil: '' }, titleEdited: false,
    editing: false, edit: { title: '', date: '', startTime: '', notes: '' },
    newDuty: blankDuty(),
    assigning: null, assigningQual: null, memberSearch: '', memberResults: [],
    weekdayNames: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'],

    monthLabel() { return parse(this.month).toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }); },
    shiftMonth(n) { const d = parse(this.month); this.month = isoOf(new Date(d.getFullYear(), d.getMonth() + n, 1)); return this.loadEvents(); },
    thisMonth() { this.month = isoOf(monthStart(new Date())); return this.loadEvents(); },
    // Six weeks starting on the Monday on or before the 1st, so every month fits one fixed grid.
    cells() {
      const first = parse(this.month);
      const start = new Date(first.getFullYear(), first.getMonth(), 1 - ((first.getDay() + 6) % 7));
      const todayIso = isoOf(new Date());
      return Array.from({ length: 42 }, (_, i) => {
        const d = new Date(start.getFullYear(), start.getMonth(), start.getDate() + i);
        const iso = isoOf(d);
        return { iso, day: d.getDate(), inMonth: d.getMonth() === first.getMonth(), today: iso === todayIso, events: this.events.filter(e => e.date === iso) };
      });
    },
    needed(e) { return e.duties.reduce((n, d) => n + Math.max(0, d.requiredCount - d.assignments.length), 0); },
    dutyNeeded(d) { return d.requiredCount - d.assignments.length; },
    statusText(s) { return { NoShow: 'No show', Offered: 'Swap requested' }[s] ?? s; },
    typeDuties() { return this.types.find(t => t.eventTypeId === Number(this.form.eventTypeId))?.duties ?? []; },

    async load() {
      try { this.types = (await api('/event-types')).filter(t => t.isActive); } catch (e) { this.error = describeError(e); }
      try { this.quals = await api('/qualifications'); } catch { this.quals = []; }
      await this.loadEvents();
    },
    async loadEvents() {
      const first = parse(this.month);
      const from = isoOf(new Date(first.getFullYear(), first.getMonth(), 1 - ((first.getDay() + 6) % 7)));
      const lastCell = new Date(parse(from).getFullYear(), parse(from).getMonth(), parse(from).getDate() + 41);
      try {
        this.events = await api(`/events?from=${from}&to=${isoOf(lastCell)}`);
        if (this.selectedId) this.selected = this.events.find(e => e.clubEventId === this.selectedId) ?? await this.fetchSelected();
      } catch (e) { this.error = describeError(e); }
    },
    async fetchSelected() {
      try { return await api(`/events/${this.selectedId}`); } catch { this.selectedId = null; return null; }
    },
    async refresh() {
      this.selected = this.selectedId ? await this.fetchSelected() : null;
      await this.loadEvents();
    },
    async act(fn, ok) {
      this.error = '';
      try { await fn(); if (ok) toast(ok); await this.refresh(); }
      catch (e) { this.error = describeError(e); }
    },

    select(e) { this.selectedId = e.clubEventId; this.selected = e; this.editing = false; this.assigning = null; this.newDuty = blankDuty(); },
    closeEvent() { this.selectedId = null; this.selected = null; this.editing = false; },

    openNew(iso) {
      this.showNew = true; this.titleEdited = false;
      this.form = { eventTypeId: this.types[0]?.eventTypeId ?? '', title: this.types[0]?.name ?? '', date: iso || isoOf(new Date()), startTime: '', notes: '', repeatUntil: '' };
    },
    typeChanged() { if (!this.titleEdited) this.form.title = this.types.find(t => t.eventTypeId === Number(this.form.eventTypeId))?.name ?? ''; },
    async schedule() {
      this.busy = true; this.error = '';
      try {
        const f = this.form;
        const r = await api('/events', { method: 'POST', body: {
          eventTypeId: Number(f.eventTypeId), title: f.title, date: f.date, startTime: text(f.startTime), notes: text(f.notes), repeatWeeklyUntil: f.repeatUntil || null } });
        toast(r.created > 1 ? `${r.created} events scheduled` : 'Event scheduled');
        this.showNew = false;
        this.month = isoOf(monthStart(parse(f.date)));
        this.selectedId = r.firstId;
        await this.refresh();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },

    startEdit() { const e = this.selected; this.edit = { title: e.title, date: e.date, startTime: e.startTime || '', notes: e.notes || '' }; this.editing = true; },
    saveEdit() {
      const id = this.selectedId, x = this.edit;
      return this.act(async () => {
        await api(`/events/${id}`, { method: 'PUT', body: { title: x.title, date: x.date, startTime: text(x.startTime), notes: text(x.notes) } });
        this.editing = false;
      }, 'Event saved');
    },
    deleteEvent() {
      const e = this.selected;
      if (!confirm(`Delete ${e.title} on ${e.date}? Its duties, and anyone on them, are removed.`)) return;
      return this.act(async () => { await api(`/events/${e.clubEventId}`, { method: 'DELETE' }); this.closeEvent(); }, 'Event deleted');
    },

    addDuty() {
      const id = this.selectedId, d = this.newDuty;
      return this.act(async () => {
        await api(`/events/${id}/duties`, { method: 'POST', body: { role: d.role, requiredCount: d.requiredCount, notes: text(d.notes), qualificationId: d.qualificationId || null } });
        this.newDuty = blankDuty();
      }, 'Duty added to this event');
    },
    setCount(d, value) {
      return this.saveDuty(d, { requiredCount: Number(value) });
    },
    setQualification(d, value) { return this.saveDuty(d, { qualificationId: value ? Number(value) : null }); },
    async saveDuty(d, change) {
      const body = { role: d.role, requiredCount: d.requiredCount, notes: d.notes, qualificationId: d.qualificationId, ...change };
      await this.act(() => api(`/duties/${d.dutySlotId}`, { method: 'PUT', body }), 'Saved');
      if (this.error) await this.refresh();   // put the box back to what is saved
    },
    removeDuty(d) {
      if (!confirm(`Remove ${d.role} from this event? Anyone on it is taken off.`)) return;
      return this.act(() => api(`/duties/${d.dutySlotId}`, { method: 'DELETE' }), 'Duty removed from this event');
    },
    setStatus(d, a, status) { return this.act(() => api(`/duties/${d.dutySlotId}/assignments/${a.memberId}/status`, { method: 'PUT', body: { status } })); },
    unassign(d, a) { return this.act(() => api(`/duties/${d.dutySlotId}/assignments/${a.memberId}`, { method: 'DELETE' }), 'Removed from duty'); },

    // The qualifications a duty can need: the active ones, plus a retired one it already needs.
    qualOptions(current) { return this.quals.filter(q => q.isActive || q.qualificationId === current); },
    startAssign(d) { this.assigning = d.dutySlotId; this.assigningQual = d.qualificationId; this.memberSearch = ''; this.memberResults = []; },
    async findMembers() {
      try {
        const q = new URLSearchParams({ status: 'Active', pageSize: 6 });
        if (this.memberSearch) q.set('search', this.memberSearch);
        if (this.assigningQual) q.set('qualificationId', this.assigningQual);   // only members who hold what the duty needs
        this.memberResults = (await api(`/members?${q}`)).items;
      } catch (e) { this.error = describeError(e); }
    },
    assign(m) {
      const slotId = this.assigning;
      return this.act(async () => {
        await api(`/duties/${slotId}/assignments`, { method: 'POST', body: { memberId: m.memberId } });
        this.assigning = null;
      }, `${m.firstName} ${m.lastName} assigned`);
    }
}));
