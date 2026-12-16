import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { store, toast, canBecomeMember } from '../store.js';
import { giftAidDeclaration, giftAidOn } from '../giftAid.js';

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
      // A staff login with no member record has only its password here (Add membership is on the left).
      if (!store.actAs && canBecomeMember(store.user)) return;
      try { this.apply(await api('/me/profile')); }
      catch (e) { this.error = describeError(e); }
      try { this.keys = await api('/me/keys'); } catch { this.keys = null; }   // the page works without the keys section
      try { this.donations = await api('/me/donations'); } catch { this.donations = null; }   // and without donations
      try { this.quals = await api('/me/qualifications'); } catch { this.quals = null; }      // and without qualifications
      try { this.groups = await api('/me/groups'); } catch { this.groups = null; }            // and without groups
    },

    groups: null,   // the club groups the member is in (read only: staff keep them)

    // ---- Qualifications
    quals: null, editingQuals: false, qualPick: [], qualError: '',
    heldNames() { return this.quals.options.filter(q => this.quals.held.includes(q.qualificationId)).map(q => q.name); },
    startQuals() { this.qualPick = [...this.quals.held]; this.qualError = ''; this.editingQuals = true; },
    async saveQuals() {
      this.busy = true; this.qualError = '';
      try {
        this.quals = await api('/me/qualifications', { method: 'PUT', body: { qualificationIds: this.qualPick } });
        this.editingQuals = false;
        toast('Qualifications saved');
      } catch (e) { this.qualError = describeError(e); }
      finally { this.busy = false; }
    },

    // ---- Donations
    donations: null, donating: false, gift: { amount: null, giftAid: false }, giftError: '', giftAidDeclaration,
    giftAidOn,
    donationText(d) {
      return { Paid: 'Paid, thank you', Void: 'Cancelled', NotInvoiced: 'On your joining invoice' }[d.payment] ?? 'To pay';
    },
    donationClass(d) { return { Paid: 'paid', Void: 'void' }[d.payment] ?? 'issued'; },
    startDonation() { this.gift = { amount: null, giftAid: false }; this.giftError = ''; this.donating = true; },
    async donate() {
      this.busy = true; this.giftError = '';
      try {
        this.donations = await api('/me/donations', { method: 'POST', body: { amount: Number(this.gift.amount), giftAid: !!this.gift.giftAid } });
        this.donating = false;
        toast(store.actAs ? 'Donation recorded and invoiced to the member.' : 'Thank you for your donation. Its invoice is on My invoices.');
        this.apply(await api('/me/profile'));   // shows the new invoice to pay
      } catch (e) { this.giftError = describeError(e); }
      finally { this.busy = false; }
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
