import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { store, toast, roleHas } from '../store.js';

const blank = () => ({ firstName: '', lastName: '', email: '', phone: '', dateOfBirth: null, gender: null, status: 'Active',
  emergencyContactName: '', emergencyContactPhone: '', medicalNotes: '', isHonorary: false, isToddbrook: false, inFullTimeEducation: false, rowVersion: null,
  householdId: null, householdName: null, address: null, hasLogin: false });
const blankAddr = () => ({ line1: '', line2: '', city: '', postcode: '' });

export const MemberEditView = defineView('#member-edit-tpl', (id) => ({
    form: blank(), error: '', busy: false, login: null,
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
      catch (e) { this.error = describeError(e); return; }
      if (!this.roles) await this.loadRoles();
    },
    // ---- Club office roles (Admin only). roles: { roles, isMe } as saved; rolePick: the ticks.
    roles: null, rolePick: [], roleError: '', savingRoles: false,
    applyRoles(r) { this.roles = r; this.rolePick = [...r.roles]; },
    rolesChanged() { return [...this.rolePick].sort().join() !== [...this.roles.roles].sort().join(); },
    async loadRoles() {
      this.roleError = '';
      try { this.applyRoles(await api(`/members/${id}/roles`)); } catch (e) { this.roleError = describeError(e); }
    },
    async saveRoles() {
      const name = `${this.form.firstName} ${this.form.lastName}`;
      if (this.rolePick.includes('Admin') && !this.roles.roles.includes('Admin')
        && !confirm(`Make ${name} an Admin? They will be able to do everything in the club office, including changing other people's roles.`)) return;
      this.savingRoles = true; this.roleError = '';
      try {
        this.applyRoles(await api(`/members/${id}/roles`, { method: 'PUT', body: { roles: this.rolePick } }));
        toast('Roles saved');
      } catch (e) { this.roleError = describeError(e); }
      finally { this.savingRoles = false; }
    },
    // Admin only. The server refuses, and says why, when there are records the club must keep.
    async remove() {
      const name = `${this.form.firstName} ${this.form.lastName}`;
      if (!confirm(`Delete ${name}? This also deletes their login, memberships, duties, removed boats and any void or £0.00 invoices, and cannot be undone. `
        + 'If they have left the club, set their status to Resigned instead.')) return;
      this.busy = true; this.error = '';
      try {
        await api(`/members/${id}`, { method: 'DELETE' });
        toast(`${name} deleted`);
        location.hash = '#/members';
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async load() {
      try { this.form = await api(`/members/${id}`); } catch (e) { this.error = describeError(e); return; }
      if (this.form.hasLogin && roleHas(store.user, 'Admin')) await this.loadRoles();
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
        const saved = await api(`/members/${id}`, { method: 'PUT', body });
        toast('Member saved');
        this.cancelAddr();
        this.form = saved;
        store.actAsName = `${saved.firstName} ${saved.lastName}`;
      } catch (e) { this.error = describeError(e); } // 409 explains a concurrent edit
      finally { this.busy = false; }
    }
}), ['id']);
