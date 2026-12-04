import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// Joining online, step 1 (#/signup/apply, after the membership information page): a login only. The emailed link
// confirms it and signs the person in; they then choose whether to ask for a boat space (#/join) and send the membership
// application.
export const CreateAccountView = defineView('#create-account-tpl', () => ({
    form: { firstName: '', lastName: '', email: '', password: '' }, confirm: '',
    error: '', busy: false, sentTo: '', resent: false,

    async submit() {
      this.error = '';
      if (this.form.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      this.busy = true;
      try {
        const result = await api('/signup', { method: 'POST', body: this.form });
        this.sentTo = result.email;   // nothing exists yet: the login is created when the emailed link is used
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
