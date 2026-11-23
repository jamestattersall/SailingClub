import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// "Family" in the interface; the API and database still call it a household.
export const HouseholdEditView = defineView('#household-edit-tpl', (id) => ({
    isNew: id === 'new', name: '', savedName: '', members: [], address: null, mismatch: false,
    addr: { line1: '', line2: '', city: '', postcode: '' },
    search: '', candidates: [], searched: false, error: '', busy: false,

    apply(d) {
      this.name = this.savedName = d.name;
      this.members = d.members;
      this.address = d.address;
      this.mismatch = d.addressMismatch;
      const a = d.address;
      this.addr = { line1: a?.line1 ?? '', line2: a?.line2 ?? '', city: a?.city ?? '', postcode: a?.postcode ?? '' };
    },
    outsiders() { return (this.address?.occupants ?? []).filter(o => o.householdId !== Number(id)).map(o => o.name); },
    differs(c) { return !!(this.address && c.addressId && c.addressId !== this.address.addressId); },

    // Runs an action, shows its error inline, and toasts on success.
    async act(fn, okMessage) {
      this.error = '';
      try { await fn(); if (okMessage) toast(okMessage); }
      catch (e) { this.error = describeError(e); }
    },

    async load() {
      if (this.isNew) return;
      await this.act(async () => this.apply(await api(`/households/${id}`)));
    },
    async save() {
      this.busy = true;
      await this.act(async () => {
        const body = { name: this.name };
        if (this.isNew) {
          const d = await api('/households', { method: 'POST', body });
          toast('Family saved');
          location.hash = `#/households/${d.householdId}`; // the view is rebuilt for the new id
        } else {
          this.apply(await api(`/households/${id}`, { method: 'PUT', body }));
          toast('Family saved');
        }
      });
      this.busy = false;
    },
    async saveAddress() {
      this.busy = true;
      await this.act(async () => this.apply(await api(`/households/${id}/address`, { method: 'PUT', body: this.addr })), 'Address saved');
      this.busy = false;
    },
    async findMembers() {
      await this.act(async () => {
        const q = new URLSearchParams({ noHousehold: 'true', status: 'Active', pageSize: 8 });
        if (this.search) q.set('search', this.search);
        this.candidates = (await api(`/members?${q}`)).items;
        this.searched = true;
      });
    },
    async addMember(c) {
      await this.act(async () => {
        this.apply(await api(`/households/${id}/members`, { method: 'POST', body: { memberId: c.memberId, moveToFamilyAddress: this.differs(c) } }));
        this.candidates = this.candidates.filter(x => x.memberId !== c.memberId);
      }, 'Member added');
    },
    async removeMember(memberId) {
      await this.act(async () => this.apply(await api(`/households/${id}/members/${memberId}`, { method: 'DELETE' })), 'Member removed');
    },
    async setLead(memberId) {
      await this.act(async () => this.apply(await api(`/households/${id}/billing-contact/${memberId}`, { method: 'PUT' })), 'Lead member changed');
    },
    async removeFamily() {
      if (!confirm('Delete this family? This cannot be undone.')) return;
      await this.act(async () => { await api(`/households/${id}`, { method: 'DELETE' }); location.hash = '#/households'; });
    }
}), ['id']);
