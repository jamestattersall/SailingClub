import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { store, toast } from '../store.js';

const blank = () => ({ firstName: '', lastName: '', email: '', phone: '', dateOfBirth: null, status: 'Active',
  emergencyContactName: '', emergencyContactPhone: '', medicalNotes: '', rowVersion: null,
  householdId: null, householdName: null, address: null, hasLogin: false });
const blankAddr = () => ({ line1: '', line2: '', city: '', postcode: '' });

export const MemberEditView = defineView('#member-edit-tpl', (id) => ({
    isNew: id === 'new', form: blank(), error: '', busy: false, login: null,
    // Address editing: '' (just viewing), 'edit' (correct in place), 'new', or 'existing' (share someone's address)
    addrMode: '', addrForm: blankAddr(), addrSearch: '', addrResults: [], addrSearched: false, chosen: null,

    addrText(a) { return [a.line1, a.line2, a.city, a.postcode].filter(Boolean).join(', '); },
    others() { return (this.form.address?.occupants ?? []).filter(o => o.memberId !== this.form.memberId).map(o => o.name); },
    startEdit() {
      const a = this.form.address;
      this.addrForm = { line1: a.line1, line2: a.line2 ?? '', city: a.city ?? '', postcode: a.postcode ?? '' };
      this.addrMode = 'edit';
    },
    startNew() { this.addrForm = blankAddr(); this.addrMode = 'new'; },
    cancelAddr() { this.addrMode = ''; this.chosen = null; this.addrResults = []; this.addrSearched = false; },
    clearAddress() { this.form.address = null; }, // takes effect when the form is saved
    async findAddresses() {
      try {
        const q = new URLSearchParams();
        if (this.addrSearch) q.set('search', this.addrSearch);
        this.addrResults = await api(`/addresses?${q}`);
        this.addrSearched = true;
      } catch (e) { this.error = describeError(e); }
    },

    async makeLogin() {
      const verb = this.form.hasLogin ? 'Reset this member\'s password' : 'Create a login for this member';
      if (!confirm(`${verb}? A temporary password is shown once.`)) return;
      this.error = '';
      try { this.login = await api(`/members/${id}/login`, { method: 'POST' }); this.form.hasLogin = true; }
      catch (e) { this.error = describeError(e); }
    },
    async load() {
      if (this.isNew) return;
      try { this.form = await api(`/members/${id}`); } catch (e) { this.error = describeError(e); }
    },
    async save() {
      this.busy = true; this.error = '';
      try {
        const body = { ...this.form, email: this.form.email || null, dateOfBirth: this.form.dateOfBirth || null,
                       addressId: null, newAddress: null };
        if (this.addrMode === 'edit') {
          await api(`/addresses/${this.form.address.addressId}`, { method: 'PUT', body: this.addrForm });
          body.addressId = this.form.address.addressId;
        } else if (this.addrMode === 'new') {
          if (!this.addrForm.line1.trim()) throw { title: 'Enter the first line of the address.' };
          body.newAddress = { ...this.addrForm };
        } else if (this.addrMode === 'existing') {
          if (!this.chosen) throw { title: 'Pick an address from the search results, or cancel the address change.' };
          body.addressId = this.chosen.addressId;
        } else {
          body.addressId = this.form.address?.addressId ?? null; // unchanged (or removed, if the person clicked Remove address)
        }
        const saved = this.isNew
          ? await api('/members', { method: 'POST', body })
          : await api(`/members/${id}`, { method: 'PUT', body });
        toast('Member saved');
        this.cancelAddr();
        if (this.isNew) location.hash = `#/as/${saved.memberId}/me`;
        else { this.form = saved; store.actAsName = `${saved.firstName} ${saved.lastName}`; }
      } catch (e) { this.error = describeError(e); } // 409 explains a concurrent edit
      finally { this.busy = false; }
    }
}), ['id']);
