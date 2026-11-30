import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';


// parkAgreed: the boat park manager has agreed to store it. Every boat needs it before the form can be sent (it is not sent).
const blankBoat = () => ({ name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null, parkAgreed: false });
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

const blankForm = () => ({
  firstName: '', lastName: '', email: '', phone: '', dateOfBirth: null,
  addressLine1: '', addressLine2: '', city: '', postcode: '',
  emergencyContactName: '', emergencyContactPhone: '',
  membershipTypeId: '', password: '', boats: []
});

// The public join form (#/signup/apply, after the membership information page at #/signup), and the same form for staff adding a member (#/members/new, office = true). In the
// office the form has no password: the new member is emailed a link, chooses a password and so finishes joining.
export const SignupView = defineView('#signup-tpl', office => ({
    office: !!office,
    options: null, loading: true, error: '', busy: false, confirm: '', sentTo: '', resent: false,
    form: blankForm(),

    chosen() { return this.options?.membershipTypes.find(t => t.membershipTypeId === Number(this.form.membershipTypeId)); },
    boatFee(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.annualStorageFee ?? 0; },
    storageTotal() { return this.form.boats.reduce((n, b) => n + this.boatFee(b), 0); },
    total() { return (this.chosen()?.feeToday ?? 0) + this.storageTotal(); },
    boatTypeName(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.name ?? 'boat'; },
    addBoat() { this.form.boats.push(blankBoat()); },
    boatsAgreed() { return this.form.boats.every(b => b.parkAgreed); },
    removeBoat(i) { this.form.boats.splice(i, 1); },

    async load() {
      try { this.options = await api('/signup/options'); }
      catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },
    async submit() {
      this.error = '';
      if (!this.office && this.form.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      if (!this.boatsAgreed()) { this.error = 'Please confirm the boat park manager has agreed to store each boat.'; return; }
      const f = this.form;
      this.busy = true;
      try {
        const result = await api(this.office ? '/signup/office' : '/signup', {
          method: 'POST',
          body: {
            firstName: f.firstName, lastName: f.lastName, email: f.email, phone: f.phone,
            dateOfBirth: f.dateOfBirth || null,
            addressLine1: f.addressLine1, addressLine2: text(f.addressLine2), city: f.city, postcode: f.postcode,
            emergencyContactName: text(f.emergencyContactName), emergencyContactPhone: text(f.emergencyContactPhone),
            membershipTypeId: Number(f.membershipTypeId), password: this.office ? null : f.password,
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
    // Office: clear the form to sign up someone else.
    another() { this.form = blankForm(); this.confirm = ''; this.sentTo = ''; this.resent = false; this.error = ''; },
    async resend() {
      this.busy = true; this.error = ''; this.resent = false;
      try { await api('/signup/resend', { method: 'POST', body: { email: this.sentTo } }); this.resent = true; }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}), ['office']);
