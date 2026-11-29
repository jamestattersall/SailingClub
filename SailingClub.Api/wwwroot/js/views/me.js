import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

export const MeView = defineView('#me-tpl', () => ({
    p: null, form: { phone: '', emergencyContactName: '', emergencyContactPhone: '', medicalNotes: '' },
    pw: { current: '', next: '' }, error: '', pwError: '', busy: false,
    boatTypes: [], boat: null, boatError: '',


    addrText(a) { return [a.line1, a.line2, a.city, a.postcode].filter(Boolean).join(', '); },
    apply(p) {
      this.p = p;
      this.form = { phone: p.phone ?? '', emergencyContactName: p.emergencyContactName ?? '', emergencyContactPhone: p.emergencyContactPhone ?? '', medicalNotes: p.medicalNotes ?? '' };
    },
    async load() {
      try {
        this.apply(await api('/me/profile'));
        this.boatTypes = await api('/me/boat-types');
      } catch (e) { this.error = describeError(e); }
    },

    // ---- boats
    boatFee() { return this.boatTypes.find(t => t.boatTypeId === Number(this.boat?.boatTypeId))?.annualStorageFee; },
    startAddBoat() {
      this.boatError = '';
      this.boat = { boatId: null, name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null, typeLocked: false,
        parkAgreed: false };   // a new boat needs the boat park manager's agreement before it can be saved
    },
    editBoat(b) {
      this.boatError = '';
      this.boat = {
        boatId: b.boatId, name: b.name, sailNumber: b.sailNumber ?? '', boatClass: b.boatClass ?? '', boatTypeId: b.boatTypeId ?? '',
        insurerName: b.insurerName ?? '', insurancePolicyNumber: b.insurancePolicyNumber ?? '', insuranceExpiresOn: b.insuranceExpiresOn ?? null,
        typeLocked: b.boatTypeId != null
      };
    },
    async saveBoat() {
      const f = this.boat; const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);
      if (!f.boatId && !f.parkAgreed) { this.boatError = 'Please confirm the boat park manager has agreed to store this boat.'; return; }
      if (!f.boatTypeId) { this.boatError = 'Choose the boat type.'; return; }
      this.busy = true; this.boatError = '';
      try {
        const body = {
          name: f.name, sailNumber: text(f.sailNumber), boatClass: text(f.boatClass), boatTypeId: Number(f.boatTypeId),
          insurerName: text(f.insurerName), insurancePolicyNumber: text(f.insurancePolicyNumber), insuranceExpiresOn: f.insuranceExpiresOn || null
        };
        this.apply(await api(f.boatId ? `/me/boats/${f.boatId}` : '/me/boats', { method: f.boatId ? 'PUT' : 'POST', body }));
        toast(f.boatId ? 'Boat saved' : 'Boat added');
        this.boat = null;
      } catch (e) { this.boatError = describeError(e); }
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
