import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ clubGroupId: null, name: '', description: '' });

// Groups (#/groups, Admin and Secretary): club groups such as the Sailing Committee, and who is in them.
// Members see the groups they are in on Account.
export const GroupsView = defineView('#groups-tpl', () => ({
    items: [], editing: false, form: blank(), error: '', busy: false,
    open: null,                // the group whose members are shown: { clubGroupId, name, description, members }
    memberSearch: '', memberResults: [], newPosition: '',
    async load() { try { this.items = await api('/groups'); } catch (e) { this.error = describeError(e); } },
    // The table's rows, with the form just below the group being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.items, g => g.clubGroupId, this.editing ? this.form.clubGroupId : undefined); },
    startNew() { this.form = blank(); this.error = ''; this.editing = true; this.open = null; },
    edit(g) { this.form = { clubGroupId: g.clubGroupId, name: g.name, description: g.description ?? '' }; this.error = ''; this.editing = true; },
    async save() {
      this.busy = true; this.error = '';
      try {
        const body = { name: this.form.name, description: this.form.description };
        let id = this.form.clubGroupId;
        if (id) await api(`/groups/${id}`, { method: 'PUT', body });
        else id = (await api('/groups', { method: 'POST', body })).clubGroupId;
        toast('Group saved');
        const isNew = !this.form.clubGroupId;
        this.editing = false;
        await this.load();
        if (isNew || this.open?.clubGroupId === id) await this.show(id);   // a new group opens ready for members to be added
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove(g) {
      const who = g.members ? ` Its ${g.members === 1 ? 'member' : g.members + ' members'} will be taken out of it.` : '';
      if (!confirm(`Delete the group ${g.name}?${who}`)) return;
      this.error = '';
      try {
        await api(`/groups/${g.clubGroupId}`, { method: 'DELETE' });
        if (this.open?.clubGroupId === g.clubGroupId) this.open = null;
        toast('Group deleted'); await this.load();
      } catch (e) { this.error = describeError(e); }
    },

    // ---- The open group's members
    async show(id) {
      this.error = ''; this.editing = false;
      try {
        const g = await api(`/groups/${id}`);
        this.open = { ...g, members: g.members.map(m => ({ ...m, pos: m.position ?? '' })) };   // pos: the position box's text
        this.memberSearch = ''; this.memberResults = []; this.newPosition = '';
      } catch (e) { this.error = describeError(e); }
    },
    async refresh() { await this.show(this.open.clubGroupId); await this.load(); },
    async findMembers() {
      try {
        const q = new URLSearchParams({ pageSize: 8 });
        if (this.memberSearch) q.set('search', this.memberSearch);
        const inGroup = new Set(this.open.members.map(m => m.memberId));
        this.memberResults = (await api(`/members?${q}`)).items.filter(m => !inGroup.has(m.memberId));
      } catch (e) { this.error = describeError(e); }
    },
    async add(m) {
      this.error = '';
      try {
        await api(`/groups/${this.open.clubGroupId}/members`, { method: 'POST', body: { memberId: m.memberId, position: this.newPosition } });
        toast(`${m.firstName} ${m.lastName} added to ${this.open.name}`);
        const search = this.memberSearch;
        await this.refresh();
        this.memberSearch = search;
        if (search) await this.findMembers();
      } catch (e) { this.error = describeError(e); }
    },
    async savePosition(m) {
      if ((m.position ?? '') === m.pos.trim()) return;
      this.error = '';
      try {
        await api(`/groups/${this.open.clubGroupId}/members/${m.memberId}`, { method: 'PUT', body: { position: m.pos } });
        toast('Position saved'); await this.refresh();
      } catch (e) { this.error = describeError(e); }
    },
    async removeMember(m) {
      if (!confirm(`Take ${m.firstName} ${m.lastName} out of ${this.open.name}?`)) return;
      this.error = '';
      try {
        await api(`/groups/${this.open.clubGroupId}/members/${m.memberId}`, { method: 'DELETE' });
        toast('Removed from the group'); await this.refresh();
      } catch (e) { this.error = describeError(e); }
    },
    // The open group's email addresses, ready to paste into an email's To line.
    emails() { return this.open.members.filter(m => m.email).map(m => m.email).join('; '); },
    async copyEmails() {
      try { await navigator.clipboard.writeText(this.emails()); toast('Email addresses copied'); }
      catch { this.error = 'Your browser would not copy them. Select the addresses below and copy them yourself.'; }
    }
}));
