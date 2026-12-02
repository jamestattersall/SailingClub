import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// Account (#/me): the member's details, memberships and password. Boats have their own page, My boats (#/me/boats).
export const MeView = defineView('#me-tpl', () => ({
    p: null, form: { phone: '', emergencyContactName: '', emergencyContactPhone: '', medicalNotes: '' },
    pw: { current: '', next: '' }, error: '', pwError: '', busy: false,

    addrText(a) { return [a.line1, a.line2, a.city, a.postcode].filter(Boolean).join(', '); },
    apply(p) {
      this.p = p;
      this.form = { phone: p.phone ?? '', emergencyContactName: p.emergencyContactName ?? '', emergencyContactPhone: p.emergencyContactPhone ?? '', medicalNotes: p.medicalNotes ?? '' };
    },
    async load() {
      try { this.apply(await api('/me/profile')); }
      catch (e) { this.error = describeError(e); }
    },
    async save() {
      this.busy = true; this.error = '';
      try { this.apply(await api('/me/profile', { method: 'PUT', body: this.form })); toast('Details saved'); }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async changePassword() {
      this.busy = true; this.pwError = '';
      try {
        await api('/auth/change-password', { method: 'POST', body: { currentPassword: this.pw.current, newPassword: this.pw.next } });
        this.pw = { current: '', next: '' };
        toast('Password changed');
      } catch (e) { this.pwError = describeError(e); }
      finally { this.busy = false; }
    }
}));
