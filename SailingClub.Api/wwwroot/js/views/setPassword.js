import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';

// Opened from a "choose your password" email: the one a new login gets (family members added with an email address),
// or the one "Forgot your password?" sends:
// #/set-password?email=...&token=...  Saving signs them in.
export const SetPasswordView = defineView('#set-password-tpl', (email, token) => ({
    password: '', confirm: '', error: '', expired: false, busy: false, done: false,
    load() {
      if (!this.email || !this.token) this.error = 'This link is incomplete. Open it again from your email.';
    },
    async save() {
      this.error = ''; this.expired = false;
      if (this.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      this.busy = true;
      try {
        const result = await api('/auth/set-password', { method: 'POST', body: { email: this.email, token: this.token, password: this.password } });
        this.done = true;
        store.user = result;
        await ensureCsrf();   // the antiforgery token is bound to the identity we just signed in as
        toast('Password saved. Welcome!');
        location.hash = result.hasMember ? '#/me' : '#/home';   // staff logins have no member pages of their own
      } catch (e) { this.error = describeError(e); this.expired = e?.status === 410; }
      finally { this.busy = false; }
    }
}), ['email', 'token']);
