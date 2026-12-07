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
      try { this.keys = await api('/me/keys'); } catch { this.keys = null; }   // the page works without the keys section
    },

    // ---- Club keys
    keys: null, ordering: false, keyError: '',
    keyText(k) {
      switch (k.status) {
        case 'Ordered': return k.payment === 'Paid' ? 'Paid: ready to collect' : k.payment === 'NotInvoiced' ? 'Ordered: invoiced when you join' : 'Ordered: deposit to pay';
        case 'HandedOver': return 'Key held';
        case 'Returned': return 'Returned: deposit to refund';
        case 'Refunded': return 'Returned, deposit refunded';
        default: return 'Cancelled';
      }
    },
    keyClass(k) {
      return { Ordered: k.payment === 'Paid' ? 'active' : 'issued', HandedOver: 'active', Returned: 'issued', Refunded: 'paid' }[k.status] ?? 'void';
    },
    async orderKey() {
      this.busy = true; this.keyError = '';
      try {
        this.keys = await api('/me/keys', { method: 'POST' });
        this.ordering = false;
        toast(this.p?.familyName && !this.p.isLeadMember
          ? 'Key ordered. The deposit has been invoiced to your family\'s lead member.'
          : 'Key ordered. The deposit invoice is on My invoices.');
        this.apply(await api('/me/profile'));   // shows the new invoice to pay
      } catch (e) { this.keyError = describeError(e); }
      finally { this.busy = false; }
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
