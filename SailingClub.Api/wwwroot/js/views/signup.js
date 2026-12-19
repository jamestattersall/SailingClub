import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';
import { blankBoat, boatBody } from '../boatForm.js';
import { giftAidDeclaration, giftAidOn } from '../giftAid.js';

const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

const blankForm = () => ({
  firstName: '', lastName: '', email: '', phone: '', dateOfBirth: null, gender: null, inFullTimeEducation: false,
  addressLine1: '', addressLine2: '', city: '', postcode: '',
  emergencyContactName: '', emergencyContactPhone: '',
  membershipTypeId: '', boats: [], orderKey: false, donation: null, giftAid: false
});

// The membership application, in two places:
// - #/join/apply: someone signed in with the login they created online. Without a boat (join now) the invoice is issued
//   when they send it. With ?boats=1 the form has a second step, the boat park request; the application then waits for
//   the boat park manager, and the invoice follows their decision.
// - #/members/new (office = true): staff signing someone up. The new member is emailed a link to choose a password, which
//   creates their login, membership and invoice. Their boats are added afterwards on the Boats screen.
export const SignupView = defineView('#signup-tpl', (office, withBoats) => ({
    office: !!office, withBoats: !office && !!withBoats,
    step: 'details',   // 'details', then 'boats' when asking for a space
    options: null, me: null, loading: true, error: '', busy: false, sentTo: '', resent: false, sent: false,
    form: blankForm(),
    giftAidDeclaration, giftAidOn,
    // The donation entered, in pounds (none on the office form: a Gift Aid declaration must be the donor's own).
    donation() { const n = Number(this.form.donation); return !this.office && n > 0 ? Math.round(n * 100) / 100 : 0; },

    chosen() { return this.options?.membershipTypes.find(t => t.membershipTypeId === Number(this.form.membershipTypeId)); },
    boatFee(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.annualStorageFee ?? 0; },
    boatTypeName(b) { return this.options?.boatTypes.find(t => t.boatTypeId === Number(b.boatTypeId))?.name ?? 'boat'; },
    total() {
      return (this.chosen()?.feeToday ?? 0) + this.form.boats.reduce((n, b) => n + this.boatFee(b), 0)
        + (this.form.orderKey ? this.options?.keyDeposit ?? 0 : 0) + this.donation();
    },
    addBoat() { this.form.boats.push(blankBoat()); },
    removeBoat(i) { this.form.boats.splice(i, 1); },

    async load() {
      try {
        this.options = await api('/signup/options');
        if (!this.office) {
          this.me = await api('/join');
          this.form.firstName = this.me.firstName; this.form.lastName = this.me.lastName;
          if (this.withBoats) this.addBoat();
        }
      } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },
    back() { this.step = 'details'; this.error = ''; window.scrollTo(0, 0); },
    async submit() {
      this.error = '';
      // The details are checked by the browser as the first step is sent; the boat request is the second step.
      if (this.withBoats && this.step === 'details') { this.step = 'boats'; window.scrollTo(0, 0); return; }
      if (this.withBoats && !this.form.boats.length) { this.error = 'Add the boat you would like to keep at the club.'; return; }
      const f = this.form;
      const details = {
        firstName: f.firstName, lastName: f.lastName, phone: f.phone, dateOfBirth: f.dateOfBirth || null, gender: f.gender,
        addressLine1: f.addressLine1, addressLine2: text(f.addressLine2), city: f.city, postcode: f.postcode,
        emergencyContactName: text(f.emergencyContactName), emergencyContactPhone: text(f.emergencyContactPhone),
        membershipTypeId: Number(f.membershipTypeId), orderKey: !!f.orderKey,
        inFullTimeEducation: !!(this.chosen()?.allowsStudents && f.inFullTimeEducation)
      };
      this.busy = true;
      try {
        if (this.office) {
          const result = await api('/signup/office', { method: 'POST', body: { ...details, email: f.email } });
          this.sentTo = result.email;   // nothing exists yet: the member is created when the emailed link is used
          window.scrollTo(0, 0);
          return;
        }
        const donation = this.donation();
        const result = await api('/join', { method: 'POST', body: { ...details, boats: this.withBoats ? f.boats.map(boatBody) : [],
          donation: donation || null, giftAid: donation > 0 && !!f.giftAid } });
        // A staff login has just been given the Member role too: fetch who we are again, so its member pages appear.
        store.user = await api('/auth/me').catch(() => ({ ...store.user, hasMember: true }));
        await ensureCsrf();
        if (result.awaitingBoatSpace) { this.sent = true; window.scrollTo(0, 0); }
        else { toast('Welcome to the club! Your invoice is ready.'); location.hash = '#/me/invoices'; }
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    // Office: clear the form to sign up someone else.
    another() { this.form = blankForm(); this.sentTo = ''; this.resent = false; this.error = ''; },
    async resend() {
      this.busy = true; this.error = ''; this.resent = false;
      try { await api('/signup/resend', { method: 'POST', body: { email: this.sentTo } }); this.resent = true; }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}), ['office', 'withBoats']);
