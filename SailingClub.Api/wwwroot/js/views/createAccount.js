import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';

// Joining online, step 1 (#/signup/apply, after the membership information page): a login only. The emailed link
// confirms it and signs the person in; they then choose whether to ask for a boat space (#/join) and send the membership
// application.
export const CreateAccountView = defineView('#create-account-tpl', () => ({
    form: { firstName: '', lastName: '', email: '', password: '' }, confirm: '',
    error: '', busy: false, sentTo: '', resent: false, code: '',

    async submit() {
      this.error = '';
      if (this.form.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      this.busy = true;
      try {
        const result = await api('/signup', { method: 'POST', body: this.form });
        this.sentTo = result.email;   // nothing exists yet: the login is created when the emailed link or code is used
        window.scrollTo(0, 0);
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    // The code from the email confirms the sign-up here, without opening the link (which may open on another device).
    async confirmCode() {
      this.busy = true; this.error = ''; this.resent = false;
      try {
        const result = await api('/signup/verify-code', { method: 'POST', body: { email: this.sentTo, code: this.code } });
        store.user = { email: result.email, roles: result.roles, hasMember: result.hasMember };
        await ensureCsrf();   // the antiforgery token is bound to the identity we just signed in as
        toast('Thank you, your email address is confirmed.');
        location.hash = '#/join';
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
