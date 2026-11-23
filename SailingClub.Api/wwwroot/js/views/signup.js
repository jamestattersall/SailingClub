import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';


const blankBoat = () => ({ name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null });
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

export const SignupView = defineView('#signup-tpl', () => ({
    options: null, loading: true, error: '', busy: false, confirm: '', sentTo: '', resent: false,
    form: {
      firstName: '', lastName: '', email: '', phone: '', dateOfBirth: null,
      addressLine1: '', addressLine2: '', city: '', postcode: '',
      emergencyContactName: '', emergencyContactPhone: '',
      membershipTypeId: '', password: '', boats: []
    },

    chosen() { return this.options?.membershipTypes.find(t => t.membershipTypeId === Number(this.form.membershipTypeId)); },
    boatFee(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.annualStorageFee ?? 0; },
    storageTotal() { return this.form.boats.reduce((n, b) => n + this.boatFee(b), 0); },
    total() { return (this.chosen()?.feeToday ?? 0) + this.storageTotal(); },
    boatTypeName(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.name ?? 'boat'; },
    addBoat() { this.form.boats.push(blankBoat()); },
    removeBoat(i) { this.form.boats.splice(i, 1); },

    async load() {
      try { this.options = await api('/signup/options'); }
      catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },
    async submit() {
      this.error = '';
      if (this.form.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      const f = this.form;
      this.busy = true;
      try {
        const result = await api('/signup', {
          method: 'POST',
          body: {
            firstName: f.firstName, lastName: f.lastName, email: f.email, phone: f.phone,
            dateOfBirth: f.dateOfBirth || null,
            addressLine1: f.addressLine1, addressLine2: text(f.addressLine2), city: f.city, postcode: f.postcode,
            emergencyContactName: text(f.emergencyContactName), emergencyContactPhone: text(f.emergencyContactPhone),
            membershipTypeId: Number(f.membershipTypeId), password: f.password,
            boats: f.boats.map(b => ({
              name: b.name, sailNumber: text(b.sailNumber), boatClass: text(b.boatClass), boatTypeId: Number(b.boatTypeId),
              insurerName: text(b.insurerName), insurancePolicyNumber: text(b.insurancePolicyNumber),
              insuranceExpiresOn: b.insuranceExpiresOn || null
            }))
          }
        });
        this.sentTo = result.email;   // nothing exists yet: the account is created when the emailed link is used
        window.scrollTo(0, 0);
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async resend() {
      this.busy = true; this.error = ''; this.resent = false;
      try { await api('/signup/resend', { method: 'POST', body: { email: this.sentTo } }); this.resent = true; }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
