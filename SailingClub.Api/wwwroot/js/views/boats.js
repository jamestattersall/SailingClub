import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const blank = () => ({ boatId: null, ownerMemberId: null, ownerName: '', name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null });

export const BoatsView = defineView('#boats-tpl', () => ({
    boatTypes: [], items: [], total: 0, page: 1, pageSize: 25, search: '', loading: false,
    editing: false, form: blank(), ownerSearch: '', owners: [], error: '', busy: false,

    insuranceNote(b) {
      if (!b.insuranceExpiresOn) return '';
      const today = new Date(new Date().toISOString().slice(0, 10));
      const days = (new Date(b.insuranceExpiresOn) - today) / 86400000;
      return days < 0 ? 'Expired' : days <= 30 ? 'Expires soon' : '';
    },
    async load() {
      this.loading = true;
      const q = new URLSearchParams({ page: this.page, pageSize: this.pageSize });
      if (this.search) q.set('search', this.search);
      try {
        if (!this.boatTypes.length) this.boatTypes = await api('/boat-types');
        const r = await api(`/boats?${q}`); this.items = r.items; this.total = r.total;
      }
      catch (e) { toast(describeError(e), 'error'); }
      finally { this.loading = false; }
    },
    startNew() { this.form = blank(); this.owners = []; this.error = ''; this.editing = true; },
    typeFee() { return this.boatTypes.find(t => t.boatTypeId === Number(this.form.boatTypeId))?.annualStorageFee; },
    edit(b) { this.form = { ...b, sailNumber: b.sailNumber ?? '', boatClass: b.boatClass ?? '', boatTypeId: b.boatTypeId ?? '', insurerName: b.insurerName ?? '', insurancePolicyNumber: b.insurancePolicyNumber ?? '' }; this.owners = []; this.error = ''; this.editing = true; },
    async findOwners() {
      try {
        const q = new URLSearchParams({ status: 'Active', pageSize: 6 });
        if (this.ownerSearch) q.set('search', this.ownerSearch);
        this.owners = (await api(`/members?${q}`)).items;
      } catch (e) { this.error = describeError(e); }
    },
    chooseOwner(m) { this.form.ownerMemberId = m.memberId; this.form.ownerName = `${m.lastName}, ${m.firstName}`; this.owners = []; },
    async save() {
      if (!this.form.ownerMemberId) { this.error = 'Choose the boat\'s owner.'; return; }
      if (!this.form.boatTypeId) { this.error = 'Choose the boat type.'; return; }
      this.busy = true; this.error = '';
      try {
        const body = {
          ownerMemberId: this.form.ownerMemberId, name: this.form.name,
          sailNumber: this.form.sailNumber || null, boatClass: this.form.boatClass || null, boatTypeId: Number(this.form.boatTypeId),
          insurerName: this.form.insurerName || null, insurancePolicyNumber: this.form.insurancePolicyNumber || null,
          insuranceExpiresOn: this.form.insuranceExpiresOn || null
        };
        if (this.form.boatId) await api(`/boats/${this.form.boatId}`, { method: 'PUT', body });
        else await api('/boats', { method: 'POST', body });
        toast('Boat saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove() {
      if (!confirm(`Delete ${this.form.name}? This cannot be undone.`)) return;
      try { await api(`/boats/${this.form.boatId}`, { method: 'DELETE' }); toast('Boat deleted'); this.editing = false; await this.load(); }
      catch (e) { this.error = describeError(e); }
    }
}));
